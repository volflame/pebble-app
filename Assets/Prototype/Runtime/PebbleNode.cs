using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
        /// <summary>My garden: every drawing kept, oldest first. Lives on the phone, which owns it, and is saved on it.</summary>
        public readonly List<KeptDrawing> Garden = new List<KeptDrawing>();
        public PebbleNet Net { get; private set; }

        public string Board { get; private set; }
        public float TimerLeft { get; private set; }
        public float TimerTotal { get; private set; }
        public bool TimerOn { get; private set; }
        /// <summary>Current ink on this device (not shared).</summary>
        public Color Ink = new Color32(0x2B, 0x2A, 0x28, 0xFF);
        /// <summary>Pauses Figma's "after delay" auto-advances (tap audit).</summary>
        public bool HoldAfter;

        /// <summary>A slate the phone can see: an iPad connected to it, or the Editor's own slate view.</summary>
        public sealed class SlateInfo
        {
            public string Id;
            public string Device;
            /// <summary>0..1, or -1 when unknown.</summary>
            public float Battery = -1f;
        }

        /// <summary>Slates connected to this phone, oldest first (host and local only).</summary>
        public readonly List<SlateInfo> Slates = new List<SlateInfo>();
        /// <summary>The slate tapped on the connect screen.</summary>
        public string SelectedSlate { get; private set; }
        /// <summary>The slate the phone paired with. Other slates stay on "not connected".</summary>
        public string PairedSlate { get; private set; }
        /// <summary>The paired slate's device name, kept for when it is out of reach.</summary>
        public string PairedDevice { get; private set; }
        /// <summary>The prompt every drawing gets for now.</summary>
        public const string Prompt = "draw a muscular butterfly";
        const string DeviceIdKey = "pebble.deviceid";
        public const string DaysKey = "pebble.days";
        /// <summary>Wizard: days to pretend have passed, so the cairn can grow in one session.</summary>
        public int DayOffset;
        /// <summary>Tests: pose as another iPad.</summary>
        public string IdOverride, DeviceOverride;
        float helloDue, todayDue;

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
            if (mode == Kind.Local) Slates.Add(new SlateInfo { Id = "local", Device = "this computer", Battery = SystemInfo.batteryLevel });
            if (mode != Kind.Client) LoadGarden();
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
            // Milestones count the days actually drawn (stored on this device), not Figma's sample "2".
            Vars["days"] = DrawingDays().Count.ToString();
            Vars["stone_new"] = false;
            // One drawing a day: whether today's is done, and whether this drawing already had its one extension.
            Vars["drawn_today"] = DrewToday;
            Vars["extended"] = false;
            Vars["kept"] = Garden.Count > 0;
            Vars["garden_sel"] = string.Empty;
            Strokes.Clear();
            SelectedSlate = null;
            PairedSlate = null;
            PairedDevice = null;
            TimerOn = false;
            TimerLeft = 0f;
            if (Mode == Kind.Host) ToSlates(new NetMsg { t = "clear" });
            Navigate(PebbleFlow.StartBoard, 0f);
        }

        public void Tick(float dt, float now)
        {
            Net?.Pump(OnJoined, OnLeft, OnMessage);
            // A slate re-introduces itself now and then, so the phone sees its battery go down.
            if (Mode == Kind.Client && Connected && now >= helloDue) SayHello(now);

            if (IsAuthority)
            {
                // Midnight (or the wizard's pretend day) opens a new day's drawing.
                if (now >= todayDue)
                {
                    todayDue = now + 5f;
                    UpdateToday();
                }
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
                if (Mode == Kind.Host) PublishState();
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
            if (Mode == Kind.Host) ToSlates(new NetMsg { t = "stroke", stroke = s });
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
            if (id != null && Mode == Kind.Host) ToSlates(new NetMsg { t = "undo", id = id });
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
                    if (bool.TryParse(parts[2], out var flag)) Set(parts[1], flag);
                    else Set(parts[1], parts[2]);
                    break;
                case "timer" when parts.Length > 1 && parts[1] == "end":
                    if (TimerOn) TimerLeft = 0.001f;
                    else if (Board == DrawingBoard) Run(f => f.Go(TimesUpBoard, 0.25f));
                    break;
                case "day" when parts.Length > 1 && parts[1] == "next":
                    DayOffset++;
                    UpdateToday();
                    Debug.Log($"[pebble] pretending it's {Now:ddd d MMM}: a new day's drawing is open.");
                    break;
                case "day" when parts.Length > 1 && parts[1] == "clear":
                    // Back to day 0: no drawing days, an empty garden, today's drawing open.
                    PlayerPrefs.DeleteKey(DaysKey);
                    PlayerPrefs.Save();
                    DayOffset = 0;
                    ClearGarden();
                    Set("days", "0");
                    Set("stone_new", false);
                    UpdateToday();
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
            // Pairing binds the flow to the slate selected on the connect screen.
            if (name != "paired") return;
            PairedSlate = value ? SelectedSlate ?? (Slates.Count > 0 ? Slates[0].Id : null) : null;
            PairedDevice = PairedSlate == null ? null : Slates.Find(s => s.Id == PairedSlate)?.Device ?? "slate";
        }

        /// <summary>
        /// Slate settings' list: the paired slate first (even when it is out of reach), then every other slate
        /// connected to this phone.
        /// </summary>
        public List<SlateInfo> KnownSlates()
        {
            var list = new List<SlateInfo>();
            if (PairedSlate != null)
                list.Add(PairedSlateInfo ?? new SlateInfo { Id = PairedSlate, Device = PairedDevice ?? "slate" });
            foreach (var s in Slates)
                if (s.Id != PairedSlate) list.Add(s);
            return list;
        }

        /// <summary>
        /// Slate settings' switch on row <paramref name="index"/> of <see cref="KnownSlates"/>: on pairs with that
        /// slate (one at a time), off unpairs it.
        /// </summary>
        public void ToggleSlate(int index)
        {
            var known = KnownSlates();
            if (index < 0 || index >= known.Count) return;
            var id = known[index].Id;
            var on = id != PairedSlate;
            SelectedSlate = on ? id : null;
            Set("slate_selected", on);
            Set("slate_unselected", !on);
            Set("paired", on);
        }

        public void SelectSlate(int index)
        {
            var id = index >= 0 && index < Slates.Count ? Slates[index].Id : null;
            if (id != null && id == SelectedSlate) id = null; // tapping the selected slate again unselects it, as in Figma
            SelectedSlate = id;
            Set("slate_selected", id != null);
            Set("slate_unselected", id == null);
        }

        /// <summary>The paired slate's entry, if it is connected right now.</summary>
        public SlateInfo PairedSlateInfo => Slates.Find(s => s.Id == PairedSlate);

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
            Set("extended", false);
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
            // A drawing gets one extension.
            Set("extended", true);
            dirty = true;
        }

        public void ClearDrawing()
        {
            Strokes.Clear();
            if (Mode == Kind.Host) ToSlates(new NetMsg { t = "clear" });
            dirty = true;
        }

        public void KeepDrawing()
        {
            var used = new HashSet<int>();
            foreach (var g in Garden) used.Add(g.slot);
            var slot = 0;
            while (used.Contains(slot)) slot++;
            var d = new KeptDrawing
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 10),
                when = Now.ToString("s", CultureInfo.InvariantCulture),
                minutes = Mathf.Max(1, Mathf.RoundToInt(TimerTotal / (60f * TimerScale()))),
                prompt = Prompt,
                design = random.Next(2),
                flip = random.Next(2) == 1,
                slot = slot
            };
            d.strokes.AddRange(Strokes);
            Garden.Add(d);
            SaveGarden();
            Set("garden_sel", d.id);
            Set("kept", true);
        }

        /// <summary>Tosses the drawing open on the detail screen out of my garden.</summary>
        public void TossKeptDrawing()
        {
            var d = SelectedDrawing;
            if (d != null)
            {
                Garden.Remove(d);
                SaveGarden();
            }
            Set("garden_sel", string.Empty);
            Set("kept", Garden.Count > 0);
        }

        /// <summary>Opens a garden drawing on the detail screen (14).</summary>
        public void OpenDrawing(string id)
        {
            Set("garden_sel", id);
            Go("14-drawing-detail", 0.25f);
        }

        // ---- My garden ----------------------------------------------------------------------

        /// <summary>A drawing kept in my garden.</summary>
        [Serializable]
        public sealed class KeptDrawing
        {
            public string id;
            /// <summary>When it was kept: local time, "yyyy-MM-ddTHH:mm:ss" (the wizard's pretend days included).</summary>
            public string when;
            /// <summary>Minutes it had: the timer setting plus any time added.</summary>
            public int minutes;
            public string prompt;
            /// <summary>Which of Figma's two garden pebbles it looks like (0 or 1), and whether that is mirrored.</summary>
            public int design;
            public bool flip;
            /// <summary>Its place in the garden's pattern.</summary>
            public int slot;
            public List<Stroke> strokes = new List<Stroke>();

            public DateTime When => DateTime.TryParse(when, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTime.Now;
        }

        [Serializable]
        sealed class GardenFile
        {
            public List<KeptDrawing> drawings = new List<KeptDrawing>();
        }

        static readonly List<Stroke> NoStrokes = new List<Stroke>();
        readonly System.Random random = new System.Random();

        public static string GardenPath => Path.Combine(Application.persistentDataPath, "pebble-garden.json");

        /// <summary>The drawing open on the detail screen, or the newest.</summary>
        public KeptDrawing SelectedDrawing => Garden.Find(d => d.id == S("garden_sel")) ?? (Garden.Count > 0 ? Garden[Garden.Count - 1] : null);

        public List<Stroke> KeptStrokes => SelectedDrawing?.strokes ?? NoStrokes;
        public int KeptMinutes => SelectedDrawing?.minutes ?? 3;

        public void LoadGarden()
        {
            Garden.Clear();
            try
            {
                if (File.Exists(GardenPath)) Garden.AddRange(JsonUtility.FromJson<GardenFile>(File.ReadAllText(GardenPath))?.drawings ?? new List<KeptDrawing>());
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[pebble] Couldn't read my garden ({e.Message}); starting empty.");
            }
            dirty = true;
        }

        void SaveGarden()
        {
            try
            {
                var file = new GardenFile();
                file.drawings.AddRange(Garden);
                File.WriteAllText(GardenPath, JsonUtility.ToJson(file));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[pebble] Couldn't save my garden: {e.Message}");
            }
        }

        public void ClearGarden()
        {
            Garden.Clear();
            SaveGarden();
            Set("garden_sel", string.Empty);
            Set("kept", false);
        }

        // ---- One drawing a day --------------------------------------------------------------

        /// <summary>Now, plus the wizard's pretend days.</summary>
        public DateTime Now => DateTime.Now.AddDays(DayOffset);
        public string Today => Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        /// <summary>Today's drawing is done (kept or tossed); the next one opens tomorrow.</summary>
        public bool DrewToday => DrawingDays().Contains(Today);

        void UpdateToday()
        {
            var drew = DrewToday;
            if (B("drawn_today") != drew) Set("drawn_today", drew);
        }

        /// <summary>The dates (yyyy-MM-dd) a drawing was finished on, oldest first.</summary>
        public static List<string> DrawingDays()
        {
            var days = new List<string>();
            foreach (var d in PlayerPrefs.GetString(DaysKey, string.Empty).Split(','))
                if (d.Length > 0 && !days.Contains(d)) days.Add(d);
            return days;
        }

        public void RecordDrawingDay()
        {
            var days = DrawingDays();
            var today = Today;
            var added = !days.Contains(today);
            if (added)
            {
                days.Add(today);
                PlayerPrefs.SetString(DaysKey, string.Join(",", days));
                PlayerPrefs.Save();
            }
            Set("stone_new", added);
            Set("days", days.Count.ToString());
            UpdateToday();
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

        /// <summary>True when this connected slate follows the flow: before pairing every slate does, after it only the paired one.</summary>
        bool Follows(PebbleNet.Peer peer) => PairedSlate == null || peer.Id == null || peer.Id == PairedSlate;

        /// <summary>Host: send the flow to the slates that follow it, and "not connected" to the others.</summary>
        void PublishState()
        {
            if (Net == null) return;
            var json = Json(StateMsg());
            string idle = null;
            foreach (var p in Net.PeerList())
            {
                if (Follows(p)) Net.Send(p, json);
                else Net.Send(p, idle ?? (idle = Json(IdleMsg())));
            }
        }

        /// <summary>Host: strokes and the like go to the slates that follow the flow.</summary>
        void ToSlates(NetMsg m)
        {
            if (Net == null) return;
            var json = Json(m);
            foreach (var p in Net.PeerList())
                if (Follows(p)) Net.Send(p, json);
        }

        NetMsg IdleMsg()
        {
            var m = StateMsg();
            m.board = "01-home--not-connected";
            m.timerOn = false;
            for (var i = 0; i < m.keys.Length; i++)
                if (m.keys[i] == "paired") m.vals[i] = "b:0";
            return m;
        }

        static string DeviceId()
        {
            var id = PlayerPrefs.GetString(DeviceIdKey, string.Empty);
            if (id.Length == 0)
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 12);
                PlayerPrefs.SetString(DeviceIdKey, id);
                PlayerPrefs.Save();
            }
            return id;
        }

        void SayHello(float now)
        {
            helloDue = now + 60f;
            SendToHost(new NetMsg { t = "hello", id = IdOverride ?? DeviceId(), arg = DeviceOverride ?? SystemInfo.deviceName, battery = SystemInfo.batteryLevel });
        }

        void RebuildSlates()
        {
            Slates.Clear();
            foreach (var p in Net.PeerList())
                if (p.Id != null) Slates.Add(new SlateInfo { Id = p.Id, Device = p.Device, Battery = p.Battery });
            if (SelectedSlate != null && Slates.Find(s => s.Id == SelectedSlate) == null) SelectSlate(-1);
            dirty = true;
        }

        void OnJoined(PebbleNet.Peer peer)
        {
            if (Mode == Kind.Client)
            {
                SayHello(Time.realtimeSinceStartup);
                return;
            }
            if (Mode != Kind.Host) return;
            Net.Send(peer, Json(StateMsg()));
            Net.Send(peer, Json(new NetMsg { t = "strokes", strokes = Strokes.ToArray() }));
            Debug.Log($"[pebble] {Name}: slate connected from {peer.Name}.");
        }

        void OnLeft(PebbleNet.Peer peer)
        {
            if (Mode == Kind.Host) RebuildSlates();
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
                if (m.t == "hello")
                {
                    peer.Id = m.id;
                    peer.Device = string.IsNullOrEmpty(m.arg) ? "iPad" : m.arg;
                    peer.Battery = m.battery;
                    RebuildSlates();
                    if (!Follows(peer)) Net.Send(peer, Json(IdleMsg()));
                    return;
                }
                // A slate that isn't the paired one only watches "not connected".
                if (!Follows(peer)) return;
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
