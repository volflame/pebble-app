using System;
using System.Collections.Generic;
using UnityEngine;

namespace Pebble.Prototype
{
    /// <summary>
    /// One running copy of the prototype. The phone node is the authority: it runs taps, timers and the countdown,
    /// and broadcasts state. The slate node mirrors it, forwards taps, and streams strokes. A slate that loses the
    /// phone keeps running on its own until the phone is back, and then takes the phone's state again.
    /// </summary>
    public sealed class PebbleNode : IFlow, IDisposable
    {
        public enum Kind { Local, Host, Client }

        public const string DrawingBoard = "08-drawing";
        public const string TimesUpBoard = "09-time-s-up";

        public readonly Kind Mode;
        public readonly string Name;
        public readonly string HostAddress;
        public readonly List<PebbleDeviceView> Views = new List<PebbleDeviceView>();
        public readonly Dictionary<string, object> Vars = new Dictionary<string, object>();
        public readonly List<Stroke> Strokes = new List<Stroke>();
        /// <summary>The drawing kept in my garden (lives on the phone, which owns the garden).</summary>
        public readonly List<Stroke> KeptStrokes = new List<Stroke>();
        public PebbleNet Net { get; private set; }

        public string Board { get; private set; }
        public float TimerLeft { get; private set; }
        public float TimerTotal { get; private set; }
        public bool TimerOn { get; private set; }
        /// <summary>Current ink on this device (not shared).</summary>
        public Color Ink = new Color32(0x2B, 0x2A, 0x28, 0xFF);
        /// <summary>Pauses Figma's "after delay" auto-advances (tap audit).</summary>
        public bool HoldAfter;

        readonly Dictionary<string, Board> boards;
        float afterDue = -1f;
        Board afterBoard;
        float lastFade;
        int seq;
        bool dirty, inAction;
        string pendingBoard;
        float pendingFade;
        int lastShownSecond = -1;

        public PebbleNode(Dictionary<string, Board> boards, Kind mode, string name, string hostAddress = null)
        {
            this.boards = boards;
            Mode = mode;
            Name = name;
            HostAddress = hostAddress;
            StartNetwork();
        }

        public bool IsAuthority => Mode != Kind.Client || Net == null || !Net.Connected;
        public bool Connected => Net != null && Net.Connected;
        public Board CurrentBoard => Board != null && boards.TryGetValue(Board, out var b) ? b : null;
        public IEnumerable<Board> AllBoards => boards.Values;

        void StartNetwork()
        {
            Net?.Dispose();
            Net = Mode == Kind.Host ? PebbleNet.Host() : Mode == Kind.Client ? PebbleNet.Join(HostAddress) : null;
        }

        /// <summary>Restart the socket, e.g. after iOS suspended the app.</summary>
        public void Reconnect()
        {
            if (Mode != Kind.Local) StartNetwork();
        }

        public void Dispose()
        {
            Net?.Dispose();
            Net = null;
        }

        // ---- Lifecycle -----------------------------------------------------------------------

        public void Restart()
        {
            var shortTimers = B("short_timers");
            Vars.Clear();
            PebbleFlow.InitVariables(Vars);
            Vars["short_timers"] = shortTimers;
            Strokes.Clear();
            KeptStrokes.Clear();
            TimerOn = false;
            TimerLeft = 0f;
            if (Mode == Kind.Host) Net?.Broadcast(Json(new NetMsg { t = "clear" }));
            Navigate(PebbleFlow.StartBoard, 0f);
        }

        public void Tick(float dt, float now)
        {
            Net?.Pump(OnJoined, OnLeft, OnMessage);

            if (IsAuthority)
            {
                if (!HoldAfter && afterBoard != null && afterDue >= 0f && now >= afterDue)
                {
                    var b = afterBoard;
                    afterBoard = null;
                    afterDue = -1f;
                    if (b.Key == Board && b.AfterAction != null) Run(b.AfterAction);
                }
                if (TimerOn)
                {
                    TimerLeft -= dt;
                    if (TimerLeft <= 0f)
                    {
                        TimerLeft = 0f;
                        TimerOn = false;
                        dirty = true;
                        if (Board == DrawingBoard) Run(f => f.Go(TimesUpBoard, 0.25f));
                    }
                }
            }
            else if (TimerOn)
            {
                TimerLeft = Mathf.Max(0f, TimerLeft - dt);
            }

            var second = Mathf.CeilToInt(TimerLeft);
            if (TimerOn && second != lastShownSecond)
            {
                lastShownSecond = second;
                if (IsAuthority) dirty = true;
                else RefreshViews();
            }

            if (dirty)
            {
                dirty = false;
                RefreshViews();
                if (Mode == Kind.Host) Net?.Broadcast(Json(StateMsg()));
            }
        }

        // ---- Input from the device views --------------------------------------------------------

        public void Tap(string boardKey, int index)
        {
            if (boardKey != Board || !boards.TryGetValue(boardKey, out var b) || index < 0 || index >= b.Taps.Count) return;
            if (IsAuthority) Run(b.Taps[index].Run);
            else SendToHost(new NetMsg { t = "tap", board = boardKey, tap = index });
        }

