using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// The welcome screen (00): a tap sends ripples across the whole screen, the sky floods in from the tap, and the next
    /// screen fades in. The first time pebble opens, a short tutorial then sits over home: what pebble is, setting up the
    /// slate, the daily nudge and quiet hours, a first milestone (typed in, then confirmed). It is shown until it is finished or skipped
    /// (PlayerPrefs "pebble.welcomed"); the wizard can show it again.
    /// </summary>
    public static partial class PebbleHifi
    {
        public const string WelcomedKey = "pebble.welcomed";
        const int WelcomeSteps = 5;
        static readonly string[] WelcomeHomes = { "04-home", "01-home--not-connected" };
        /// <summary>The tutorial's times: tap name, and the settings time it edits (<see cref="SettingsTimes"/>' Edit).</summary>
        static readonly (string Tap, string Edit)[] WelcomeTimes =
        {
            ("welcome: time nudge", "nudge"), ("welcome: time sleep from", "quiet_from"), ("welcome: time sleep to", "quiet_to"),
            ("welcome: time work from", "work_from"), ("welcome: time work to", "work_to")
        };

        static int WelcomeStep(IFlow f) => int.TryParse(f.S("welcome_step"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : 0;

        static void ApplyWelcome(Dictionary<string, Board> boards)
        {
            // 00: the ripple plays first, then the tap goes ahead (a fade, so the flood of sky becomes the next screen).
            var start = boards[PebbleFlow.StartBoard];
            var startTap = start.Taps.Find(t => t.Name == "tap anywhere");
            if (startTap != null)
            {
                startTap.Transition = ScreenTransition.Fade;
                var go = startTap.Run;
                startTap.Run = f =>
                {
                    if (PlayerPrefs.GetInt(WelcomedKey, 0) == 0) f.Set("welcome_step", "1");
                    go(f);
                };
                start.Decorate(new WelcomeRippleDecorator(start.Taps.IndexOf(startTap)));
            }

            foreach (var key in WelcomeHomes)
            {
                var home = boards[key];
                var part = home.PhoneParts[0];
                var tour = new WelcomeDecorator(part);
                home.Decorate(tour);
                home.OnTap("welcome: next", part, v => tour.Element(v, "next"), WelcomeNext);
                // "later": connect the slate later (step 2), or set the first milestone later (step 4).
                home.OnTap("welcome: later", part, v => tour.Element(v, "later"), f =>
                {
                    f.Set(ConfirmVar, false);
                    f.Set(ErrorVar, string.Empty);
                    f.Set("welcome_step", (WelcomeStep(f) + 1).ToString(CultureInfo.InvariantCulture));
                });
                home.OnTap("welcome: skip", part, v => tour.Element(v, "skip"), WelcomeDone);
                home.OnTap("welcome: nudge switch", part, v => tour.Element(v, "nudge"), f =>
                {
                    f.Set("nudge_off", !f.B("nudge_off"));
                    PebbleNudge.Save(f);
                });
                home.OnTap("welcome: quiet switch", part, v => tour.Element(v, "quiet"), f =>
                {
                    f.Set("quiet_hours_off", !f.B("quiet_hours_off"));
                    PebbleNudge.Save(f);
                });
                // Its times open the same hour / minute / am-pm wheels as settings ("welcome_time" says which).
                foreach (var (tap, edit) in WelcomeTimes)
                {
                    var which = edit;
                    home.OnTap(tap, part, v => tour.Element(v, "time " + which), f => f.Set("welcome_time", which));
                }
                home.OnTap("welcome: time done", part, v => tour.Element(v, "time done"), f => f.Set("welcome_time", string.Empty));
                home.OnTap("welcome: time backdrop", part, v => tour.Element(v, "time backdrop"), f => f.Set("welcome_time", string.Empty));
                // Step 4's "set this milestone?": ✓ sets it and goes on, ✕ (or the veil) goes back to the number.
                home.OnTap("welcome: milestone yes", part, v => tour.Element(v, "milestone yes"), f =>
                {
                    CommitMilestone(f);
                    if (HasCurrentMilestone(f)) f.Set("welcome_step", "5");
                });
                home.OnTap("welcome: milestone no", part, v => tour.Element(v, "milestone no"), f => f.Set(ConfirmVar, false));
                home.OnTap("welcome: milestone veil", part, v => tour.Element(v, "milestone veil"), f => f.Set(ConfirmVar, false));
            }

            // Connecting the slate from the tutorial comes back to it ("continue" on "connected!", "back" on connect).
            var take = boards["03-connected"].Taps.Find(t => t.Name == "btn: take me home");
            if (take != null)
            {
                var toSettings = take.Run;
                take.Run = f =>
                {
                    if (WelcomeStep(f) > 0) f.Go("04-home", 0.25f);
                    else toSettings(f);
                };
            }
            var back = boards["02-connect"].Taps.Find(t => t.Name == "btn: back");
            if (back != null)
            {
                var leave = back.Run;
                back.Run = f =>
                {
                    if (WelcomeStep(f) > 0) f.Go(f.B("paired") ? "04-home" : "01-home--not-connected", 0.25f);
                    else leave(f);
                };
            }
        }

        static void WelcomeNext(IFlow f)
        {
            var step = WelcomeStep(f);
            switch (step)
            {
                case 2 when !f.B("paired"):
                    f.Set("connect_return", string.Empty);
                    f.Go("02-connect", 0.25f);
                    return;
                case 4 when !HasCurrentMilestone(f):
                    // "set milestone": checks the number typed, then asks first.
                    AskMilestone(f);
                    return;
                case WelcomeSteps:
                    WelcomeDone(f);
                    if (f.B("paired")) f.Go("05-pick-a-prompt", 0.25f);
                    return;
            }
            f.Set("welcome_time", string.Empty);
            if (step > 0) f.Set("welcome_step", (step + 1).ToString(CultureInfo.InvariantCulture));
        }

        static void WelcomeDone(IFlow f)
        {
            f.Set("welcome_step", string.Empty);
            f.Set("welcome_time", string.Empty);
            PlayerPrefs.SetInt(WelcomedKey, 1);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 00, phone: a tap sends rings out across the screen from the finger, then the sky (home's colour) floods out
        /// from it; the tap itself goes ahead once the screen is covered, and the next screen fades in.
        /// </summary>
        sealed class WelcomeRippleDecorator : IBoardDecorator
        {
            const float Seconds = 0.9f, GoAt = 0.62f, Rings = 4f;
            /// <summary>How much slower than its timings below the ripple plays (1.53 s in all, the tap going on at 1.05 s).</summary>
            const float Pace = 1.7f;
            static readonly Color Sky = new Color32(0xDD, 0xF3, 0xFC, 0xFF);
            readonly int tapIndex;

            public WelcomeRippleDecorator(int tapIndex) => this.tapIndex = tapIndex;

            public IEnumerable<int[]> Paths
            {
                get { yield break; }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(v.Board.PhoneParts[0]) is VisualElement screen)) return;
                var overlay = new VisualElement { name = "welcome ripple", pickingMode = PickingMode.Ignore };
                var s = overlay.style;
                s.position = Position.Absolute;
                s.left = 0f;
                s.top = 0f;
                s.right = 0f;
                s.bottom = 0f;
                var at = Vector2.zero;
                var t = -1f;
                overlay.generateVisualContent += ctx => Paint(ctx, overlay.contentRect, at, t);
                screen.Add(overlay);

                // The tap waits for the ripple: catch it on the way down, before it reaches the board's hotspot.
                screen.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (t < 0f) at = screen.WorldToLocal(e.position);
                }, TrickleDown.TrickleDown);
                screen.RegisterCallback<ClickEvent>(e =>
                {
                    e.StopPropagation();
                    if (t >= 0f || v.Node.Board != v.Board.Key) return;
                    if (at == Vector2.zero) at = screen.WorldToLocal(e.position);
                    t = 0f;
                    overlay.BringToFront();
                    var started = Time.realtimeSinceStartup;
                    var gone = false;
                    overlay.schedule.Execute(() =>
                    {
                        t = (Time.realtimeSinceStartup - started) / Pace;
                        overlay.MarkDirtyRepaint();
                        if (!gone && t >= GoAt)
                        {
                            gone = true;
                            if (v.Node.Board == v.Board.Key) v.Node.Tap(v.Board.Key, tapIndex);
                        }
                    }).Every(16).Until(() => t >= Seconds);
                }, TrickleDown.TrickleDown);
            }

            static void Paint(MeshGenerationContext ctx, Rect r, Vector2 at, float t)
            {
                if (t < 0f || r.width < 1f) return;
                var p = ctx.painter2D;
                var reach = 0f;
                foreach (var corner in new[] { Vector2.zero, new Vector2(r.width, 0f), new Vector2(0f, r.height), new Vector2(r.width, r.height) })
                    reach = Mathf.Max(reach, (corner - at).magnitude);
                // Rings, one after another, spreading and fading.
                for (var k = 0; k < Rings; k++)
                {
                    var u = (t - k * 0.09f) / 0.7f;
                    if (u <= 0f || u >= 1f) continue;
                    var radius = reach * (1f - (1f - u) * (1f - u));
                    p.strokeColor = new Color(1f, 1f, 1f, (1f - u) * 0.85f);
                    p.lineWidth = Mathf.Lerp(14f, 3f, u);
                    Circle(p, at, radius);
                    p.Stroke();
                }
                // The sky floods out from the finger.
                var w = Mathf.Clamp01((t - 0.22f) / 0.4f);
                if (w <= 0f) return;
                p.fillColor = Sky;
                Circle(p, at, reach * w * w * (3f - 2f * w) * 1.02f);
                p.Fill();
            }

            static void Circle(Painter2D p, Vector2 c, float radius)
            {
                p.BeginPath();
                const int n = 72;
                for (var i = 0; i <= n; i++)
                {
                    var a = i / (float)n * Mathf.PI * 2f;
                    var pt = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                    if (i == 0) p.MoveTo(pt);
                    else p.LineTo(pt);
                }
                p.ClosePath();
            }

            public void Refresh(BoardView v) { }
        }

        /// <summary>
        /// Home, the first time: a full-screen tutorial in five steps ("welcome_step" 1-5), with progress dots, "skip",
        /// a picture (a copy of one of home's tiles) and a title and line per step. Step 2 connects the slate (or says
        /// it's connected), step 3 turns on the daily nudge and quiet hours (sleep and work) and sets their times with the same
        /// wheels as settings, step 4 sets a first milestone: a number typed in (1 to 30), then "set this milestone?".
        /// </summary>
        sealed class WelcomeDecorator : IBoardDecorator
        {
            static readonly Color Sky = new Color32(0xDD, 0xF3, 0xFC, 0xFF);
            static readonly Color Line = new Color32(0xCC, 0xCC, 0xCC, 0xFF);
            static readonly Color SwitchOff = new Color32(0xCC, 0xCC, 0xCC, 0xFF);
            static readonly Color Capsule = new Color32(0xEE, 0xEC, 0xE8, 0xFF);
            // Home's tiles, as the steps' pictures: pick a prompt, settings (the slate), -, milestones, my garden.
            static readonly int[][] Pictures =
            {
                new[] { 0, 0, 7, 2, 0 }, new[] { 0, 0, 7, 1, 1, 0 }, null, new[] { 0, 0, 7, 1, 0, 0 }, new[] { 0, 0, 7, 0, 0, 0 }
            };
            readonly int[] part;

            sealed class State
            {
                public VisualElement Root, PictureBox, Skip, Next, Later, NudgeCard, Nudge, Quiet, NudgeTimeRow, QuietTimes, Goals;
                public MilestoneEntry Entry;
                public VisualElement MilestoneVeil, MilestonePanel, MilestoneNo, MilestoneYes;
                public Label MilestoneTitle, MilestoneBody;
                public VisualElement Overlay, Backdrop, Done;
                public Label Title, Body, NextLabel, QuietLine, SheetTitle;
                public TimeWheel Hours, Minutes, Halves;
                public SettingsTime Editing;
                public readonly Dictionary<string, VisualElement> TimeRows = new Dictionary<string, VisualElement>();
                public readonly Dictionary<string, Label> TimeValues = new Dictionary<string, Label>();
                public readonly List<VisualElement> Dots = new List<VisualElement>();
                public readonly VisualElement[] PictureCopies = new VisualElement[WelcomeSteps];
            }

            public WelcomeDecorator(int[] part) => this.part = part;

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return part;
                    foreach (var p in Pictures)
                        if (p != null) yield return p;
                }
            }

            public VisualElement Element(BoardView v, string which)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return null;
                switch (which)
                {
                    case "next": return st.Next;
                    case "later": return st.Later;
                    case "skip": return st.Skip;
                    case "nudge": return st.Nudge;
                    case "quiet": return st.Quiet;
                    case "time done": return st.Done;
                    case "time backdrop": return st.Backdrop;
                    case "milestone yes": return st.MilestoneYes;
                    case "milestone no": return st.MilestoneNo;
                    case "milestone veil": return st.MilestoneVeil;
                }
                if (which.StartsWith("time ", System.StringComparison.Ordinal) && st.TimeRows.TryGetValue(which.Substring(5), out var row)) return row;
                return null;
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(part) is VisualElement page)) return;
                var st = new State();
                var root = st.Root = new VisualElement { name = "welcome" };
                var rs = root.style;
                rs.position = Position.Absolute;
                rs.left = 0f;
                rs.top = 0f;
                rs.right = 0f;
                rs.bottom = 0f;
                rs.backgroundColor = Sky;
                rs.paddingLeft = 28f;
                rs.paddingRight = 28f;
                rs.paddingTop = 62f;
                rs.paddingBottom = 40f;
                rs.alignItems = Align.Stretch;
                // Blocks home underneath; a tap off the milestone's number box puts the number pad away.
                root.RegisterCallback<ClickEvent>(e =>
                {
                    st.Entry?.BlurUnless(e.target);
                    e.StopPropagation();
                });

                var top = new VisualElement();
                top.style.flexDirection = FlexDirection.Row;
                top.style.alignItems = Align.Center;
                top.style.justifyContent = Justify.SpaceBetween;
                top.style.height = 36f;
                var dots = new VisualElement();
                dots.style.flexDirection = FlexDirection.Row;
                for (var i = 0; i < WelcomeSteps; i++)
                {
                    var dot = new VisualElement();
                    dot.style.width = 10f;
                    dot.style.height = 10f;
                    dot.style.marginRight = 8f;
                    SetBorder(dot.style, 0f, Color.clear, 5f);
                    dots.Add(dot);
                    st.Dots.Add(dot);
                }
                top.Add(dots);
                st.Skip = new VisualElement { name = "welcome skip" };
                st.Skip.style.paddingLeft = 12f;
                st.Skip.style.paddingRight = 12f;
                st.Skip.style.paddingTop = 6f;
                st.Skip.style.paddingBottom = 6f;
                st.Skip.Add(Text("skip", 17f, false));
                top.Add(st.Skip);
                root.Add(top);

                st.PictureBox = new VisualElement();
                st.PictureBox.style.height = 200f;
                st.PictureBox.style.minHeight = 140f;
                st.PictureBox.style.flexShrink = 1f;
                st.PictureBox.style.marginTop = 22f;
                st.PictureBox.style.alignItems = Align.Center;
                st.PictureBox.style.justifyContent = Justify.Center;
                for (var i = 0; i < WelcomeSteps; i++)
                {
                    VisualElement pic = null;
                    if (Pictures[i] != null && CopyOf(v, Pictures[i]) is VisualElement tile)
                    {
                        // At the tile's own size on home (so its art sits as it does there), scaled up as a whole.
                        pic = tile;
                        pic.style.position = Position.Relative;
                        pic.style.left = StyleKeyword.Auto;
                        pic.style.top = StyleKeyword.Auto;
                        pic.style.width = i == 0 ? 346f : 165f;
                        pic.style.height = 128f;
                        pic.style.flexShrink = 0f;
                        pic.style.alignSelf = Align.Center;
                        var k = i == 0 ? 0.9f : 1.3f;
                        pic.style.scale = new Scale(new Vector2(k, k));
                    }
                    else if (i == 2) pic = AppIcon();
                    if (pic == null) continue;
                    pic.pickingMode = PickingMode.Ignore;
                    SetPicking(pic, false);
                    pic.style.display = DisplayStyle.None;
                    st.PictureBox.Add(pic);
                    st.PictureCopies[i] = pic;
                }
                root.Add(st.PictureBox);

                st.Title = Text(string.Empty, 32f, true);
                st.Title.style.marginTop = 18f;
                st.Title.style.unityTextAlign = TextAnchor.MiddleCenter;
                st.Title.style.whiteSpace = WhiteSpace.Normal;
                root.Add(st.Title);
                st.Body = Text(string.Empty, 17f, false);
                st.Body.style.marginTop = 10f;
                st.Body.style.unityTextAlign = TextAnchor.UpperCenter;
                st.Body.style.whiteSpace = WhiteSpace.Normal;
                root.Add(st.Body);

                // Step 3: the daily nudge (and its time) and quiet hours.
                st.NudgeCard = new VisualElement();
                var nc = st.NudgeCard.style;
                nc.marginTop = 20f;
                nc.backgroundColor = Color.white;
                SetBorder(nc, 2f, InkColor, 18f);
                nc.paddingLeft = 16f;
                nc.paddingRight = 16f;
                nc.paddingTop = 6f;
                nc.paddingBottom = 6f;
                st.Nudge = Switch("welcome nudge switch");
                st.NudgeCard.Add(SwitchRow("daily nudge", null, st.Nudge, out _));
                st.NudgeTimeRow = TimesRow(st, "remind me at", "nudge");
                st.NudgeTimeRow.style.paddingBottom = 10f;
                st.NudgeCard.Add(st.NudgeTimeRow);
                var rule = new VisualElement();
                rule.style.height = 1f;
                rule.style.backgroundColor = Line;
                st.NudgeCard.Add(rule);
                st.Quiet = Switch("welcome quiet switch");
                st.NudgeCard.Add(SwitchRow("quiet hours", "no nudges while you sleep or work.", st.Quiet, out st.QuietLine));
                st.QuietTimes = new VisualElement();
                st.QuietTimes.style.paddingBottom = 8f;
                st.QuietTimes.Add(TimesRow(st, "sleep", "quiet_from", "quiet_to"));
                st.QuietTimes.Add(TimesRow(st, "work", "work_from", "work_to"));
                st.NudgeCard.Add(st.QuietTimes);
                root.Add(st.NudgeCard);

                // Step 4: a first milestone, typed in (the number pad comes up only when the box is tapped).
                st.Entry = new MilestoneEntry(v);
                st.Goals = st.Entry.Root;
                st.Goals.style.marginTop = 22f;
                root.Add(st.Goals);

                var grow = new VisualElement();
                grow.style.flexGrow = 1f;
                root.Add(grow);

                st.Next = Pill("welcome next", Accent, Accent, out st.NextLabel);
                root.Add(st.Next);
                st.Later = Pill("welcome later", Color.white, Line, out var laterLabel);
                laterLabel.text = "later";
                st.Later.style.marginTop = 12f;
                root.Add(st.Later);

                Sheet(v, st, root);
                page.Add(root);
                if (MakeConfirmPanel("welcome milestone", out var mVeil, out var mPanel, out var mTitle, out var mBody, out var mNo, out var mYes))
                {
                    st.MilestoneVeil = mVeil;
                    st.MilestonePanel = mPanel;
                    st.MilestoneTitle = mTitle;
                    st.MilestoneBody = mBody;
                    st.MilestoneNo = mNo;
                    st.MilestoneYes = mYes;
                    mBody.style.whiteSpace = WhiteSpace.Normal;
                    mBody.style.height = StyleKeyword.Auto;
                    page.Add(mVeil);
                    page.Add(mPanel);
                }
                v.Data[this] = st;
                Refresh(v);
            }

            /// <summary>"remind me at [7:00 pm]" or "sleep [10:00 pm] – [8:00 am]": each time a grey capsule that opens the wheels.</summary>
            static VisualElement TimesRow(State st, string text, params string[] edits)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.justifyContent = Justify.SpaceBetween;
                row.style.paddingTop = 4f;
                row.style.paddingBottom = 4f;
                row.Add(Text(text, 16f, false));
                var times = new VisualElement();
                times.style.flexDirection = FlexDirection.Row;
                times.style.alignItems = Align.Center;
                for (var i = 0; i < edits.Length; i++)
                {
                    if (i > 0)
                    {
                        var dash = Text("–", 16f, false);
                        dash.style.marginLeft = 6f;
                        dash.style.marginRight = 6f;
                        times.Add(dash);
                    }
                    var capsule = new VisualElement { name = "welcome time " + edits[i] };
                    var c = capsule.style;
                    c.backgroundColor = Capsule;
                    SetBorder(c, 0f, Color.clear, 10f);
                    c.paddingLeft = 10f;
                    c.paddingRight = 10f;
                    c.paddingTop = 5f;
                    c.paddingBottom = 5f;
                    var value = Text(string.Empty, 17f, true);
                    capsule.Add(value);
                    times.Add(capsule);
                    st.TimeRows[edits[i]] = capsule;
                    st.TimeValues[edits[i]] = value;
                }
                row.Add(times);
                return row;
            }

            /// <summary>The same sheet as settings': a shade (tap it to close), and a white sheet with a title, "done" and the wheels.</summary>
            static void Sheet(BoardView v, State st, VisualElement root)
            {
                st.Overlay = new VisualElement { name = "welcome time sheet", pickingMode = PickingMode.Ignore };
                Fill(st.Overlay.style);
                st.Overlay.style.display = DisplayStyle.None;
                st.Backdrop = new VisualElement { name = "welcome time backdrop" };
                Fill(st.Backdrop.style);
                st.Backdrop.style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
                st.Overlay.Add(st.Backdrop);
                var sheet = new VisualElement();
                var s = sheet.style;
                s.position = Position.Absolute;
                s.left = 0f;
                s.right = 0f;
                s.bottom = 0f;
                s.backgroundColor = Color.white;
                s.borderTopLeftRadius = 22f;
                s.borderTopRightRadius = 22f;
                s.paddingLeft = 22f;
                s.paddingRight = 22f;
                s.paddingTop = 18f;
                s.paddingBottom = 34f;
                st.Overlay.Add(sheet);
                var header = new VisualElement();
                header.style.flexDirection = FlexDirection.Row;
                header.style.alignItems = Align.Center;
                header.style.justifyContent = Justify.SpaceBetween;
                st.SheetTitle = Text(string.Empty, 22f, true);
                header.Add(st.SheetTitle);
                st.Done = new VisualElement { name = "welcome time done" };
                var d = st.Done.style;
                d.backgroundColor = Accent;
                SetBorder(d, 0f, Color.clear, 18f);
                d.paddingLeft = 18f;
                d.paddingRight = 18f;
                d.paddingTop = 7f;
                d.paddingBottom = 7f;
                st.Done.Add(Text("done", 18f, true));
                header.Add(st.Done);
                sheet.Add(header);
                var wheels = new VisualElement();
                wheels.style.flexDirection = FlexDirection.Row;
                wheels.style.justifyContent = Justify.Center;
                wheels.style.marginTop = 14f;
                var band = new VisualElement { pickingMode = PickingMode.Ignore };
                band.style.position = Position.Absolute;
                band.style.left = 0f;
                band.style.right = 0f;
                band.style.top = TimeWheel.RowHeight * (TimeWheel.VisibleRows / 2);
                band.style.height = TimeWheel.RowHeight;
                band.style.backgroundColor = Capsule;
                SetBorder(band.style, 0f, Color.clear, 10f);
                wheels.Add(band);
                var hours = new List<string>();
                for (var h = 1; h <= 12; h++) hours.Add(h.ToString(CultureInfo.InvariantCulture));
                var minutes = new List<string>();
                for (var m = 0; m < 60; m++) minutes.Add(m.ToString("00", CultureInfo.InvariantCulture));
                System.Action<VisualElement> font = Player != null ? Player.SetUiFont : (System.Action<VisualElement>)null;
                st.Hours = new TimeWheel("wheel: hour", hours, 72f, font);
                st.Minutes = new TimeWheel("wheel: minute", minutes, 72f, font);
                st.Halves = new TimeWheel("wheel: am pm", new[] { "am", "pm" }, 72f, font);
                wheels.Add(st.Hours);
                wheels.Add(st.Minutes);
                wheels.Add(st.Halves);
                sheet.Add(wheels);
                // A wheel settled: the time it shows becomes the setting (saved, so the nudge moves with it).
                System.Action<int> changed = _ =>
                {
                    var t = st.Editing;
                    if (t == null) return;
                    var hour = (st.Hours.Index + 1) % 12 + (st.Halves.Index == 1 ? 12 : 0);
                    v.Node.Set(t.Hour, hour.ToString(CultureInfo.InvariantCulture));
                    v.Node.Set(t.Minute, st.Minutes.Index.ToString(CultureInfo.InvariantCulture));
                    PebbleNudge.Save(v.Node);
                };
                st.Hours.Changed += changed;
                st.Minutes.Changed += changed;
                st.Halves.Changed += changed;
                root.Add(st.Overlay);
            }

            static void Fill(IStyle s)
            {
                s.position = Position.Absolute;
                s.left = 0f;
                s.top = 0f;
                s.right = 0f;
                s.bottom = 0f;
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var n = v.Node;
                var step = WelcomeStep(n);
                st.Root.style.display = step > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                var hasMilestone = HasCurrentMilestone(n);
                var asking = step == 4 && !hasMilestone && n.B(ConfirmVar) && st.MilestonePanel != null;
                ShowIf(st.MilestoneVeil, asking);
                ShowIf(st.MilestonePanel, asking);
                if (step != 4 || asking) st.Entry?.Field.Blur();
                if (step <= 0) return;
                st.Root.BringToFront();
                if (asking)
                {
                    st.MilestoneVeil.BringToFront();
                    st.MilestonePanel.BringToFront();
                    SetConfirmText(st.MilestoneTitle, st.MilestoneBody, n);
                }
                var paired = n.B("paired");
                for (var i = 0; i < st.Dots.Count; i++) st.Dots[i].style.backgroundColor = i < step ? InkColor : new Color(InkColor.r, InkColor.g, InkColor.b, 0.2f);
                for (var i = 0; i < WelcomeSteps; i++)
                    if (st.PictureCopies[i] != null) st.PictureCopies[i].style.display = i == step - 1 ? DisplayStyle.Flex : DisplayStyle.None;
                // Step 3's card holds five times: its picture gives way when quiet hours are on.
                st.PictureBox.style.display = step == 3 && !n.B("quiet_hours_off") ? DisplayStyle.None : DisplayStyle.Flex;
                st.Skip.style.visibility = step < WelcomeSteps ? Visibility.Visible : Visibility.Hidden;
                st.NudgeCard.style.display = step == 3 ? DisplayStyle.Flex : DisplayStyle.None;
                st.Goals.style.display = step == 4 && !hasMilestone ? DisplayStyle.Flex : DisplayStyle.None;
                st.Later.style.display = (step == 2 && !paired) || (step == 4 && !hasMilestone) ? DisplayStyle.Flex : DisplayStyle.None;
                switch (step)
                {
                    case 1:
                        st.Title.text = "welcome to pebble.";
                        st.Body.text = "a few minutes of drawing a day. pick a prompt on your phone, draw it on your slate, and your garden grows.";
                        st.NextLabel.text = "let's set up";
                        break;
                    case 2:
                        st.Title.text = paired ? "your slate is connected" : "set up your slate";
                        st.Body.text = paired
                            ? "it's ready for your first drawing."
                            : "you draw on the slate. tap its screen to wake it, then pair it from here.";
                        st.NextLabel.text = paired ? "next" : "connect my slate";
                        break;
                    case 3:
                        st.Title.text = "a daily nudge";
                        st.Body.text = "one notification a day: “pick up your pebble today!”";
                        st.NextLabel.text = "next";
                        break;
                    case 4:
                        st.Title.text = "your first milestone";
                        st.Body.text = hasMilestone
                            ? "you already have a milestone on the go. it can't be changed until you reach it."
                            : "every drawing you finish adds a stone to your cairn. a milestone is how many more drawings you'll do from now, not a total: set 5 and you reach it 5 drawings from now. once it's set, it can't be changed.";
                        st.NextLabel.text = hasMilestone ? "next" : "set milestone";
                        break;
                    default:
                        st.Title.text = "you're all set";
                        st.Body.text = "drawings you keep become pebbles in your garden. when you reach your milestone, you'll set the next one. the nudge and quiet hours can be changed in settings.";
                        st.NextLabel.text = paired ? "pick a prompt" : "done";
                        break;
                }
                var nudgeOn = !n.B("nudge_off");
                var quietOn = !n.B("quiet_hours_off");
                SetSwitch(st.Nudge, nudgeOn);
                SetSwitch(st.Quiet, quietOn);
                st.NudgeTimeRow.style.display = nudgeOn ? DisplayStyle.Flex : DisplayStyle.None;
                st.QuietTimes.style.display = quietOn ? DisplayStyle.Flex : DisplayStyle.None;
                foreach (var t in SettingsTimes)
                    if (st.TimeValues.TryGetValue(t.Edit, out var value))
                        value.text = PebbleNudge.Clock(PebbleNudge.HourOf(n, t.Hour, t.DefaultHour), PebbleNudge.MinuteOf(n, t.Minute));
                st.QuietLine.text = quietOn ? "no nudges while you sleep or work. tap a time to change it." : "no nudges while you sleep or work.";
                // The wheels, for the time being changed (only while its switch is on).
                var edit = step == 3 ? n.S("welcome_time") : string.Empty;
                var time = System.Array.Find(SettingsTimes, x => x.Edit == edit);
                var open = time != null && (time.Edit == "nudge" ? nudgeOn : quietOn);
                var native = PebbleNativeTime.Available;
                st.Overlay.style.display = open && !native ? DisplayStyle.Flex : DisplayStyle.None;
                if (!open)
                {
                    if (st.Editing != null && native) PebbleNativeTime.Close();
                    st.Editing = null;
                }
                else if (st.Editing != time && native)
                {
                    // iPhone: iOS's own wheel.
                    st.Editing = time;
                    ShowNativeTime(n, time, "welcome_time");
                }
                else if (st.Editing != time)
                {
                    st.Editing = time;
                    st.SheetTitle.text = time.Title;
                    var hour = PebbleNudge.HourOf(n, time.Hour, time.DefaultHour);
                    st.Hours.SetIndex((hour + 11) % 12);
                    st.Minutes.SetIndex(PebbleNudge.MinuteOf(n, time.Minute));
                    st.Halves.SetIndex(hour < 12 ? 0 : 1);
                    st.Overlay.BringToFront();
                }
                st.Entry?.Refresh(n);
            }

            static Label Text(string text, float size, bool heading)
            {
                var l = new Label(text) { pickingMode = PickingMode.Ignore };
                l.style.fontSize = size;
                l.style.color = InkColor;
                l.style.marginLeft = 0f;
                l.style.marginRight = 0f;
                l.style.paddingLeft = 0f;
                l.style.paddingRight = 0f;
                if (heading) Player?.SetHeadingFont(l);
                else Player?.SetUiFont(l);
                return l;
            }

            static VisualElement Pill(string name, Color fill, Color line, out Label label)
            {
                var b = new VisualElement { name = name };
                var s = b.style;
                s.height = 60f;
                s.flexShrink = 0f;
                s.alignItems = Align.Center;
                s.justifyContent = Justify.Center;
                s.backgroundColor = fill;
                SetBorder(s, 2f, line, 30f);
                label = Text(string.Empty, 22f, true);
                b.Add(label);
                return b;
            }

            static VisualElement Switch(string name)
            {
                var track = new VisualElement { name = name };
                var s = track.style;
                s.width = 52f;
                s.height = 32f;
                s.flexShrink = 0f;
                SetBorder(s, 0f, Color.clear, 16f);
                var knob = new VisualElement { pickingMode = PickingMode.Ignore };
                knob.style.position = Position.Absolute;
                knob.style.top = 3f;
                knob.style.width = 26f;
                knob.style.height = 26f;
                knob.style.backgroundColor = Color.white;
                SetBorder(knob.style, 0f, Color.clear, 13f);
                track.Add(knob);
                return track;
            }

            static void SetSwitch(VisualElement track, bool on)
            {
                track.style.backgroundColor = on ? Accent : SwitchOff;
                if (track.childCount > 0) track[0].style.left = on ? 23f : 3f;
            }

            static VisualElement SwitchRow(string title, string line, VisualElement control, out Label lineLabel)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.justifyContent = Justify.SpaceBetween;
                row.style.paddingTop = 10f;
                row.style.paddingBottom = 10f;
                var words = new VisualElement();
                words.style.flexShrink = 1f;
                words.style.marginRight = 12f;
                words.Add(Text(title, 19f, true));
                lineLabel = null;
                if (line != null)
                {
                    lineLabel = Text(line, 14f, false);
                    lineLabel.style.whiteSpace = WhiteSpace.Normal;
                    lineLabel.style.marginTop = 2f;
                    words.Add(lineLabel);
                }
                row.Add(words);
                row.Add(control);
                return row;
            }

            /// <summary>Step 3's picture: pebble's app icon (Resources/app-icon.png; "p." on blue if missing) with a notification badge.</summary>
            static VisualElement AppIcon()
            {
                var icon = new VisualElement();
                var s = icon.style;
                s.width = 130f;
                s.height = 130f;
                s.flexShrink = 0f;
                s.alignItems = Align.Center;
                s.justifyContent = Justify.Center;
                s.backgroundColor = Accent;
                SetBorder(s, 3f, InkColor, 30f);
                var art = Resources.Load<Texture2D>("app-icon");
                if (art != null) s.backgroundImage = new StyleBackground(art);
                else
                {
                    var glyph = Text("p.", 64f, true);
                    glyph.style.color = Color.white;
                    glyph.style.unityTextAlign = TextAnchor.MiddleCenter;
                    icon.Add(glyph);
                }
                var badge = new VisualElement();
                var b = badge.style;
                b.position = Position.Absolute;
                b.right = -12f;
                b.top = -12f;
                b.width = 36f;
                b.height = 36f;
                b.backgroundColor = (Color)new Color32(0xFF, 0x8D, 0x73, 0xFF);
                SetBorder(b, 3f, InkColor, 18f);
                b.alignItems = Align.Center;
                b.justifyContent = Justify.Center;
                var one = Text("1", 18f, true);
                one.style.color = InkColor;
                badge.Add(one);
                icon.Add(badge);
                return icon;
            }
        }
    }
}
