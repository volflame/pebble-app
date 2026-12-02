using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Milestones (15): set your own next milestone on a "set a milestone" page, and the count bubble's number and
    /// word share a baseline.
    /// </summary>
    public static partial class PebbleHifi
    {
        static readonly Color PageBlue = new Color32(0xDD, 0xF3, 0xFC, 0xFF);
        static readonly string[] CairnKeys = { "15-cairn", "10c-cairn--today", "10d-cairn--1--landed", "12c-cairn--today", "12d-cairn--1--landed" };
        static readonly int[] GoalLadder = { 5, 10, 15, 20, 25, 30, 40, 50, 75, 100, 150, 200, 365 };
        const int MaxGoal = 365;

        /// <summary>The milestone set on "set a milestone" ("milestone_goal"), 0 when none is set.</summary>
        static int Goal(IFlow f) => int.TryParse(f.S("milestone_goal"), out var g) ? g : 0;

        static int DaysOf(IFlow f) => int.TryParse(f.S("days"), out var d) ? Mathf.Max(0, d) : 0;

        /// <summary>The next milestone: the one you set while it is still ahead, otherwise the next one on the ladder.</summary>
        public static int NextMilestone(IFlow f)
        {
            var days = DaysOf(f);
            var goal = Goal(f);
            return goal > days ? goal : NextMilestone(days);
        }

        /// <summary>The count bubble's second line.</summary>
        static string MilestoneLine(IFlow f)
        {
            var days = DaysOf(f);
            return days > 0 && Goal(f) == days
                ? $"milestone reached! · next at {NextMilestone(days)}"
                : $"one stone per drawing · next milestone at {NextMilestone(f)}";
        }

        /// <summary>The draft on the "set a milestone" page, kept ahead of the drawings already done.</summary>
        static int Draft(IFlow f) => ClampGoal(f, int.TryParse(f.S("goal_draft"), out var d) ? d : NextMilestone(f));

        static int ClampGoal(IFlow f, int goal) => Mathf.Clamp(goal, DaysOf(f) + 1, MaxGoal);

        /// <summary>Quick picks: the next few round numbers ahead of the drawings done so far.</summary>
        static List<int> GoalPicks(int days)
        {
            var picks = new List<int>();
            foreach (var m in GoalLadder)
                if (m > days && picks.Count < MilestoneGoalDecorator.Picks) picks.Add(m);
            return picks;
        }

        static void ApplyMilestones(Dictionary<string, Board> boards)
        {
            var cairn = boards["15-cairn"];
            var goal = new MilestoneGoalDecorator();
            cairn.Decorate(goal);
            var part = cairn.PhoneParts[0];
            cairn.OnTap("btn: set milestone", part, v => goal.Element(v, "open"), f =>
            {
                f.Set("goal_draft", NextMilestone(f).ToString());
                f.Set("goal_edit", true);
            });
            cairn.OnTap("btn: milestone back", part, v => goal.Element(v, "back"), f => f.Set("goal_edit", false));
            cairn.OnTap("btn: milestone fewer", part, v => goal.Element(v, "minus"), f => f.Set("goal_draft", ClampGoal(f, Draft(f) - 1).ToString()));
            cairn.OnTap("btn: milestone more", part, v => goal.Element(v, "plus"), f => f.Set("goal_draft", ClampGoal(f, Draft(f) + 1).ToString()));
            for (var i = 0; i < MilestoneGoalDecorator.Picks; i++)
            {
                var k = i;
                cairn.OnTap($"btn: milestone pick {i + 1}", part, v => goal.Element(v, "pick" + k), f =>
                {
                    var picks = GoalPicks(DaysOf(f));
                    if (k < picks.Count) f.Set("goal_draft", picks[k].ToString());
                });
            }
            cairn.OnTap("btn: save milestone", part, v => goal.Element(v, "save"), f =>
            {
                f.Set("milestone_goal", Draft(f).ToString());
                f.Set("goal_edit", false);
            });
            foreach (var key in CairnKeys)
                if (key != "15-cairn") boards[key].Decorate(new CairnBackdropDecorator());
            // Leaving milestones closes the page.
            Before(boards, "15-cairn", "btn: back", f => f.Set("goal_edit", false));

            // The bubble's big count and its word ("11 drawings") sit on one baseline: the word's box bottom-aligns
            // with the number's, so it is lifted by the difference in their descents.
            foreach (var key in CairnKeys)
            {
                int[] word = { 0, 0, 11, 0, 1 };
                boards[key].Decorate(new TweakDecorator(true, new[] { word }, v =>
                {
                    if (v.Get(word) is VisualElement e) e.style.marginBottom = CountWordLift;
                }));
            }
        }

        const float CountWordLift = 8f;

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

        /// <summary>
        /// 15: "set milestone" in the header opens a page that slides in over milestones: how many drawings until
        /// your next milestone, with − / + and a few quick picks, and "set milestone" to save it. "goal_edit" says
        /// whether it is open, "goal_draft" holds the number being chosen, "milestone_goal" the one saved.
        /// </summary>
        sealed class MilestoneGoalDecorator : IBoardDecorator
        {
            public const int Picks = 4;
            static readonly int[] Header = { 0, 0, 5 }, Arrow = { 0, 0, 5, 0 }, Title = { 0, 0, 5, 1 };

            sealed class State
            {
                public VisualElement Open, Page, Back, Minus, Plus, Save;
                public readonly List<Label> PickLabels = new List<Label>();
                public Label Number, Unit, Caption;
                public bool Shown;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return Header;
                    yield return Arrow;
                    yield return Title;
                }
            }

            public VisualElement Element(BoardView v, string which)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return null;
                switch (which)
                {
                    case "open": return st.Open;
                    case "back": return st.Back;
                    case "minus": return st.Minus;
                    case "plus": return st.Plus;
                    case "save": return st.Save;
                }
                if (which.StartsWith("pick", System.StringComparison.Ordinal) && int.TryParse(which.Substring(4), out var i) && i < st.PickLabels.Count)
                    return st.PickLabels[i];
                return null;
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(Header) is VisualElement header) || v.Board.PhoneParts.Count == 0) return;
                if (!(v.Get(v.Board.PhoneParts[0]) is VisualElement root)) return;
                var st = new State();

                // Out of the header's flow, so Figma's item spacing (re-applied after layout) leaves it alone.
                st.Open = SmallPill("set milestone");
                st.Open.style.position = Position.Absolute;
                st.Open.style.right = 0f;
                st.Open.style.top = 6f;
                header.Add(st.Open);

                var page = new VisualElement { name = "set milestone page" };
                var s = page.style;
                s.position = Position.Absolute;
                s.left = 0f;
                s.top = 0f;
                s.width = Board.PhoneSize.x;
                s.height = Board.PhoneSize.y;
                s.backgroundColor = PageBlue;
                s.paddingLeft = 28f;
                s.paddingRight = 28f;
                s.paddingTop = 60f;
                s.paddingBottom = 36f;
                s.display = DisplayStyle.None;
                page.pickingMode = PickingMode.Position;
                page.RegisterCallback<ClickEvent>(e => e.StopPropagation());

                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.height = 44f;
                st.Back = CopyOf(v, Arrow) ?? new VisualElement();
                row.Add(st.Back);
                var title = Text("set a milestone", 26f, true);
                if (v.Get(Title) is Label figmaTitle) title.style.unityFontDefinition = figmaTitle.style.unityFontDefinition;
                title.style.marginLeft = 12f;
                row.Add(title);
                page.Add(row);

                var sub = Text("how many drawings until your next milestone?", 17f, false);
                sub.style.marginTop = 12f;
                sub.style.whiteSpace = WhiteSpace.Normal;
                page.Add(sub);
                page.Add(Grow());

                var stepper = new VisualElement();
                stepper.style.flexDirection = FlexDirection.Row;
                stepper.style.alignItems = Align.Center;
                stepper.style.justifyContent = Justify.Center;
                st.Minus = Round("−");
                st.Plus = Round("+");
                st.Number = Text("20", 96f, true);
                st.Number.style.minWidth = 170f;
                st.Number.style.unityTextAlign = TextAnchor.MiddleCenter;
                stepper.Add(st.Minus);
                stepper.Add(st.Number);
                stepper.Add(st.Plus);
                page.Add(stepper);
                st.Unit = Text("drawings", 24f, true);
                st.Unit.style.unityTextAlign = TextAnchor.MiddleCenter;
                page.Add(st.Unit);
                st.Caption = Text("", 15f, false);
                st.Caption.style.unityTextAlign = TextAnchor.MiddleCenter;
                st.Caption.style.marginTop = 6f;
                page.Add(st.Caption);

                var picks = new VisualElement();
                picks.style.flexDirection = FlexDirection.Row;
                picks.style.justifyContent = Justify.Center;
                picks.style.marginTop = 28f;
                for (var i = 0; i < Picks; i++)
                {
                    var p = SmallPill("");
                    p.style.marginLeft = i == 0 ? 0f : 10f;
                    p.style.minWidth = 56f;
                    p.style.fontSize = 18f;
                    Player?.SetHeadingFont(p);
                    st.PickLabels.Add(p);
                    picks.Add(p);
                }
                page.Add(picks);
                page.Add(Grow());

                st.Save = new VisualElement();
                st.Save.style.height = 60f;
                st.Save.style.backgroundColor = Accent;
                st.Save.style.justifyContent = Justify.Center;
                st.Save.style.alignItems = Align.Center;
                SetBorder(st.Save.style, 0f, Color.clear, 30f);
                st.Save.Add(Text("set milestone", 22f, true));
                page.Add(st.Save);

                root.Add(page);
                st.Page = page;
                v.Data[this] = st;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var n = v.Node;
                var open = n.B("goal_edit");
                if (open != st.Shown)
                {
                    Slide(st.Page, open, st.Page.panel != null);
                    st.Shown = open;
                }
                var days = DaysOf(n);
                var draft = Draft(n);
                st.Number.text = draft.ToString();
                st.Unit.text = draft == 1 ? "drawing" : "drawings";
                st.Caption.text = days == 0 ? "you haven't finished one yet." : days == 1 ? "you've finished 1 so far." : $"you've finished {days} so far.";
                st.Minus.style.opacity = draft <= days + 1 ? 0.35f : 1f;
                st.Plus.style.opacity = draft >= MaxGoal ? 0.35f : 1f;
                var picks = GoalPicks(days);
                for (var i = 0; i < st.PickLabels.Count; i++)
                {
                    var l = st.PickLabels[i];
                    l.style.display = i < picks.Count ? DisplayStyle.Flex : DisplayStyle.None;
                    if (i >= picks.Count) continue;
                    l.text = picks[i].ToString();
                    l.style.backgroundColor = picks[i] == draft ? Accent : Color.white;
                }
            }

            /// <summary>The page pushes in from the right, like a new screen, and back out to close.</summary>
            static void Slide(VisualElement page, bool open, bool animate)
            {
                var s = page.style;
                if (!animate)
                {
                    s.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                    s.translate = new Translate(0f, 0f);
                    return;
                }
                s.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate") };
                s.transitionDuration = new List<TimeValue> { new TimeValue(0.35f, TimeUnit.Second) };
                s.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOutCubic) };
                if (open)
                {
                    s.translate = new Translate(Board.PhoneSize.x, 0f);
                    s.display = DisplayStyle.Flex;
                    page.schedule.Execute(() => page.style.translate = new Translate(0f, 0f)).ExecuteLater(20);
                }
                else
                {
                    s.translate = new Translate(Board.PhoneSize.x, 0f);
                    page.schedule.Execute(() =>
                    {
                        if (page.style.translate.value.x.value > 1f) page.style.display = DisplayStyle.None;
                    }).ExecuteLater(400);
                }
            }

            static Label Text(string text, float size, bool heading)
            {
                var l = new Label(text);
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

            /// <summary>A small white pill with an ink outline, like "disconnect" in settings.</summary>
            static Label SmallPill(string text)
            {
                var l = Text(text, 15f, false);
                var s = l.style;
                s.flexShrink = 0f;
                s.paddingLeft = 14f;
                s.paddingRight = 14f;
                s.paddingTop = 6f;
                s.paddingBottom = 6f;
                s.unityTextAlign = TextAnchor.MiddleCenter;
                s.backgroundColor = Color.white;
                SetBorder(s, 2f, InkColor, 18f);
                return l;
            }

            static VisualElement Round(string glyph)
            {
                var b = new VisualElement();
                var s = b.style;
                s.width = 56f;
                s.height = 56f;
                s.flexShrink = 0f;
                s.backgroundColor = Color.white;
                s.justifyContent = Justify.Center;
                s.alignItems = Align.Center;
                SetBorder(s, 2f, InkColor, 28f);
                var l = Text(glyph, 32f, true);
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                b.Add(l);
                return b;
            }

            static VisualElement Grow()
            {
                var g = new VisualElement();
                g.style.flexGrow = 1f;
                return g;
            }
        }
    }
}