        public void AddStroke(Stroke s)
        {
            if (s == null || string.IsNullOrEmpty(s.id) || HasStroke(s.id)) return;
            Strokes.Add(s);
            RefreshViews();
            if (Mode == Kind.Host) Net?.Broadcast(Json(new NetMsg { t = "stroke", stroke = s }));
            else if (Mode == Kind.Client && Connected) SendToHost(new NetMsg { t = "stroke", stroke = s });
        }

        public void Undo()
        {
            if (Mode == Kind.Client && Connected)
            {
                SendToHost(new NetMsg { t = "undo" });
                return;
            }
            var id = UndoLast();
            if (id != null && Mode == Kind.Host) Net?.Broadcast(Json(new NetMsg { t = "undo", id = id }));
        }

        /// <summary>Wizard command: "restart", "jump KEY", "set VAR VALUE", "timer end", "timer add MINUTES".</summary>
        public void Command(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return;
            if (Mode == Kind.Client && Connected)
            {
                SendToHost(new NetMsg { t = "cmd", arg = cmd });
                return;
            }
            var parts = cmd.Split(new[] { ' ' }, 3);
            switch (parts[0])
            {
                case "restart":
                    Restart();
                    break;
                case "jump" when parts.Length > 1:
                    Navigate(parts[1], 0.2f);
                    break;
                case "set" when parts.Length > 2:
                    if (bool.TryParse(parts[2], out var flag)) Vars[parts[1]] = flag;
                    else Vars[parts[1]] = parts[2];
                    dirty = true;
                    break;
                case "timer" when parts.Length > 1 && parts[1] == "end":
                    if (TimerOn) TimerLeft = 0.001f;
                    else if (Board == DrawingBoard) Run(f => f.Go(TimesUpBoard, 0.25f));
                    break;
                case "timer" when parts.Length > 2 && parts[1] == "add" && float.TryParse(parts[2], out var minutes):
                    AddTime(minutes);
                    break;
                default:
                    Debug.LogWarning($"[pebble] Unknown wizard command '{cmd}'.");
                    break;
            }
        }

        // ---- IFlow ---------------------------------------------------------------------------

        public bool B(string name)
        {
            if (!Vars.TryGetValue(name, out var v) || v == null) return false;
            if (v is bool b) return b;
            if (v is string s) return s.Length > 0 && s != "0" && !string.Equals(s, "false", StringComparison.OrdinalIgnoreCase);
            return true;
        }

        public string S(string name) => Vars.TryGetValue(name, out var v) && v != null ? v.ToString() : string.Empty;

        public void Set(string name, bool value)
        {
            Vars[name] = value;
            dirty = true;
        }

        public void Set(string name, string value)
        {
            Vars[name] = value;
            dirty = true;
        }

        public void Go(string boardKey, float fadeSeconds)
        {
            if (inAction)
            {
                pendingBoard = boardKey;
                pendingFade = fadeSeconds;
            }
            else Navigate(boardKey, fadeSeconds);
        }

        public void StartTimer()
        {
            TimerTotal = TimerDuration();
            TimerLeft = TimerTotal;
            TimerOn = true;
            dirty = true;
        }

        public void StopTimer()
        {
            TimerOn = false;
            dirty = true;
        }

        public void AddTime(float minutes)
        {
            var extra = minutes * 60f * TimerScale();
            TimerLeft = Mathf.Max(0f, TimerLeft) + extra;
            TimerTotal += extra;
            TimerOn = true;
            dirty = true;
        }

        public void ClearDrawing()
        {
            Strokes.Clear();
            if (Mode == Kind.Host) Net?.Broadcast(Json(new NetMsg { t = "clear" }));
            dirty = true;
        }

        public void KeepDrawing()
        {
            KeptStrokes.Clear();
            KeptStrokes.AddRange(Strokes);
            Set("kept", true);
        }

        public void TossKeptDrawing()
        {
            KeptStrokes.Clear();
            Set("kept", false);
        }

        /// <summary>Length of a drawing session from the 3/5/10 min setting. "short timers" turns minutes into 10 s steps.</summary>
        public float TimerDuration()
        {
            var minutes = B("timer10") ? 10f : B("timer5") ? 5f : 3f;
            return minutes * 60f * TimerScale();
        }

        float TimerScale() => B("short_timers") ? 1f / 6f : 1f;

        // ---- Flow internals -------------------------------------------------------------------

        public void Navigate(string key, float fade)
        {
            if (!boards.TryGetValue(key, out var board))
            {
                Debug.LogError($"[pebble] No board named '{key}'.");
                return;
            }
            Board = key;
            lastFade = fade;
            seq++;
            Schedule(board, fade);
            foreach (var v in Views) v.Show(board, fade);
            dirty = true;
        }

        void Schedule(Board board, float delay)
        {
            if (board.AfterAction != null)
            {
                afterBoard = board;
                afterDue = Time.realtimeSinceStartup + delay + Mathf.Max(0f, board.AfterSeconds);
            }
            else
            {
                afterBoard = null;
                afterDue = -1f;
            }
        }

