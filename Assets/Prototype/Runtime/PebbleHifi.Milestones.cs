using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Milestones (15). A milestone is a sprint you set yourself: "N more drawings" from the moment it is set (1 to 30),
    /// not a running total, and it can't be changed once set. The welcome sequence sets the first; the drawing that
    /// reaches one brings up a window for the next, on the cairn it lands on. "set up later" leaves it unset: drawings
    /// still add stones and the count, the box says "milestone not set", and "set up milestone" (top right of the cairns)
    /// opens the window again. Setting one asks first, on the ✕ / ✓ panel, and it counts the drawings from then on. Each
    /// milestone reached is a dashed line across the cairn at its stone, "1st milestone: 5 drawings" above it on the
    /// left. The count box at the bottom swipes between how many more to go and how many drawings in all, with two dots.
    /// </summary>
    public static partial class PebbleHifi
    {
        static readonly string[] CairnKeys = { "15-cairn", "10c-cairn--today", "10d-cairn--1--landed", "12c-cairn--today", "12d-cairn--1--landed" };
        static readonly string[] LandingKeys = { "10d-cairn--1--landed", "12d-cairn--1--landed" };
        public const int MaxMilestone = 30;
        /// <summary>Every milestone set, oldest first: "start:size" pairs, start being the drawings done when it was set.</summary>
        public const string MilestonesVar = "milestones";
        /// <summary>The window: the number typed, what's wrong with it, whether "set this milestone?" is up, whether
        /// "set up milestone" opened it, and the screen where "set up later" put away the one a milestone brought up.</summary>
        const string DraftVar = "goal_draft", ErrorVar = "goal_error", ConfirmVar = "goal_confirm", OpenVar = "goal_open", LaterVar = "goal_later";
        const string FieldHint = "tap the box to type a number from 1 to 30.";
        static readonly Color ErrorRed = new Color32(0xB0, 0x30, 0x20, 0xFF);
        static readonly Color WindowDim = new Color32(0x2B, 0x2A, 0x28, 0x59);
        /// <summary>v.Data keys the cairn shares with the count box and the window: the count shown (a new stone counts
        /// once it lands), whether it has landed, and whether it has sunk in (a moment later, when the window may come up).</summary>
        static readonly object CairnShownKey = new object(), CairnLandedKey = new object(), CairnSettledKey = new object();

        public struct Milestone
        {
            public int Start, Size;
            public int End => Start + Size;
        }

        public static List<Milestone> Milestones(IFlow f)
        {
            var list = new List<Milestone>();
            foreach (var part in (f.S(MilestonesVar) ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var bits = part.Split(':');
                if (bits.Length == 2 && int.TryParse(bits[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var start)
                    && int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var size) && size > 0)
                    list.Add(new Milestone { Start = start, Size = size });
            }
            return list;
        }

        /// <summary>The milestone being worked towards with <paramref name="count"/> drawings done, if any.</summary>
        static Milestone? Current(List<Milestone> list, int count) =>
            list.Count > 0 && count < list[list.Count - 1].End ? list[list.Count - 1] : (Milestone?)null;

        public static bool HasCurrentMilestone(IFlow f) => Current(Milestones(f), DaysOf(f)) != null;

        static int DaysOf(IFlow f) => int.TryParse(f.S("days"), out var d) ? Mathf.Max(0, d) : 0;

        public static string Ordinal(int n)
        {
            var teen = n % 100 >= 11 && n % 100 <= 13;
            var suffix = teen ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
            return n.ToString(CultureInfo.InvariantCulture) + suffix;
        }

        static string Drawings(int n) => n == 1 ? "drawing" : "drawings";

        /// <summary>What's wrong with the number typed, or null when it can be set.</summary>
        public static string MilestoneProblem(string typed)
        {
            if (!int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return "type how many more drawings: a number from 1 to 30.";
            if (n < 1) return "a milestone is at least 1 drawing.";
            if (n > MaxMilestone) return "30 is the most for one milestone.";
            return null;
        }

        /// <summary>"set milestone": checks the number, then asks "set this milestone?".</summary>
        static void AskMilestone(IFlow f)
        {
            var problem = MilestoneProblem(f.S(DraftVar));
            f.Set(ErrorVar, problem ?? string.Empty);
            f.Set(ConfirmVar, problem == null);
        }

        /// <summary>✓ on "set this milestone?": it starts now, counting the drawings from here.</summary>
        static void CommitMilestone(IFlow f)
        {
            f.Set(ConfirmVar, false);
            var problem = MilestoneProblem(f.S(DraftVar));
            if (problem != null)
            {
                f.Set(ErrorVar, problem);
                return;
            }
            var days = DaysOf(f);
            // One at a time, and never changed: a milestone still ahead stays as it is.
            if (Current(Milestones(f), days) != null) return;
            var size = int.Parse(f.S(DraftVar), NumberStyles.None, CultureInfo.InvariantCulture);
            var text = f.S(MilestonesVar) ?? string.Empty;
            f.Set(MilestonesVar, (text.Length > 0 ? text + "," : string.Empty)
                + days.ToString(CultureInfo.InvariantCulture) + ":" + size.ToString(CultureInfo.InvariantCulture));
            ResetMilestoneWindow(f);
        }

        static void ResetMilestoneWindow(IFlow f)
        {
            f.Set(DraftVar, string.Empty);
            f.Set(ErrorVar, string.Empty);
            f.Set(ConfirmVar, false);
            f.Set(OpenVar, false);
            f.Set(LaterVar, string.Empty);
        }

        /// <summary>Drops milestones the drawings no longer reach the start of (the wizard taking drawings away): the
        /// first one not reached any more is the one being worked towards again.</summary>
        public static void TrimMilestones(IFlow f)
        {
            var days = DaysOf(f);
            var kept = new List<string>();
            foreach (var m in Milestones(f))
            {
                if (m.Start > days) break;
                kept.Add(m.Start.ToString(CultureInfo.InvariantCulture) + ":" + m.Size.ToString(CultureInfo.InvariantCulture));
                if (m.End > days) break;
            }
            var text = string.Join(",", kept);
            if (text != (f.S(MilestonesVar) ?? string.Empty)) f.Set(MilestonesVar, text);
        }

        /// <summary>Wizard: reach a milestone now, drawing the rest of the one being worked towards, or setting one of 5
        /// and drawing it, so the cairn gets another dashed line.</summary>
        public static void WizardReachMilestone(PebbleNode n)
        {
            var list = Milestones(n);
            var days = DaysOf(n);
            var current = Current(list, days);
            if (current == null)
            {
                var text = n.S(MilestonesVar) ?? string.Empty;
                n.Set(MilestonesVar, (text.Length > 0 ? text + "," : string.Empty) + days.ToString(CultureInfo.InvariantCulture) + ":5");
                current = new Milestone { Start = days, Size = 5 };
            }
            n.SetDrawings(current.Value.End);
        }

        /// <summary>Wizard: the milestones set, e.g. "5 ✓ · 4 (3 to go)".</summary>
        public static string MilestoneSummary(IFlow f)
        {
            var days = DaysOf(f);
            var parts = new List<string>();
            foreach (var m in Milestones(f))
                parts.Add(m.End <= days ? m.Size + " ✓" : $"{m.Size} ({m.End - days} to go)");
            return parts.Count == 0 ? "none" : string.Join(" · ", parts);
        }

        static void ApplyMilestones(Dictionary<string, Board> boards)
        {
            foreach (var key in CairnKeys)
            {
                var board = boards[key];
                if (key != "15-cairn") board.Decorate(new CairnBackdropDecorator());
                // The count box writes its own texts (how many more to go, or the count), so no Figma "days" binding.
                board.TextFrom.RemoveAll(kv => kv.Key == "days");
                board.Decorate(new MilestoneBubbleDecorator(key == "15-cairn" || Array.IndexOf(LandingKeys, key) >= 0));
                // The box's big count and its word ("11 drawings") sit on one baseline: the word's box bottom-aligns
                // with the number's, so it is lifted by the difference in their descents.
                int[] word = { 0, 0, 11, 0, 1 };
                board.Decorate(new TweakDecorator(true, new[] { word }, v =>
                {
                    if (v.Get(word) is VisualElement e) e.style.marginBottom = CountWordLift;
                }));
            }

            // The window: on milestones, and on the two cairns a finished drawing lands on.
            foreach (var key in new[] { "15-cairn", LandingKeys[0], LandingKeys[1] })
            {
                var board = boards[key];
                var part = board.PhoneParts[0];
                var screen = key;
                var window = new MilestoneWindowDecorator(part, key);
                board.Decorate(window);
                board.OnTap("btn: set milestone", part, v => window.Element(v, "set"), AskMilestone);
                board.OnTap("btn: set up later", part, v => window.Element(v, "later"), f =>
                {
                    f.Set(OpenVar, false);
                    f.Set(LaterVar, screen);
                    f.Set(ConfirmVar, false);
                    f.Set(ErrorVar, string.Empty);
                });
                board.OnTap("btn: set up milestone", part, v => window.Element(v, "setup"), f =>
                {
                    f.Set(ErrorVar, string.Empty);
                    f.Set(OpenVar, true);
                });
                board.OnTap("btn: milestone yes", part, v => window.Element(v, "yes"), CommitMilestone);
                board.OnTap("btn: milestone no", part, v => window.Element(v, "no"), f => f.Set(ConfirmVar, false));
                board.OnTap("btn: milestone veil", part, v => window.Element(v, "veil"), f => f.Set(ConfirmVar, false));
            }
            // Leaving milestones, or finishing the next drawing, closes the window and forgets "not now".
            Before(boards, "15-cairn", "btn: back", ResetMilestoneWindow);
            Before(boards, "10-keep-or-toss", "btn: keep", ResetMilestoneWindow);
            Before(boards, "10-keep-or-toss", "btn: toss", ResetMilestoneWindow);
        }

        const float CountWordLift = 8f;

        /// <summary>A milestone reached, on the cairn: a dashed line across at the stone that reached it, "1st milestone:
        /// 5 drawings" above it on the left. <paramref name="y"/> is the line's y in the cairn's content.</summary>
        static VisualElement MilestoneMark(int ordinal, int size, float y, float width)
        {
            const float LabelHeight = 28f, Side = 18f, DashLength = 10f, DashGap = 6f, Thickness = 2f;
            var mark = new VisualElement { name = "milestone mark", pickingMode = PickingMode.Ignore };
            var s = mark.style;
            s.position = Position.Absolute;
            s.left = 0f;
            s.width = width;
            s.top = y - LabelHeight;
            s.height = LabelHeight + Thickness;
            var label = MilestoneText($"{Ordinal(ordinal)} milestone: {size} {Drawings(size)}", 16f, true);
            var ls = label.style;
            ls.position = Position.Absolute;
            ls.left = Side;
            ls.top = 0f;
            ls.height = LabelHeight - 4f;
            ls.whiteSpace = WhiteSpace.NoWrap;
            ls.paddingLeft = 8f;
            ls.paddingRight = 8f;
            ls.unityTextAlign = TextAnchor.MiddleLeft;
            ls.backgroundColor = new Color(1f, 1f, 1f, 0.85f);
            SetBorder(ls, 0f, Color.clear, 10f);
            mark.Add(label);
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            var lines = line.style;
            lines.position = Position.Absolute;
            lines.left = Side;
            lines.right = Side;
            lines.top = LabelHeight;
            lines.height = Thickness;
            lines.flexDirection = FlexDirection.Row;
            lines.overflow = Overflow.Hidden;
            for (var x = 0f; x < width - 2f * Side; x += DashLength + DashGap)
            {
                var dash = new VisualElement { pickingMode = PickingMode.Ignore };
                dash.style.width = DashLength;
                dash.style.height = Thickness;
                dash.style.marginRight = DashGap;
                dash.style.flexShrink = 0f;
                dash.style.backgroundColor = InkColor;
                line.Add(dash);
            }
            mark.Add(line);
            return mark;
        }

        static Label MilestoneText(string text, float size, bool heading)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            var s = l.style;
            s.fontSize = size;
            s.color = InkColor;
            s.marginLeft = 0f;
            s.marginRight = 0f;
            s.marginTop = 0f;
            s.marginBottom = 0f;
            s.paddingLeft = 0f;
            s.paddingRight = 0f;
            s.whiteSpace = WhiteSpace.Normal;
            if (heading) Player?.SetHeadingFont(l);
            else Player?.SetUiFont(l);
            return l;
        }

        static VisualElement MilestoneButton(string name, string text, bool primary)
        {
            var b = new VisualElement { name = name };
            var s = b.style;
            s.height = 56f;
            s.flexShrink = 0f;
            s.justifyContent = Justify.Center;
            s.alignItems = Align.Center;
            s.backgroundColor = primary ? Accent : Color.white;
            SetBorder(s, primary ? 0f : 2f, primary ? Color.clear : (Color)new Color32(0xCC, 0xCC, 0xCC, 0xFF), 28f);
            var l = MilestoneText(text, 21f, true);
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            b.Add(l);
            return b;
        }

        static void ShowIf(VisualElement e, bool shown)
        {
            if (e != null) e.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>"set this milestone?" on the ✕ / ✓ panel, for the number typed.</summary>
        static void SetConfirmText(Label title, Label body, IFlow f)
        {
            int.TryParse(f.S(DraftVar), NumberStyles.None, CultureInfo.InvariantCulture, out var size);
            title.text = "set this milestone?";
            body.text = $"{size} more {Drawings(size)}, counted from now. you can't change it until you reach it.";
        }

        /// <summary>
        /// The number box for a milestone, "more drawings" beside it, and a line under it that says what to do (or
        /// what's wrong). Typing keeps digits only and stops at 30. It isn't focused when it appears: a tap on it brings
        /// up the iPhone's number pad.
        /// </summary>
        sealed class MilestoneEntry
        {
            public readonly VisualElement Root;
            public readonly TextField Field;
            readonly Label unit, hint;

            public MilestoneEntry(BoardView v)
            {
                Root = new VisualElement { name = "milestone entry" };
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.justifyContent = Justify.Center;
                Field = new TextField { name = "milestone number", maxLength = 2 };
                Field.keyboardType = TouchScreenKeyboardType.NumberPad;
                var fs = Field.style;
                fs.width = 104f;
                fs.flexShrink = 0f;
                fs.marginLeft = 0f;
                fs.marginRight = 0f;
                fs.marginTop = 0f;
                fs.marginBottom = 0f;
                var input = Field.Q(className: TextField.inputUssClassName);
                if (input != null)
                {
                    var i = input.style;
                    i.height = 72f;
                    i.backgroundColor = Color.white;
                    SetBorder(i, 2f, InkColor, 18f);
                    i.fontSize = 40f;
                    i.color = InkColor;
                    i.unityTextAlign = TextAnchor.MiddleCenter;
                    Player?.SetHeadingFont(input);
                }
                var field = Field;
                Field.RegisterValueChangedCallback(e =>
                {
                    var digits = new StringBuilder();
                    foreach (var c in e.newValue ?? string.Empty)
                        if (c >= '0' && c <= '9') digits.Append(c);
                    var typed = digits.ToString();
                    var capped = int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var k) && k > MaxMilestone;
                    if (capped) typed = MaxMilestone.ToString(CultureInfo.InvariantCulture);
                    if (typed != e.newValue) field.SetValueWithoutNotify(typed);
                    v.Node.Set(DraftVar, typed);
                    v.Node.Set(ErrorVar, capped ? "30 is the most for one milestone." : string.Empty);
                });
                row.Add(Field);
                unit = MilestoneText("more drawings", 24f, true);
                unit.style.marginLeft = 14f;
                unit.style.whiteSpace = WhiteSpace.NoWrap;
                row.Add(unit);
                Root.Add(row);
                hint = MilestoneText(FieldHint, 15f, false);
                hint.name = "milestone hint";
                hint.style.marginTop = 10f;
                hint.style.unityTextAlign = TextAnchor.MiddleCenter;
                Root.Add(hint);
            }

            public bool Focused => Field.focusController?.focusedElement == Field;

            /// <summary>Puts the keyboard away, unless the tap was on the box itself.</summary>
            public void BlurUnless(IEventHandler target)
            {
                if (target is VisualElement t && (t == Field || Field.Contains(t))) return;
                Field.Blur();
            }

            public void Refresh(IFlow f)
            {
                var typed = f.S(DraftVar);
                if (Field.value != typed && !Focused) Field.SetValueWithoutNotify(typed);
                unit.text = typed == "1" ? "more drawing" : "more drawings";
                var problem = f.S(ErrorVar);
                hint.text = problem.Length > 0 ? problem : FieldHint;
                hint.style.color = problem.Length > 0 ? ErrorRed : InkColor;
            }
        }

        /// <summary>
        /// 15, 10d, 12d: the window that sets the next milestone. It comes up by itself on the cairn a drawing lands on,
        /// once the drawing that reaches a milestone has landed, and from "set up milestone", a pill at the top right that
        /// shows while there's no milestone to work towards. On milestones it sits below the header, so the back arrow
        /// still works. "set up later" puts it away; "set milestone" asks "set this milestone?" with ✕ and ✓.
        /// </summary>
        sealed class MilestoneWindowDecorator : IBoardDecorator
        {
            const float Below = 168f;
            static readonly int[] Header = { 0, 0, 5 };
            static readonly object Key = new object();
            readonly int[] part;
            readonly string screen;
            readonly bool landing;

            sealed class State
            {
                public MilestoneWindowDecorator Owner;
                public VisualElement Veil, Card, Set, Later, ConfirmVeil, ConfirmPanel, No, Yes;
                public Label Title, Body, ConfirmTitle, ConfirmBody, Setup;
                public MilestoneEntry Entry;
            }

            public MilestoneWindowDecorator(int[] part, string screen)
            {
                this.part = part;
                this.screen = screen;
                landing = screen != "15-cairn";
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return part;
                    yield return Header;
                }
            }

            public VisualElement Element(BoardView v, string which)
            {
                if (!(v.Data.TryGetValue(Key, out var o) && o is State st)) return null;
                switch (which)
                {
                    case "setup": return st.Setup;
                    case "set": return st.Set;
                    case "later": return st.Later;
                    case "yes": return st.Yes;
                    case "no": return st.No;
                    case "veil": return st.ConfirmVeil;
                }
                return null;
            }

            public static void Update(BoardView v)
            {
                if (v.Data.TryGetValue(Key, out var o) && o is State st) st.Owner.Refresh(v);
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(part) is VisualElement root)) return;
                var st = new State { Owner = this };
                st.Veil = new VisualElement { name = "milestone window veil" };
                var vs = st.Veil.style;
                vs.position = Position.Absolute;
                vs.left = 0f;
                vs.right = 0f;
                // On the cairn a drawing lands on, over everything (a tap there would go on to the next screen).
                vs.top = landing ? 0f : Below;
                vs.bottom = 0f;
                vs.backgroundColor = WindowDim;
                st.Veil.pickingMode = PickingMode.Position;

                st.Card = new VisualElement { name = "milestone window" };
                var cs = st.Card.style;
                cs.position = Position.Absolute;
                cs.left = 18f;
                cs.right = 18f;
                cs.top = Below + 14f;
                cs.backgroundColor = Color.white;
                SetBorder(cs, 2f, InkColor, 24f);
                cs.paddingLeft = 22f;
                cs.paddingRight = 22f;
                cs.paddingTop = 22f;
                cs.paddingBottom = 20f;
                st.Card.pickingMode = PickingMode.Position;
                st.Title = MilestoneText(string.Empty, 26f, true);
                st.Card.Add(st.Title);
                st.Body = MilestoneText(string.Empty, 16f, false);
                st.Body.style.marginTop = 8f;
                st.Card.Add(st.Body);
                st.Entry = new MilestoneEntry(v);
                st.Entry.Root.style.marginTop = 18f;
                st.Card.Add(st.Entry.Root);
                st.Set = MilestoneButton("milestone set", "set milestone", true);
                st.Set.style.marginTop = 20f;
                st.Card.Add(st.Set);
                st.Later = MilestoneButton("milestone set up later", "set up later", false);
                st.Later.style.marginTop = 10f;
                st.Card.Add(st.Later);
                // A tap anywhere else puts the number pad away (it has no return key), and never reaches the screen below.
                foreach (var e in new[] { st.Veil, st.Card })
                    e.RegisterCallback<ClickEvent>(evt =>
                    {
                        st.Entry.BlurUnless(evt.target);
                        evt.StopPropagation();
                    });
                root.Add(st.Veil);
                root.Add(st.Card);

                // "set up milestone": top right of the header, out of its flow (Figma's spacing leaves it alone).
                if (v.Get(Header) is VisualElement header)
                {
                    var pill = MilestoneText("set up milestone", 14f, false);
                    pill.name = "set up milestone";
                    pill.pickingMode = PickingMode.Position;
                    var ps = pill.style;
                    ps.position = Position.Absolute;
                    ps.right = 0f;
                    ps.top = 6f;
                    ps.whiteSpace = WhiteSpace.NoWrap;
                    ps.paddingLeft = 11f;
                    ps.paddingRight = 11f;
                    ps.paddingTop = 6f;
                    ps.paddingBottom = 6f;
                    ps.unityTextAlign = TextAnchor.MiddleCenter;
                    ps.backgroundColor = Color.white;
                    SetBorder(ps, 2f, InkColor, 18f);
                    header.Add(pill);
                    st.Setup = pill;
                }

                if (MakeConfirmPanel("milestone confirm", out var veil, out var panel, out var title, out var body, out var no, out var yes))
                {
                    st.ConfirmVeil = veil;
                    st.ConfirmPanel = panel;
                    st.ConfirmTitle = title;
                    st.ConfirmBody = body;
                    st.No = no;
                    st.Yes = yes;
                    body.style.whiteSpace = WhiteSpace.Normal;
                    body.style.height = StyleKeyword.Auto;
                    root.Add(veil);
                    root.Add(panel);
                }
                v.Data[Key] = st;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(Key, out var o) && o is State st)) return;
                var n = v.Node;
                var list = Milestones(n);
                var days = DaysOf(n);
                var unset = Current(list, days) == null;
                // On a cairn a drawing lands on, nothing shows until the stone has landed, and the window not until a
                // moment after.
                var landed = !landing || (v.Data.TryGetValue(CairnLandedKey, out var l) && l is bool b && b);
                var settled = !landing || (v.Data.TryGetValue(CairnSettledKey, out var t) && t is bool sunk && sunk);
                // The drawing that reached a milestone brings the window up (until "set up later").
                var prompted = landing && n.B("stone_new") && list.Count > 0 && list[list.Count - 1].End == days && n.S(LaterVar) != screen;
                var open = unset && settled && (n.B(OpenVar) || prompted);
                var asking = open && n.B(ConfirmVar) && st.ConfirmPanel != null;
                ShowIf(st.Setup, unset && landed && !open);
                ShowIf(st.Veil, open);
                ShowIf(st.Card, open);
                ShowIf(st.ConfirmVeil, asking);
                ShowIf(st.ConfirmPanel, asking);
                if (!open || asking) st.Entry.Field.Blur();
                if (!open) return;
                st.Veil.BringToFront();
                st.Card.BringToFront();
                if (asking)
                {
                    st.ConfirmVeil.BringToFront();
                    st.ConfirmPanel.BringToFront();
                    SetConfirmText(st.ConfirmTitle, st.ConfirmBody, n);
                }
                if (prompted && !n.B(OpenVar))
                {
                    var size = list[list.Count - 1].Size;
                    st.Title.text = "milestone reached!";
                    st.Body.text = $"that's all {size} {Drawings(size)} you set. how many more for your next milestone? it counts from now, and once it's set it can't be changed.";
                }
                else if (list.Count == 0)
                {
                    st.Title.text = "set your first milestone";
                    st.Body.text = "how many more drawings will you do? a milestone counts from now, not from zero: set 5 and you reach it 5 drawings from now. once it's set, it can't be changed.";
                }
                else
                {
                    st.Title.text = "set your next milestone";
                    st.Body.text = "you reached your last one. how many more drawings for the next? it counts from now, and once it's set it can't be changed.";
                }
                st.Entry.Refresh(n);
            }
        }

        /// <summary>
        /// The cairns' count box: a fixed width, with two texts it swipes between (either way turns to the other) and
        /// two dots under them for which is showing. The first says how many more drawings until the milestone ("3 more
        /// to go / to hit your goal of 5!"), the second how many drawings in all. Figma's own labels show them.
        /// </summary>
        sealed class MilestoneBubbleDecorator : IBoardDecorator
        {
            static readonly int[] Box = { 0, 0, 11 }, Row = { 0, 0, 11, 0 }, Number = { 0, 0, 11, 0, 0 }, Word = { 0, 0, 11, 0, 1 }, Line = { 0, 0, 11, 1 };
            static readonly object Key = new object();
            const float Width = 346f, Shift = 120f, Turn = 0.16f, Swipe = 28f;
            /// <summary>Whether the screen has "set up milestone" at the top right.</summary>
            readonly bool setup;

            sealed class State
            {
                public MilestoneBubbleDecorator Owner;
                public VisualElement Box, Texts;
                public TextElement Number, Word, Line;
                public readonly VisualElement[] Dots = new VisualElement[2];
                public int Page;
                public Vector2? Down;
                public bool Swiped, Turning;
            }

            public MilestoneBubbleDecorator(bool setup) => this.setup = setup;

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return Box;
                    yield return Row;
                    yield return Number;
                    yield return Word;
                    yield return Line;
                }
            }

            public static VisualElement BoxOf(BoardView v) => v.Data.TryGetValue(Key, out var o) && o is State st ? st.Box : null;

            public static void Update(BoardView v)
            {
                if (v.Data.TryGetValue(Key, out var o) && o is State st) st.Owner.Refresh(v);
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(Box) is VisualElement box) || !(v.Get(Row) is VisualElement row) || !(v.Get(Line) is VisualElement line)) return;
                var st = new State { Owner = this, Box = box, Number = v.Get(Number) as TextElement, Word = v.Get(Word) as TextElement, Line = line as TextElement };
                box.name = "milestone count";
                box.pickingMode = PickingMode.Position;
                box.style.width = Width;
                box.style.overflow = Overflow.Hidden;
                box.style.alignItems = Align.Center;
                // A little higher than Figma's, to make room for the dots.
                box.style.translate = new Translate(Length.Percent(-50f), -12f);
                var texts = new VisualElement { name = "milestone count texts", pickingMode = PickingMode.Ignore };
                texts.style.alignItems = Align.Center;
                texts.style.alignSelf = Align.Stretch;
                box.Insert(box.IndexOf(row), texts);
                row.RemoveFromHierarchy();
                line.RemoveFromHierarchy();
                texts.Add(row);
                texts.Add(line);
                line.style.marginTop = 2f;
                // A little more room between the big number and its words ("5 more to go") than Figma's 8 px.
                if (st.Number != null) st.Number.style.marginRight = 6f;
                st.Texts = texts;

                var dots = new VisualElement { name = "milestone count dots" };
                dots.style.flexDirection = FlexDirection.Row;
                dots.style.justifyContent = Justify.Center;
                dots.style.paddingTop = 4f;
                for (var i = 0; i < 2; i++)
                {
                    var page = i;
                    var hit = new VisualElement { name = "milestone count dot " + (i + 1) };
                    hit.style.paddingLeft = 5f;
                    hit.style.paddingRight = 5f;
                    hit.style.paddingTop = 3f;
                    hit.style.paddingBottom = 3f;
                    var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                    dot.style.width = 8f;
                    dot.style.height = 8f;
                    SetBorder(dot.style, 0f, Color.clear, 4f);
                    hit.Add(dot);
                    hit.RegisterCallback<ClickEvent>(e =>
                    {
                        e.StopPropagation();
                        if (st.Page != page) TurnTo(v, st, page == 1 ? -1 : 1, page);
                    });
                    st.Dots[i] = dot;
                    dots.Add(hit);
                }
                box.Add(dots);

                // A sideways swipe turns to the other text; it isn't a tap.
                box.RegisterCallback<PointerDownEvent>(e =>
                {
                    st.Down = (Vector2)e.position;
                    st.Swiped = false;
                }, TrickleDown.TrickleDown);
                box.RegisterCallback<PointerMoveEvent>(e => Track(v, st, (Vector2)e.position), TrickleDown.TrickleDown);
                box.RegisterCallback<PointerUpEvent>(e =>
                {
                    Track(v, st, (Vector2)e.position);
                    st.Down = null;
                }, TrickleDown.TrickleDown);
                box.RegisterCallback<ClickEvent>(e =>
                {
                    if (!st.Swiped) return;
                    st.Swiped = false;
                    e.StopPropagation();
                }, TrickleDown.TrickleDown);
                v.Data[Key] = st;
                Refresh(v);
            }

            static void Track(BoardView v, State st, Vector2 at)
            {
                if (st.Down == null || st.Swiped) return;
                var d = at - st.Down.Value;
                if (Mathf.Abs(d.x) < Swipe || Mathf.Abs(d.x) < Mathf.Abs(d.y) * 1.2f) return;
                st.Swiped = true;
                // Either way turns to the other text: a swipe right shows the second, a swipe left goes back to the first.
                TurnTo(v, st, d.x > 0f ? 1 : -1, 1 - st.Page);
            }

            /// <summary>The text slides out the way of the swipe, fading, and the other slides in from the far side.</summary>
            static void TurnTo(BoardView v, State st, int direction, int page)
            {
                if (st.Turning) return;
                st.Turning = true;
                var t = st.Texts;
                Animate(t, Turn);
                t.style.translate = new Translate(direction * Shift, 0f);
                t.style.opacity = 0f;
                t.schedule.Execute(() =>
                {
                    st.Page = page;
                    st.Owner.Refresh(v);
                    Animate(t, 0f);
                    t.style.translate = new Translate(-direction * Shift, 0f);
                    t.schedule.Execute(() =>
                    {
                        Animate(t, Turn);
                        t.style.translate = new Translate(0f, 0f);
                        t.style.opacity = 1f;
                        st.Turning = false;
                    }).ExecuteLater(30);
                }).ExecuteLater((long)(Turn * 1000f) + 10);
            }

            static void Animate(VisualElement e, float seconds)
            {
                e.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate"), new StylePropertyName("opacity") };
                e.style.transitionDuration = new List<TimeValue> { new TimeValue(seconds, TimeUnit.Second), new TimeValue(seconds, TimeUnit.Second) };
                e.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOutCubic), new EasingFunction(EasingMode.EaseOutCubic) };
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(Key, out var o) && o is State st)) return;
                var n = v.Node;
                var shown = v.Data.TryGetValue(CairnShownKey, out var c) && c is int k ? k : DaysOf(n);
                var list = Milestones(n);
                var current = Current(list, shown);
                var number = shown.ToString(CultureInfo.InvariantCulture);
                var numberShown = true;
                string word, line;
                if (st.Page == 1)
                {
                    word = Drawings(shown);
                    line = "in all · one stone for every drawing";
                }
                else if (current != null)
                {
                    number = (current.Value.End - shown).ToString(CultureInfo.InvariantCulture);
                    word = "more to go";
                    line = $"to hit your goal of {current.Value.Size}!";
                }
                else
                {
                    // No milestone to work towards: just reached (this drawing), or not set up (yet).
                    numberShown = false;
                    var reached = list.Count > 0 && list[list.Count - 1].End == shown;
                    word = reached ? "milestone reached!" : "milestone not set";
                    line = !setup ? "set one up on milestones"
                        : reached ? "set up your next one when you're ready" : "tap 'set up milestone' to start one";
                }
                if (st.Number != null)
                {
                    st.Number.text = number;
                    st.Number.style.display = numberShown ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (st.Word != null) st.Word.text = word;
                if (st.Line != null) st.Line.text = line;
                for (var i = 0; i < st.Dots.Length; i++)
                    st.Dots[i].style.backgroundColor = i == st.Page ? InkColor : new Color(InkColor.r, InkColor.g, InkColor.b, 0.25f);
            }
        }

        /// <summary>
        /// 10c/10d/12c/12d, the cairn growing after a drawing: milestones' own picture (15's, whose ground has its ledge
        /// lines) instead of Figma's plainer one, so the animation and milestones look the same.
        /// </summary>
        sealed class CairnBackdropDecorator : IBoardDecorator
        {
            static readonly int[] Plain = { 0, 0, 0 }, Holder = { 0, 0, 1 };

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return Plain;
                    yield return Holder;
                }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(Holder) is VisualElement holder)) return;
                var source = Screens != null ? Screens.Get("15-cairn") : null;
                var picture = source == null ? null : Board.Resolve(source.Instantiate(), Holder);
                if (picture == null)
                {
                    Debug.LogWarning("[pebble] hi-fi: no milestones picture for " + v.Board.Key + ".");
                    return;
                }
                picture.RemoveFromHierarchy();
                picture.name = "milestones picture";
                picture.pickingMode = PickingMode.Ignore;
                holder.Add(picture);
                if (v.Get(Plain) is VisualElement plain) plain.style.display = DisplayStyle.None;
            }

            public void Refresh(BoardView v) { }
        }
    }
}
