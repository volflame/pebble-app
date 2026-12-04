using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Settings (22): everything works with or without a slate (notifications, the timer, the phone prompt); the timer
    /// note no longer contradicts itself; the page scrolls between the header and "connect a new slate". The daily nudge and quiet
    /// hours start off. Switched on, each shows its time(s) in a white box under it ("tap ... to edit" in its description);
    /// tapping a time opens iOS's own time wheel on the iPhone (<see cref="PebbleNativeTime"/>), and in the Editor an
    /// iOS-style wheel (hour, minute, am/pm) in a sheet from the bottom of the screen.
    /// </summary>
    public static partial class PebbleHifi
    {
        const string SettingsKey = "22-slate---timer";
        static readonly int[] NudgeRow = { 0, 0, 13, 0 }, QuietRow = { 0, 0, 13, 1 };
        // The page scrolls between Figma's gap under the header and its flexible gap above "connect a new slate".
        static readonly int[] SettingsTop = { 0, 0, 4 }, SettingsBottom = { 0, 0, 14 };

        /// <summary>An editable time: its tap, its name in "time_edit", the sheet's title, and its hour and minute variables.</summary>
        sealed class SettingsTime
        {
            public string Tap, Edit, Title, Hour, Minute;
            public int DefaultHour;
        }

        static readonly SettingsTime[] SettingsTimes =
        {
            new SettingsTime { Tap = "btn: nudge time", Edit = "nudge", Title = "daily nudge", Hour = "nudge_hour", Minute = "nudge_minute", DefaultHour = PebbleNudge.DefaultHour },
            new SettingsTime { Tap = "btn: quiet hours from", Edit = "quiet_from", Title = "sleep starts", Hour = "quiet_from", Minute = "quiet_from_minute", DefaultHour = PebbleNudge.DefaultQuietFrom },
            new SettingsTime { Tap = "btn: quiet hours to", Edit = "quiet_to", Title = "sleep ends", Hour = "quiet_to", Minute = "quiet_to_minute", DefaultHour = PebbleNudge.DefaultQuietTo },
            new SettingsTime { Tap = "btn: work hours from", Edit = "work_from", Title = "work starts", Hour = "work_from", Minute = "work_from_minute", DefaultHour = PebbleNudge.DefaultWorkFrom },
            new SettingsTime { Tap = "btn: work hours to", Edit = "work_to", Title = "work ends", Hour = "work_to", Minute = "work_to_minute", DefaultHour = PebbleNudge.DefaultWorkTo },
        };

        /// <summary>
        /// iPhone: <paramref name="time"/> is set on iOS's own wheel, which writes the time (saved, so the nudge moves with
        /// it) each time its wheels settle and clears <paramref name="editVar"/> when its sheet closes.
        /// </summary>
        static void ShowNativeTime(PebbleNode n, SettingsTime time, string editVar)
        {
            PebbleNativeTime.Show(time.Title, PebbleNudge.HourOf(n, time.Hour, time.DefaultHour), PebbleNudge.MinuteOf(n, time.Minute),
                (hour, minute) =>
                {
                    n.Set(time.Hour, hour.ToString(CultureInfo.InvariantCulture));
                    n.Set(time.Minute, minute.ToString(CultureInfo.InvariantCulture));
                    PebbleNudge.Save(n);
                },
                () =>
                {
                    if (n.S(editVar) == time.Edit) n.Set(editVar, string.Empty);
                });
        }

        static void ApplySettings(Dictionary<string, Board> boards)
        {
            var settings = boards[SettingsKey];
            foreach (var key in new[] { SettingsKey, "22b-slate-settings--not-connected" })
                boards[key].Decorate(new LabelDecorator("the timer is a hard stop", (n, _) => "when time’s up you can also add a minute or two if you need it"));
            // The names are just names (Figma's said "quiet hours · 10pm – 8am"); their times are in the box under each.
            settings.Decorate(new LabelDecorator("quiet hours", (n, _) => "quiet hours"));

            var part = settings.PhoneParts[0];
            var times = new SettingsTimesDecorator(part);
            settings.Decorate(times);
            foreach (var time in SettingsTimes)
            {
                var t = time;
                settings.OnTap(t.Tap, part, v => times.Element(v, t.Edit), f => f.Set("time_edit", t.Edit));
            }
            settings.OnTap("btn: time done", part, v => times.Element(v, "done"), f => f.Set("time_edit", string.Empty));
            settings.OnTap("btn: time sheet backdrop", part, v => times.Element(v, "backdrop"), f => f.Set("time_edit", string.Empty));

            foreach (var tap in settings.Taps)
            {
                var run = tap.Run;
                // The nudge and quiet-hours switches are saved (they schedule the notification); flipping one closes the sheet.
                if (tap.Name == "switch: daily nudge" || tap.Name == "switch: quiet hours")
                {
                    var toggle = run;
                    run = f =>
                    {
                        toggle(f);
                        f.Set("time_edit", string.Empty);
                        PebbleNudge.Save(f);
                    };
                }
                tap.Run = run;
            }
        }

        /// <summary>
        /// Settings 22: the scrolling page; a white box under "daily nudge" and "quiet hours" while they are on, with their
        /// times (each a tap target); and the sheet with the time wheel ("time_edit" says which time it edits).
        /// </summary>
        sealed class SettingsTimesDecorator : IBoardDecorator
        {
            static readonly Color Capsule = new Color32(0xEE, 0xEC, 0xE8, 0xFF);
            static readonly Color Rule = new Color32(0xE2, 0xE0, 0xDB, 0xFF);
            static readonly Color Shade = new Color(0f, 0f, 0f, 0.35f);
            readonly int[] part;

            public SettingsTimesDecorator(int[] part) => this.part = part;

            sealed class State
            {
                public VisualElement NudgeBox, QuietBox, Overlay, Backdrop, Done;
                public Label SheetTitle;
                public TimeWheel Hours, Minutes, Halves;
                public SettingsTime Editing;
                public readonly Dictionary<string, VisualElement> Rows = new Dictionary<string, VisualElement>();
                public readonly Dictionary<string, Label> Values = new Dictionary<string, Label>();
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return part;
                    yield return NudgeRow;
                    yield return QuietRow;
                    yield return SettingsTop;
                    yield return SettingsBottom;
                }
            }

            public VisualElement Element(BoardView v, string which)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return null;
                if (which == "done") return st.Done;
                if (which == "backdrop") return st.Backdrop;
                return st.Rows.TryGetValue(which, out var row) ? row : null;
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(part) is VisualElement page) || !(v.Get(NudgeRow) is VisualElement nudgeRow)
                    || !(v.Get(QuietRow) is VisualElement quietRow)) return;
                var st = new State();
                Scroll(v, page);

                st.NudgeBox = Box(nudgeRow);
                // One row: "remind me at" and the time ("tap the time to edit" is in the description above).
                st.NudgeBox.style.paddingTop = 4f;
                st.NudgeBox.style.paddingBottom = 4f;
                st.NudgeBox.Add(TimeRow(st, "remind me at", SettingsTimes[0]));
                // Two quiet ranges, every day: sleep and work.
                st.QuietBox = Box(quietRow);
                st.QuietBox.Add(RangeTitle("sleep", true));
                st.QuietBox.Add(TimeRow(st, "from", SettingsTimes[1]));
                st.QuietBox.Add(Divider());
                st.QuietBox.Add(TimeRow(st, "to", SettingsTimes[2]));
                st.QuietBox.Add(RangeTitle("work", false));
                st.QuietBox.Add(TimeRow(st, "from", SettingsTimes[3]));
                st.QuietBox.Add(Divider());
                st.QuietBox.Add(TimeRow(st, "to", SettingsTimes[4]));

                Sheet(v, st, page);
                v.Data[this] = st;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var n = v.Node;
                var nudgeOn = SlateSettingsDecorator.On(n, "nudge_off");
                var quietOn = SlateSettingsDecorator.On(n, "quiet_hours_off");
                st.NudgeBox.style.display = nudgeOn ? DisplayStyle.Flex : DisplayStyle.None;
                st.QuietBox.style.display = quietOn ? DisplayStyle.Flex : DisplayStyle.None;
                foreach (var t in SettingsTimes)
                    st.Values[t.Edit].text = PebbleNudge.Clock(PebbleNudge.HourOf(n, t.Hour, t.DefaultHour), PebbleNudge.MinuteOf(n, t.Minute));

                var edit = n.S("time_edit");
                var time = Array.Find(SettingsTimes, t => t.Edit == edit);
                var open = time != null && (time.Edit == "nudge" ? nudgeOn : quietOn);
                var native = PebbleNativeTime.Available;
                st.Overlay.style.display = open && !native ? DisplayStyle.Flex : DisplayStyle.None;
                if (!open)
                {
                    if (st.Editing != null && native) PebbleNativeTime.Close();
                    st.Editing = null;
                }
                else if (st.Editing != time)
                {
                    // Opening (or switching times): the wheels start at the time it has now.
                    st.Editing = time;
                    if (native)
                    {
                        ShowNativeTime(n, time, "time_edit");
                        return;
                    }
                    st.SheetTitle.text = time.Title;
                    var hour = PebbleNudge.HourOf(n, time.Hour, time.DefaultHour);
                    st.Hours.SetIndex((hour + 11) % 12);
                    st.Minutes.SetIndex(PebbleNudge.MinuteOf(n, time.Minute));
                    st.Halves.SetIndex(hour < 12 ? 0 : 1);
                }
            }

            /// <summary>Moves everything between the header and "connect a new slate" into a scroll view (no scroll bar).</summary>
            static void Scroll(BoardView v, VisualElement page)
            {
                if (!(v.Get(SettingsTop) is VisualElement top) || !(v.Get(SettingsBottom) is VisualElement bottom)
                    || top.parent != page || bottom.parent != page) return;
                var from = page.IndexOf(top) + 1;
                var to = page.IndexOf(bottom);
                if (to <= from) return;
                var scroll = new ScrollView(ScrollViewMode.Vertical)
                {
                    name = "settings scroll",
                    touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped,
                    verticalScrollerVisibility = ScrollerVisibility.Hidden,
                    horizontalScrollerVisibility = ScrollerVisibility.Hidden
                };
                scroll.style.flexGrow = 1f;
                scroll.style.flexShrink = 1f;
                scroll.style.flexBasis = 0f;
                scroll.style.alignSelf = Align.Stretch;
                // A gap between the scrolling content and "connect a new slate", and room at the end of the content so the
                // last row scrolls clear of the gap's edge.
                scroll.style.marginBottom = 16f;
                scroll.contentContainer.style.paddingBottom = 12f;
                var moving = new List<VisualElement>();
                for (var i = from; i < to; i++) moving.Add(page[i]);
                page.Insert(from, scroll);
                foreach (var e in moving) scroll.Add(e);
                bottom.style.display = DisplayStyle.None;
            }

            /// <summary>The white box under a switch row: the row wraps so the box takes a line of its own under the name and switch.</summary>
            static VisualElement Box(VisualElement row)
            {
                row.style.flexWrap = Wrap.Wrap;
                var box = new VisualElement();
                var s = box.style;
                s.width = Length.Percent(100f);
                s.marginTop = 20f;
                s.paddingLeft = 14f;
                s.paddingRight = 14f;
                s.paddingTop = 4f;
                s.paddingBottom = 10f;
                s.backgroundColor = Color.white;
                SetBorder(s, 0f, Color.clear, 14f);
                s.display = DisplayStyle.None;
                row.Add(box);
                return box;
            }

            /// <summary>
            /// "remind me at ... 7:00 pm": the whole row is the tap target; the time sits in a grey capsule. With a hint,
            /// the hint goes under the words and the capsule is centred on both.
            /// </summary>
            static VisualElement TimeRow(State st, string text, SettingsTime time, string hint = null)
            {
                var row = new VisualElement { name = "time: " + time.Edit };
                var s = row.style;
                s.flexDirection = FlexDirection.Row;
                s.alignItems = Align.Center;
                s.justifyContent = Justify.SpaceBetween;
                s.paddingTop = 8f;
                s.paddingBottom = 8f;
                if (hint == null) row.Add(Text(text, 17f, false));
                else
                {
                    var words = new VisualElement();
                    words.style.flexShrink = 1f;
                    words.Add(Text(text, 17f, false));
                    words.Add(Hint(hint));
                    row.Add(words);
                    s.paddingTop = 12f;
                    s.paddingBottom = 12f;
                }
                var capsule = new VisualElement();
                var c = capsule.style;
                c.backgroundColor = Capsule;
                SetBorder(c, 0f, Color.clear, 10f);
                c.paddingLeft = 12f;
                c.paddingRight = 12f;
                c.paddingTop = 5f;
                c.paddingBottom = 5f;
                var value = Text(string.Empty, 18f, true);
                capsule.Add(value);
                row.Add(capsule);
                st.Rows[time.Edit] = row;
                st.Values[time.Edit] = value;
                return row;
            }

            /// <summary>"sleep" / "work" over each quiet range: section titles, larger than the rows under them.</summary>
            static Label RangeTitle(string text, bool first)
            {
                var l = Text(text, 23f, true);
                l.style.marginTop = first ? 10f : 22f;
                l.style.marginBottom = 2f;
                return l;
            }

            static Label Hint(string text)
            {
                var l = Text(text, 14f, false);
                l.style.marginTop = 2f;
                l.style.whiteSpace = WhiteSpace.Normal;
                return l;
            }

            static VisualElement Divider()
            {
                // 2 px: the phone view is drawn scaled down, and a 1 px line under a pixel tall showed only where it
                // landed on a whole pixel (under "work" but not "sleep").
                var d = new VisualElement();
                d.style.height = 2f;
                d.style.backgroundColor = Rule;
                return d;
            }

            /// <summary>The sheet: a shade over the screen (tap it to close), and a white sheet with a title, "done" and the wheels.</summary>
            static void Sheet(BoardView v, State st, VisualElement page)
            {
                st.Overlay = new VisualElement { name = "time sheet", pickingMode = PickingMode.Ignore };
                Fill(st.Overlay.style);
                st.Overlay.style.display = DisplayStyle.None;
                st.Backdrop = new VisualElement { name = "time sheet backdrop" };
                Fill(st.Backdrop.style);
                st.Backdrop.style.backgroundColor = Shade;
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
                st.Done = new VisualElement { name = "time done" };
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
                // iOS's grey band behind the selected row, across all three wheels.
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
                Action<VisualElement> font = Player != null ? Player.SetUiFont : (Action<VisualElement>)null;
                st.Hours = new TimeWheel("wheel: hour", hours, 72f, font);
                st.Minutes = new TimeWheel("wheel: minute", minutes, 72f, font);
                st.Halves = new TimeWheel("wheel: am pm", new[] { "am", "pm" }, 72f, font);
                wheels.Add(st.Hours);
                wheels.Add(st.Minutes);
                wheels.Add(st.Halves);
                sheet.Add(wheels);
                Action<int> changed = _ => Write(v, st);
                st.Hours.Changed += changed;
                st.Minutes.Changed += changed;
                st.Halves.Changed += changed;

                page.Add(st.Overlay);
            }

            /// <summary>A wheel settled: the time it shows becomes the setting (saved, so the nudge moves with it).</summary>
            static void Write(BoardView v, State st)
            {
                var t = st.Editing;
                if (t == null) return;
                var hour = (st.Hours.Index + 1) % 12 + (st.Halves.Index == 1 ? 12 : 0);
                v.Node.Set(t.Hour, hour.ToString(CultureInfo.InvariantCulture));
                v.Node.Set(t.Minute, st.Minutes.Index.ToString(CultureInfo.InvariantCulture));
                PebbleNudge.Save(v.Node);
            }

            static void Fill(IStyle s)
            {
                s.position = Position.Absolute;
                s.left = 0f;
                s.top = 0f;
                s.right = 0f;
                s.bottom = 0f;
            }

            static Label Text(string text, float size, bool heading)
            {
                var l = new Label(text);
                l.style.fontSize = size;
                l.style.color = InkColor;
                l.style.paddingLeft = 0f;
                l.style.paddingRight = 0f;
                l.style.marginLeft = 0f;
                l.style.marginRight = 0f;
                if (heading) Player?.SetHeadingFont(l);
                else Player?.SetUiFont(l);
                return l;
            }
        }

        /// <summary>
        /// An iOS-style picker wheel: its values scroll under the middle row and settle on the nearest one when let go,
        /// with a little momentum. Tap a value above or below the middle to move to it; a mouse wheel steps one value per
        /// notch. Values fade with distance from the middle. <see cref="Changed"/> fires when it settles on a new value.
        /// </summary>
        public sealed class TimeWheel : VisualElement
        {
            public const float RowHeight = 38f;
            public const int VisibleRows = 5;
            const float Friction = 5f, SnapRate = 14f, MinFlick = 80f, MaxFlick = 1800f, TapSlop = 6f, FlickWindow = 0.1f;

            readonly VisualElement strip;
            readonly List<Label> labels = new List<Label>();
            readonly IVisualElementScheduledItem ticker;
            // Recent (time, offset) while dragging: the flick speed is taken over the last tenth of a second.
            readonly List<Vector2> samples = new List<Vector2>();
            float offset, velocity, downY, lastY, lastTime, travel;
            float? snapTo;
            bool dragging;
            int pointer = -1;

            public int Index { get; private set; }
            public event Action<int> Changed;

            public TimeWheel(string name, IList<string> values, float width, Action<VisualElement> font)
            {
                this.name = name;
                style.width = width;
                style.height = RowHeight * VisibleRows;
                style.flexShrink = 0f;
                style.overflow = Overflow.Hidden;
                strip = new VisualElement { pickingMode = PickingMode.Ignore };
                strip.style.position = Position.Absolute;
                strip.style.left = 0f;
                strip.style.right = 0f;
                strip.style.top = 0f;
                foreach (var value in values)
                {
                    var l = new Label(value) { pickingMode = PickingMode.Ignore };
                    var s = l.style;
                    s.height = RowHeight;
                    s.marginLeft = 0f;
                    s.marginRight = 0f;
                    s.marginTop = 0f;
                    s.marginBottom = 0f;
                    s.paddingLeft = 0f;
                    s.paddingRight = 0f;
                    s.paddingTop = 0f;
                    s.paddingBottom = 0f;
                    s.fontSize = 22f;
                    s.color = InkColor;
                    s.unityTextAlign = TextAnchor.MiddleCenter;
                    font?.Invoke(l);
                    labels.Add(l);
                    strip.Add(l);
                }
                Add(strip);
                RegisterCallback<PointerDownEvent>(OnDown);
                RegisterCallback<PointerMoveEvent>(OnMove);
                RegisterCallback<PointerUpEvent>(OnUp);
                RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
                RegisterCallback<WheelEvent>(OnWheel);
                ticker = schedule.Execute(Tick).Every(16);
                ticker.Pause();
                Layout();
            }

            float Max => (labels.Count - 1) * RowHeight;

            /// <summary>Shows a value at once, without firing <see cref="Changed"/>.</summary>
            public void SetIndex(int i)
            {
                Index = Mathf.Clamp(i, 0, labels.Count - 1);
                offset = Index * RowHeight;
                velocity = 0f;
                snapTo = null;
                ticker.Pause();
                Layout();
            }

            /// <summary>Selects a value as if the wheel had been turned to it (the self-test).</summary>
            public void Pick(int i)
            {
                SetIndex(i);
                Changed?.Invoke(Index);
            }

            void OnDown(PointerDownEvent e)
            {
                if (pointer >= 0) return;
                pointer = e.pointerId;
                this.CapturePointer(pointer);
                dragging = true;
                snapTo = null;
                ticker.Pause();
                downY = lastY = e.localPosition.y;
                travel = 0f;
                velocity = 0f;
                lastTime = Time.realtimeSinceStartup;
                samples.Clear();
                samples.Add(new Vector2(lastTime, offset));
                e.StopPropagation();
            }

            void OnMove(PointerMoveEvent e)
            {
                if (!dragging || e.pointerId != pointer) return;
                var y = e.localPosition.y;
                var dy = y - lastY;
                lastY = y;
                travel = Mathf.Max(travel, Mathf.Abs(y - downY));
                var now = Time.realtimeSinceStartup;
                lastTime = now;
                // Past either end it drags at a third of the speed.
                offset -= offset < 0f || offset > Max ? dy / 3f : dy;
                samples.Add(new Vector2(now, offset));
                while (samples.Count > 2 && now - samples[1].x > FlickWindow) samples.RemoveAt(0);
                Layout();
                e.StopPropagation();
            }

            void OnUp(PointerUpEvent e)
            {
                if (!dragging || e.pointerId != pointer) return;
                if (travel < TapSlop)
                {
                    var rows = Mathf.FloorToInt(e.localPosition.y / RowHeight) - VisibleRows / 2;
                    velocity = 0f;
                    snapTo = Mathf.Clamp(Mathf.Round(offset / RowHeight) + rows, 0f, labels.Count - 1) * RowHeight;
                }
                if (this.HasPointerCapture(pointer)) this.ReleasePointer(pointer);
                EndDrag();
                e.StopPropagation();
            }

            void EndDrag()
            {
                if (!dragging) return;
                dragging = false;
                pointer = -1;
                // The flick: how far it went over the last tenth of a second. A finger's moves can arrive several to a
                // frame, and their speed one by one (a distance over almost no time) once sent the wheel to its end.
                var now = Time.realtimeSinceStartup;
                velocity = 0f;
                if (samples.Count > 0 && now - lastTime <= 0.08f)
                {
                    var from = samples[0];
                    var span = now - from.x;
                    if (span >= 0.02f) velocity = Mathf.Clamp((offset - from.y) / span, -MaxFlick, MaxFlick);
                }
                samples.Clear();
                ticker.Resume();
            }

            void OnWheel(WheelEvent e)
            {
                if (dragging || Mathf.Approximately(e.delta.y, 0f)) return;
                var from = snapTo ?? Mathf.Round(offset / RowHeight) * RowHeight;
                snapTo = Mathf.Clamp(from + Mathf.Sign(e.delta.y) * RowHeight, 0f, Max);
                velocity = 0f;
                ticker.Resume();
                e.StopPropagation();
            }

            void Tick()
            {
                if (dragging) return;
                var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                if (!snapTo.HasValue && Mathf.Abs(velocity) > MinFlick && offset >= 0f && offset <= Max)
                {
                    offset = Mathf.Clamp(offset + velocity * dt, 0f, Max);
                    velocity *= Mathf.Exp(-Friction * dt);
                    if (offset <= 0f || offset >= Max) velocity = 0f;
                }
                else
                {
                    var target = snapTo ?? Mathf.Clamp(Mathf.Round(offset / RowHeight), 0f, labels.Count - 1) * RowHeight;
                    offset = Mathf.Lerp(offset, target, 1f - Mathf.Exp(-SnapRate * dt));
                    if (Mathf.Abs(offset - target) < 0.5f)
                    {
                        offset = target;
                        snapTo = null;
                        velocity = 0f;
                        ticker.Pause();
                        var i = Mathf.RoundToInt(target / RowHeight);
                        if (i != Index)
                        {
                            Index = i;
                            Changed?.Invoke(i);
                        }
                    }
                }
                Layout();
            }

            void Layout()
            {
                strip.style.translate = new Translate(0f, RowHeight * (VisibleRows / 2) - offset);
                for (var i = 0; i < labels.Count; i++)
                {
                    var d = Mathf.Abs(i * RowHeight - offset) / RowHeight;
                    labels[i].style.opacity = Mathf.Clamp(1f - 0.3f * d, 0.15f, 1f);
                }
            }
        }
    }
}