        void Run(Action<IFlow> action)
        {
            pendingBoard = null;
            inAction = true;
            try { action(this); }
            catch (Exception e) { Debug.LogException(e); }
            finally { inAction = false; }

            dirty = true;
            if (pendingBoard != null)
            {
                var key = pendingBoard;
                pendingBoard = null;
                Navigate(key, pendingFade);
            }
        }

        void RefreshViews()
        {
            var b = CurrentBoard;
            if (b == null) return;
            foreach (var v in Views) v.Apply(b);
        }

        bool HasStroke(string id)
        {
            foreach (var s in Strokes)
                if (s.id == id) return true;
            return false;
        }

        string UndoLast()
        {
            if (Strokes.Count == 0) return null;
            var id = Strokes[Strokes.Count - 1].id;
            Strokes.RemoveAt(Strokes.Count - 1);
            RefreshViews();
            return id;
        }

        // ---- Network ---------------------------------------------------------------------------

        static string Json(NetMsg m) => JsonUtility.ToJson(m);

        void SendToHost(NetMsg m) => Net?.Broadcast(Json(m));

        NetMsg StateMsg()
        {
            var m = new NetMsg
            {
                t = "state",
                seq = seq,
                board = Board,
                fade = lastFade,
                timerLeft = TimerLeft,
                timerTotal = TimerTotal,
                timerOn = TimerOn,
                keys = new string[Vars.Count],
                vals = new string[Vars.Count]
            };
            var i = 0;
            foreach (var kv in Vars)
            {
                m.keys[i] = kv.Key;
                m.vals[i] = kv.Value is bool b ? (b ? "b:1" : "b:0") : "s:" + kv.Value;
                i++;
            }
            return m;
        }

        void OnJoined(PebbleNet.Peer peer)
        {
            if (Mode != Kind.Host) return;
            Net.Send(peer, Json(StateMsg()));
            Net.Send(peer, Json(new NetMsg { t = "strokes", strokes = Strokes.ToArray() }));
            Debug.Log($"[pebble] {Name}: slate connected from {peer.Name}.");
        }

        void OnLeft(PebbleNet.Peer peer)
        {
            Debug.Log($"[pebble] {Name}: lost {(Mode == Kind.Host ? "the slate" : "the phone")}.");
            // A slate that loses the phone carries on by itself, so pending timers start again here.
            if (Mode == Kind.Client && CurrentBoard != null) Schedule(CurrentBoard, 0f);
        }

        void OnMessage(PebbleNet.Peer peer, string text)
        {
            NetMsg m;
            try { m = JsonUtility.FromJson<NetMsg>(text); }
            catch (Exception)
            {
                Debug.LogWarning($"[pebble] {Name}: unreadable message.");
                return;
            }
            if (m == null || string.IsNullOrEmpty(m.t)) return;

            if (Mode == Kind.Host)
            {
                switch (m.t)
                {
                    case "tap":
                        if (m.board == Board && boards.TryGetValue(Board, out var b) && m.tap >= 0 && m.tap < b.Taps.Count) Run(b.Taps[m.tap].Run);
                        break;
                    case "stroke":
                        AddStroke(m.stroke);
                        break;
                    case "undo":
                        Undo();
                        break;
                    case "cmd":
                        Command(m.arg);
                        break;
                }
                return;
            }

            switch (m.t)
            {
                case "state":
                    ApplyState(m);
                    break;
                case "strokes":
                    Strokes.Clear();
                    if (m.strokes != null) Strokes.AddRange(m.strokes);
                    RefreshViews();
                    break;
                case "stroke":
                    if (m.stroke != null && !string.IsNullOrEmpty(m.stroke.id) && !HasStroke(m.stroke.id))
                    {
                        Strokes.Add(m.stroke);
                        RefreshViews();
                    }
                    break;
                case "undo":
                    Strokes.RemoveAll(s => s.id == m.id);
                    RefreshViews();
                    break;
                case "clear":
                    Strokes.Clear();
                    RefreshViews();
                    break;
            }
        }

        void ApplyState(NetMsg m)
        {
            Vars.Clear();
            if (m.keys != null && m.vals != null)
                for (var i = 0; i < m.keys.Length && i < m.vals.Length; i++)
                {
                    var v = m.vals[i] ?? string.Empty;
                    if (v.StartsWith("b:")) Vars[m.keys[i]] = v == "b:1";
                    else Vars[m.keys[i]] = v.StartsWith("s:") ? v.Substring(2) : v;
                }
            TimerLeft = m.timerLeft;
            TimerTotal = m.timerTotal;
            TimerOn = m.timerOn;
            afterBoard = null;
            afterDue = -1f;

            if (!string.IsNullOrEmpty(m.board) && m.board != Board && boards.TryGetValue(m.board, out var board))
            {
                Board = m.board;
                lastFade = m.fade;
                foreach (var v in Views) v.Show(board, m.fade);
            }
            else RefreshViews();
        }
    }
}
