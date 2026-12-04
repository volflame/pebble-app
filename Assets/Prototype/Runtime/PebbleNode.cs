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
        /// <summary>Current drawing tool on this device (<see cref="DrawTool"/>; not shared).</summary>
        public int Tool;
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
        /// <summary>Figma's sample prompt; the hi-fi shows the picked pebble's prompt in its place.</summary>
        public const string Prompt = "draw a muscular butterfly";
        /// <summary>The picked pebble's prompt: the phone sets it on the pick (PebblePrompts) and the slate gets it with the other variables.</summary>
        public const string PromptVar = "prompt";
        const string DeviceIdKey = "pebble.deviceid";
        public const string StonesKey = "pebble.stones";
        /// <summary>
        /// Flow variables kept between launches, like the garden, the cairn and the nudge's settings, until "erase
        /// everything": the timer length, the phone-prompt switch and the milestones set.
        /// </summary>
        public static readonly string[] KeptVars = { "timer3", "timer5", "timer10", "prompt_on_phone", "milestones" };
        /// <summary>The garden shared with Sam isn't kept, for live demos: each launch invites Sam afresh. Older builds kept
        /// it (and the old cumulative milestone goal) under these names; they are cleared at launch.</summary>
        static readonly string[] NoLongerKept = { "has_garden", "shared_ids", "milestone_goal" };
        public const string KeptPrefix = "pebble.kept.";
        public const string OldDaysKey = "pebble.days";
        /// <summary>Wizard: days to pretend have passed, so the cairn can grow in one session.</summary>
        public int DayOffset;
        /// <summary>Tests: pose as another iPad.</summary>
        public string IdOverride, DeviceOverride;
        float helloDue;

        readonly Dictionary<string, Board> boards;
        float afterDue = -1f;
        Board afterBoard;
        float lastFade;
        /// <summary>How the current board was reached: taps push (back taps push back), timed steps fade.</summary>
        ScreenTransition lastTransition, tapTransition;
        /// <summary>The board shown before the current one (going there again is going back).</summary>
        string previousBoard;
        /// <summary>
        /// The screens you came through, oldest first (home at the bottom). A tap to a new screen pushes it on; going to
        /// one already in the history (a back arrow, "back home", ...) takes off the screens above it, which slide out
        /// to the right the way they came in. Timed steps (fades) replace the top.
        /// </summary>
        readonly List<string> history = new List<string>();

        /// <summary>The history's name for a board: home's variants (slate or not, "connect first") are one screen.</summary>
        static string ScreenOf(string key)
        {
            switch (key)
            {
                case "01-home--not-connected":
                case "04-home":
                case "01b-connect-first":
                    return "home";
                case "22b-slate-settings--not-connected":
                    return "22-slate---timer";
                default:
                    return key;
            }
        }

        /// <summary>The screens in the history, oldest first (for the self-test).</summary>
        public IReadOnlyList<string> History => history;
        /// <summary>How the last screen change looked.</summary>
        public ScreenTransition LastTransition => lastTransition;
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
            // The Editor's "Both" role simulates the slate in the same window, with no second device to name it; it
            // shows up on the phone once its screen is tapped awake (WakeSlate).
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
            // New users start with the daily nudge, quiet hours and the prompt on the phone off.
            Vars["nudge_off"] = true;
            Vars["quiet_hours_off"] = true;
            Vars["prompt_on_phone"] = false;
            // The nudge time, quiet hours and their switches are kept between launches (the phone schedules the nudge).
            if (Mode != Kind.Client) PebbleNudge.Load(Vars);
            if (Mode != Kind.Client) LoadKept();
            // Milestones count the drawings actually finished (stored on this device), not Figma's sample "2".
            // Figma calls the count "days"; it is one per drawing now.
            if (Mode != Kind.Client) GiveGardenItsStones();
            Vars["days"] = Stones().Count.ToString();
            Vars["stone_new"] = false;
            // Whether this drawing already had its one extension.
            Vars["extended"] = false;
            Vars["kept"] = Garden.Count > 0;
            Vars["garden_sel"] = string.Empty;
            Strokes.Clear();
            SelectedSlate = null;
            PairedSlate = null;
            PairedDevice = null;
            pairNext = null;
            TimerOn = false;
            TimerLeft = 0f;
            if (Mode == Kind.Host) ToSlates(new NetMsg { t = "clear" });
            history.Clear();
            Navigate(PebbleFlow.StartBoard, 0f);
        }

        public void Tick(float dt, float now)
        {
            Net?.Pump(OnJoined, OnLeft, OnMessage);
            // A slate re-introduces itself now and then, so the phone sees its battery go down.
            if (Mode == Kind.Client && Connected && SlateAwake && now >= helloDue) SayHello(now);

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
                if (Mode == Kind.Host) PublishState();
            }
        }

        // ---- Input from the device views --------------------------------------------------------

        public void Tap(string boardKey, int index)
        {
            if (boardKey != Board || !boards.TryGetValue(boardKey, out var b) || index < 0 || index >= b.Taps.Count) return;
            if (IsAuthority) RunTap(b, index);
            else SendToHost(new NetMsg { t = "tap", board = boardKey, tap = index });
        }

        public void AddStroke(Stroke s)
        {
            if (s == null || string.IsNullOrEmpty(s.id) || HasStroke(s.id)) return;
            Strokes.Add(s);
            // A new stroke ends what can be redone.
            if (IsAuthority && redo.Count > 0)
            {
                redo.Clear();
                Set("redo_count", "0");
            }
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

        /// <summary>Strokes undone on this drawing, most recent last; a new stroke clears them.</summary>
        readonly List<Stroke> redo = new List<Stroke>();

        /// <summary>Puts back the stroke undone last.</summary>
        public void Redo()
        {
            if (Mode == Kind.Client && Connected)
            {
                SendToHost(new NetMsg { t = "redo" });
                return;
            }
            if (redo.Count == 0) return;
            var s = redo[redo.Count - 1];
            redo.RemoveAt(redo.Count - 1);
            Strokes.Add(s);
            Set("redo_count", redo.Count.ToString());
            RefreshViews();
            if (Mode == Kind.Host) ToSlates(new NetMsg { t = "stroke", stroke = s });
        }

        public bool CanRedo => int.TryParse(S("redo_count"), out var n) && n > 0;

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
                case "slates" when parts.Length > 1 && parts[1] == "forget":
                    PlayerPrefs.DeleteKey(MySlatesKey);
                    PlayerPrefs.Save();
                    dirty = true;
                    break;
                // Wizard: change how many drawings are on the cairn ("drawings add 5", "drawings remove 1"), reach a
                // milestone now ("milestone reach"), or forget the milestones ("milestones clear").
                case "drawings" when parts.Length > 2 && (parts[1] == "add" || parts[1] == "remove")
                                     && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var howMany):
                    SetDrawings(Stones().Count + (parts[1] == "add" ? howMany : -howMany));
                    break;
                case "milestone" when parts.Length > 1 && parts[1] == "reach":
                    PebbleHifi.WizardReachMilestone(this);
                    break;
                case "milestones" when parts.Length > 1 && parts[1] == "clear":
                    Set("milestones", string.Empty);
                    break;
                case "day" when parts.Length > 1 && parts[1] == "next":
                    DayOffset++;
                    Debug.Log($"[pebble] pretending it's {Now:ddd d MMM} (new drawings are dated then).");
                    break;
                case "day" when parts.Length > 1 && parts[1] == "clear":
                    // Start over: no stones on the cairn, an empty garden.
                    PlayerPrefs.DeleteKey(StonesKey);
                    PlayerPrefs.DeleteKey(OldDaysKey);
                    PlayerPrefs.Save();
                    DayOffset = 0;
                    ClearGarden();
                    Set("days", "0");
                    Set("milestones", string.Empty);
                    Set("stone_new", false);
                    break;
                case "erase" when parts.Length > 1 && parts[1] == "everything":
                    // A brand-new install: no drawings, garden, cairn, slates paired before, nudge or quiet-hours
                    // settings, and the first-time tutorial shows again. The device's role and phone address stay.
                    PlayerPrefs.DeleteKey(StonesKey);
                    PlayerPrefs.DeleteKey(OldDaysKey);
                    PlayerPrefs.DeleteKey(MySlatesKey);
                    PlayerPrefs.DeleteKey(PebbleHifi.WelcomedKey);
                    PlayerPrefs.Save();
                    PebbleNudge.Forget();
                    ForgetKept();
                    DayOffset = 0;
                    redo.Clear();
                    ClearGarden();
                    Restart();
                    Debug.Log("[pebble] erased everything: back to a new install.");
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
            Keep(name);
            // Pairing binds the flow to the slate selected on the connect screen.
            if (name != "paired") return;
            PairedSlate = value ? SelectedSlate ?? (Slates.Count > 0 ? Slates[0].Id : null) : null;
            PairedDevice = PairedSlate == null ? null : Slates.Find(s => s.Id == PairedSlate)?.Device ?? "slate";
        }

        // ---- Slates: "my slates", pairing with a confirmation on the slate --------------------

        public const string MySlatesKey = "pebble.myslates";

        /// <summary>Slates this phone has paired with before, newest first (like a phone's "My Devices").</summary>
        public static List<SlateInfo> MySlates()
        {
            var list = new List<SlateInfo>();
            foreach (var line in PlayerPrefs.GetString(MySlatesKey, string.Empty).Split('\n'))
            {
                var parts = line.Split('\t');
                if (parts.Length >= 2 && parts[0].Length > 0 && list.Find(x => x.Id == parts[0]) == null)
                    list.Add(new SlateInfo { Id = parts[0], Device = parts[1] });
            }
            return list;
        }

        static void RememberSlate(string id, string device)
        {
            var list = MySlates();
            list.RemoveAll(x => x.Id == id);
            list.Insert(0, new SlateInfo { Id = id, Device = string.IsNullOrEmpty(device) ? "slate" : device });
            var lines = new List<string>();
            foreach (var x in list) lines.Add(x.Id + "\t" + x.Device.Replace("\t", " ").Replace("\n", " "));
            PlayerPrefs.SetString(MySlatesKey, string.Join("\n", lines));
            PlayerPrefs.Save();
        }

        public bool IsNearby(string id) => Slates.Exists(x => x.Id == id);

        /// <summary>
        /// Slate: asleep (screen dark) until its screen is tapped, as an iPad wakes. A sleeping slate doesn't introduce
        /// itself, so the phone doesn't list it until it is awake.
        /// </summary>
        public bool SlateAwake { get; private set; }

        public void WakeSlate()
        {
            if (SlateAwake) return;
            SlateAwake = true;
            if (Mode == Kind.Local && !Slates.Exists(x => x.Id == "local"))
                Slates.Add(new SlateInfo { Id = "local", Device = "simulated slate", Battery = SystemInfo.batteryLevel });
            if (Mode == Kind.Client && Connected) SayHello(Time.realtimeSinceStartup);
            dirty = true;
        }

        /// <summary>
        /// Slate settings' "my slates": the slate in use first, then the others nearby, then the rest; nearby ones
        /// carry their live name and battery.
        /// </summary>
        public List<SlateInfo> MySlatesList()
        {
            var mine = MySlates();
            if (PairedSlate != null && mine.Find(x => x.Id == PairedSlate) == null)
                mine.Insert(0, new SlateInfo { Id = PairedSlate, Device = PairedDevice ?? "slate" });
            var list = new List<SlateInfo>();
            void Take(Func<SlateInfo, bool> which)
            {
                foreach (var x in mine)
                    if (!list.Exists(y => y.Id == x.Id) && which(x)) list.Add(Slates.Find(y => y.Id == x.Id) ?? x);
            }
            Take(x => x.Id == PairedSlate);
            Take(x => IsNearby(x.Id));
            Take(x => true);
            return list;
        }

        /// <summary>The connect screen's slates: every slate nearby except the one in use.</summary>
        public List<SlateInfo> NewSlates() => Slates.FindAll(x => x.Id != PairedSlate);

        /// <summary>This device's id as a slate.</summary>
        public string SlateId => Mode == Kind.Local ? "local" : IdOverride ?? DeviceId();

        string pairNext, answered;

        /// <summary>The phone asks a nearby slate to pair; the slate shows a confirmation with the phone's name.</summary>
        public void RequestPair(string id, string next)
        {
            if (string.IsNullOrEmpty(id) || id == PairedSlate || !IsNearby(id)) return;
            pairNext = next;
            Set("pair_declined", string.Empty);
            Set("pair_from", SystemInfo.deviceName);
            Set("pair_request", id);
        }

        public void PairSelected(string next) => RequestPair(SelectedSlate, next);

        /// <summary>Slate settings: tap a slate in "my slates" to use it (only one at a time).</summary>
        public void ChooseSlate(int index)
        {
            var list = MySlatesList();
            if (index < 0 || index >= list.Count) return;
            RequestPair(list[index].Id, null);
        }

        public void Disconnect()
        {
            SelectedSlate = null;
            Set("slate_selected", false);
            Set("slate_unselected", true);
            Set("paired", false);
        }

        /// <summary>Slate: the phone is asking this slate to pair, and it hasn't answered yet.</summary>
        public bool PairAsked
        {
            get
            {
                var request = S("pair_request");
                if (request.Length == 0) answered = null;
                return request.Length > 0 && request == SlateId && answered != request;
            }
        }

        /// <summary>Slate: the answer on its confirmation.</summary>
        public void AnswerPair(bool yes)
        {
            answered = S("pair_request");
            if (Mode == Kind.Client && Connected) SendToHost(new NetMsg { t = "pair", id = SlateId, arg = yes ? "yes" : "no" });
            else OnPairAnswer(SlateId, yes);
            RefreshViews();
        }

        /// <summary>Phone: the slate answered. Yes pairs with it (and unpairs any other); no leaves things as they were.</summary>
        void OnPairAnswer(string id, bool yes)
        {
            if (string.IsNullOrEmpty(id) || id != S("pair_request")) return;
            Set("pair_request", string.Empty);
            var next = pairNext;
            pairNext = null;
            if (!yes)
            {
                Set("pair_declined", id);
                return;
            }
            SelectedSlate = id;
            Set("slate_selected", true);
            Set("slate_unselected", false);
            Set("paired", true);
            RememberSlate(id, PairedDevice);
            if (next != null) Go(next, 0.25f);
        }

        public void SelectSlate(int index)
        {
            var slates = NewSlates();
            var id = index >= 0 && index < slates.Count ? slates[index].Id : null;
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
            Keep(name);
        }

        /// <summary>Saves a kept variable when it changes (on the phone, or the app on one device; a slate follows the phone).</summary>
        void Keep(string name)
        {
            if (Mode == Kind.Client || Array.IndexOf(KeptVars, name) < 0 || !Vars.TryGetValue(name, out var v)) return;
            var saved = v is bool b ? (b ? "b:1" : "b:0") : "s:" + (v ?? string.Empty);
            if (PlayerPrefs.GetString(KeptPrefix + name, null) == saved) return;
            PlayerPrefs.SetString(KeptPrefix + name, saved);
            PlayerPrefs.Save();
        }

        void LoadKept()
        {
            foreach (var name in NoLongerKept) PlayerPrefs.DeleteKey(KeptPrefix + name);
            foreach (var name in KeptVars)
            {
                if (!PlayerPrefs.HasKey(KeptPrefix + name)) continue;
                var saved = PlayerPrefs.GetString(KeptPrefix + name);
                if (saved.StartsWith("b:", StringComparison.Ordinal)) Vars[name] = saved == "b:1";
                else if (saved.StartsWith("s:", StringComparison.Ordinal)) Vars[name] = saved.Substring(2);
            }
        }

        /// <summary>Forgets the kept variables ("erase everything").</summary>
        public static void ForgetKept()
        {
            foreach (var name in KeptVars) PlayerPrefs.DeleteKey(KeptPrefix + name);
            PlayerPrefs.Save();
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

        public void ResumeTimer()
        {
            if (TimerLeft <= 0f) return;
            TimerOn = true;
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
            redo.Clear();
            Set("redo_count", "0");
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
                timer = TimerSetting,
                prompt = CurrentPrompt,
                design = random.Next(2),
                flip = random.Next(2) == 1,
                slot = slot
            };
            d.strokes.AddRange(Strokes);
            Garden.Add(d);
            SaveGarden();
            Set("garden_sel", d.id);
            // "see my garden" right after this points the new pebble out.
            Set("garden_new", d.id);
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
            Set("garden_highlight", false);
            Set("garden_sel", id);
            Push("14-drawing-detail");
        }

        /// <summary>Goes to <paramref name="boardKey"/> the way a tap on a button does: the new screen pushes in. For the
        /// pebbles and cards the hi-fi adds, which aren't Figma taps.</summary>
        public void Push(string boardKey, float fadeSeconds = 0.25f)
        {
            var was = tapTransition;
            tapTransition = ScreenTransition.Push;
            try { Go(boardKey, fadeSeconds); }
            finally { tapTransition = was; }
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
            /// <summary>The timer setting it was drawn with (3, 5 or 10 min); 0 if kept before this was recorded.</summary>
            public int timer;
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

        // ---- Milestones: one stone per drawing finished ------------------------------------

        /// <summary>Now, plus the wizard's pretend days (drawing dates in the garden).</summary>
        public DateTime Now => DateTime.Now.AddDays(DayOffset);

        /// <summary>The prompt in the pebble picked last, or pebble 1's today before any pick.</summary>
        public string CurrentPrompt
        {
            get
            {
                var picked = S(PromptVar);
                return string.IsNullOrEmpty(picked) ? PebblePrompts.ForPebble(0, Now) : picked;
            }
        }

        /// <summary>When each drawing was finished (kept or tossed), oldest first: one stone each on the cairn.</summary>
        public static List<string> Stones()
        {
            // Before stones were per drawing they were per day; each of those days becomes a stone.
            if (!PlayerPrefs.HasKey(StonesKey) && PlayerPrefs.HasKey(OldDaysKey))
            {
                var days = new List<string>();
                foreach (var d in PlayerPrefs.GetString(OldDaysKey, string.Empty).Split(','))
                    if (d.Length > 0) days.Add(d + "T12:00:00");
                PlayerPrefs.SetString(StonesKey, string.Join(",", days));
                PlayerPrefs.DeleteKey(OldDaysKey);
                PlayerPrefs.Save();
            }
            var stones = new List<string>();
            foreach (var t in PlayerPrefs.GetString(StonesKey, string.Empty).Split(','))
                if (t.Length > 0) stones.Add(t);
            return stones;
        }

        /// <summary>Every drawing in my garden was finished, so it has a stone. Stones used to be cleared at each launch while
        /// the garden stayed, leaving kept drawings without theirs: this gives them back, dated when each was kept.</summary>
        void GiveGardenItsStones()
        {
            var stones = Stones();
            var missing = Garden.Count - stones.Count;
            if (missing <= 0) return;
            var unmatched = new List<string>(stones);
            foreach (var d in Garden)
            {
                if (missing == 0) break;
                if (unmatched.Remove(d.when ?? string.Empty)) continue;
                stones.Add(string.IsNullOrEmpty(d.when) ? Now.ToString("s", CultureInfo.InvariantCulture) : d.when);
                missing--;
            }
            stones.Sort(StringComparer.Ordinal);
            PlayerPrefs.SetString(StonesKey, string.Join(",", stones));
            PlayerPrefs.Save();
        }

        /// <summary>Wizard: this many drawings on the cairn, adding stones (dated now) or taking the newest away. No stone
        /// falls; milestones the drawings no longer reach the start of are dropped.</summary>
        public void SetDrawings(int count)
        {
            var stones = Stones();
            count = Mathf.Max(0, count);
            var stamp = Now.ToString("s", CultureInfo.InvariantCulture);
            while (stones.Count < count) stones.Add(stamp);
            if (stones.Count > count) stones.RemoveRange(count, stones.Count - count);
            PlayerPrefs.SetString(StonesKey, string.Join(",", stones));
            PlayerPrefs.Save();
            Set("stone_new", false);
            Set("days", stones.Count.ToString());
            PebbleHifi.TrimMilestones(this);
        }

        /// <summary>A drawing was finished (kept or tossed): it adds a stone to the cairn, any number a day.</summary>
        public void RecordDrawing()
        {
            var stones = Stones();
            stones.Add(Now.ToString("s", CultureInfo.InvariantCulture));
            PlayerPrefs.SetString(StonesKey, string.Join(",", stones));
            PlayerPrefs.Save();
            Set("stone_new", true);
            Set("days", stones.Count.ToString());
        }

        /// <summary>Length of a drawing session from the 3/5/10 min setting. "short timers" turns minutes into 10 s steps.</summary>
        public float TimerDuration()
        {
            return TimerSetting * 60f * TimerScale();
        }

        /// <summary>The 3/5/10 min timer setting, in minutes.</summary>
        public int TimerSetting => B("timer10") ? 10 : B("timer5") ? 5 : 3;

        float TimerScale() => B("short_timers") ? 1f / 6f : 1f;

        // ---- Flow internals -------------------------------------------------------------------

        public void Navigate(string key, float fade)
        {
            if (!boards.TryGetValue(key, out var board))
            {
                Debug.LogError($"[pebble] No board named '{key}'.");
                return;
            }
            var transition = fade > 0f ? tapTransition : ScreenTransition.Fade;
            var screen = ScreenOf(key);
            var at = history.LastIndexOf(screen);
            if (transition == ScreenTransition.Fade)
            {
                // A timed step (or the wizard's jump): this screen takes the top's place.
                if (at >= 0) history.RemoveRange(at + 1, history.Count - at - 1);
                else if (history.Count > 0) history[history.Count - 1] = screen;
                else history.Add(screen);
            }
            else if (at >= 0 && at < history.Count - 1)
            {
                // Back to a screen underneath: the ones above it come off, last in first out.
                history.RemoveRange(at + 1, history.Count - at - 1);
                transition = ScreenTransition.Back;
            }
            else if (at == history.Count - 1 && at >= 0)
            {
                // The same screen in another state (home with or without a slate, a pop-up over it).
                transition = ScreenTransition.Fade;
            }
            else if (transition == ScreenTransition.Back)
            {
                // A back button to a screen that isn't in the history: it goes underneath, in the top's place.
                if (history.Count > 0) history[history.Count - 1] = screen;
                else history.Add(screen);
            }
            else history.Add(screen);
            previousBoard = Board;
            Board = key;
            lastFade = fade;
            lastTransition = transition;
            seq++;
            Schedule(board, fade);
            foreach (var v in Views) v.Show(board, fade, transition);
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

        /// <summary>A tap's action: any screen change it makes pushes (back if the button says "back").</summary>
        void RunTap(Board b, int index)
        {
            var tap = b.Taps[index];
            tapTransition = tap.Transition ?? (tap.Name != null && tap.Name.IndexOf("back", StringComparison.OrdinalIgnoreCase) >= 0
                ? ScreenTransition.Back : ScreenTransition.Push);
            try { Run(tap.Run); }
            finally { tapTransition = ScreenTransition.Fade; }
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
            var s = Strokes[Strokes.Count - 1];
            Strokes.RemoveAt(Strokes.Count - 1);
            redo.Add(s);
            Set("redo_count", redo.Count.ToString());
            RefreshViews();
            return s.id;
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
                nav = (int)lastTransition,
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
            // A slate that leaves before answering can't confirm any more.
            if (S("pair_request").Length > 0 && !IsNearby(S("pair_request")))
            {
                Set("pair_request", string.Empty);
                pairNext = null;
            }
            dirty = true;
        }

        void OnJoined(PebbleNet.Peer peer)
        {
            if (Mode == Kind.Client)
            {
                if (SlateAwake) SayHello(Time.realtimeSinceStartup);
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
                // Any slate can answer a pairing request, paired or not.
                if (m.t == "pair")
                {
                    OnPairAnswer(peer.Id ?? m.id, m.arg == "yes");
                    return;
                }
                // A slate that isn't the paired one only watches "not connected".
                if (!Follows(peer)) return;
                switch (m.t)
                {
                    case "tap":
                        if (m.board == Board && boards.TryGetValue(Board, out var b) && m.tap >= 0 && m.tap < b.Taps.Count) RunTap(b, m.tap);
                        break;
                    case "stroke":
                        AddStroke(m.stroke);
                        break;
                    case "undo":
                        Undo();
                        break;
                    case "redo":
                        Redo();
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
                previousBoard = Board;
                Board = m.board;
                lastFade = m.fade;
                lastTransition = (ScreenTransition)m.nav;
                foreach (var v in Views) v.Show(board, m.fade, lastTransition);
            }
            else RefreshViews();
        }
    }
}
