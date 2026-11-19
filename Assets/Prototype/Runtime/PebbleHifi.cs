using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Hi-fi behaviour on top of the Figma flow: a real countdown, a real drawing canvas on the slate,
    /// the drawing showing up on the phone and in my garden, and a working timer-length picker.
    /// </summary>
    public static class PebbleHifi
    {
        static readonly Color InkColor = new Color32(0x2B, 0x2A, 0x28, 0xFF);
        static readonly Color Accent = new Color32(0x76, 0xB8, 0xE1, 0xFF);

        public static void Apply(Dictionary<string, Board> boards)
        {
            // Tapping the pebble on the slate starts a fresh drawing and the real countdown.
            Before(boards, "07-prompt-on-slate", "btn: pebble", f =>
            {
                f.ClearDrawing();
                f.StartTimer();
            });

            // The countdown replaces Figma's 5-second "after delay" on the drawing board.
            var drawing = boards[PebbleNode.DrawingBoard];
            drawing.NoAfter();
            drawing.LiveTimer = true;
            drawing.Decorate(new CanvasDecorator());
            Before(boards, PebbleNode.DrawingBoard, "btn: done early", f => f.StopTimer());
            // Figma drew a "+ 2 min" button on the phone's drawing screen but never wired it.
            drawing.OnTap("btn: + 2 min", PebbleNodes.DrawPlusTwo, f => f.AddTime(2f));
            Before(boards, PebbleNode.DrawingBoard, "btn: done!", f => f.StopTimer());

            Before(boards, PebbleNode.TimesUpBoard, "btn: + 1 min", f => f.AddTime(1f));
            Before(boards, PebbleNode.TimesUpBoard, "btn: +1 min", f => f.AddTime(1f));
            Before(boards, PebbleNode.TimesUpBoard, "btn: + 2 min", f => f.AddTime(2f));
            Before(boards, PebbleNode.TimesUpBoard, "btn: +2 min", f => f.AddTime(2f));
            Before(boards, PebbleNode.TimesUpBoard, "btn: no, I'm done", f => f.StopTimer());

            boards["10-keep-or-toss"].Decorate(new PreviewDecorator(PebbleNodes.KeepDrawing, false));
            boards["14-drawing-detail"].Decorate(new PreviewDecorator(PebbleNodes.DetailDrawing, true));
            boards["14x-toss---today"].Decorate(new PreviewDecorator(PebbleNodes.TossDrawing, true));

            // My garden. Figma sets 'kept' on keep but never showed the drawing, and nothing linked to 14 "today".
            // The kept drawing becomes a pebble in the garden (and a card in the pooled view) that opens 14.
            Before(boards, "10-keep-or-toss", "btn: keep", f => f.KeepDrawing());
            var garden = boards["13-my-garden"];
            var stone = new GardenStoneDecorator(PathOf(garden, "btn: pebble 2"));
            garden.Decorate(stone);
            garden.OnTap("pebble: today", PathOf(garden, "btn: pebble 2"), stone.Element, f => f.Go("14-drawing-detail", 0.25f));
            var pooled = boards["13c-my-garden--pooled"];
            var card = new TodayCardDecorator(PathOf(pooled, "thumb: cat loaf"));
            pooled.Decorate(card);
            pooled.OnTap("thumb: today", PathOf(pooled, "thumb: cat loaf"), card.Element, f => f.Go("14-drawing-detail", 0.25f));

            // Tossing a pebble takes it out of the garden.
            Before(boards, "14x-toss---today", "btn: confirm toss", f => f.TossKeptDrawing());
            Before(boards, "13ax-toss---cat-loaf", "btn: confirm toss", f => f.Set(TossedCatLoaf, true));
            Before(boards, "13bx-toss---mountains", "btn: confirm toss", f => f.Set(TossedMountains, true));
            garden.Decorate(new HideWhenDecorator(
                new KeyValuePair<string, int[]>(TossedCatLoaf, PathOf(garden, "btn: pebble 1")),
                new KeyValuePair<string, int[]>(TossedMountains, PathOf(garden, "btn: pebble 2"))));
            pooled.Decorate(new HideWhenDecorator(
                new KeyValuePair<string, int[]>(TossedCatLoaf, PathOf(pooled, "thumb: cat loaf")),
                new KeyValuePair<string, int[]>(TossedMountains, PathOf(pooled, "thumb: mountains"))));

            boards["22-slate---timer"].Decorate(new TimerChoiceDecorator(PebbleNodes.Timer3, PebbleNodes.Timer5, PebbleNodes.Timer10));
            boards["22b-slate-settings--not-connected"].Decorate(new TimerChoiceDecorator(PebbleNodes.Timer3NotConnected, PebbleNodes.Timer5NotConnected, PebbleNodes.Timer10NotConnected));

            // The pebble you picked flies along the rainbow (phone -> slate, and back with the drawing) in one
            // smooth motion, replacing Figma's stepwise flipbook frames, which also always showed pebble 1.
            var cleanStage = Append(boards["06c-landed"].PhoneParts[0], 3);
            boards["06b-sending"].After(PhoneFlight + 0.1f, f => f.Go("06c-landed", 0.2f));
            boards["06c-landed"].After(SlateFlight + 0.1f, f => f.Go("06c-5-landed", 0.2f));
            boards["09r-0-slate-sends-back"].After(SlateFlight + 0.1f, f => f.Go("09r-6-phone-receives", 0.2f));
            boards["09r-6-phone-receives"].After(PhoneFlight + 0.1f, f => f.Go("09r-11-phone-receives", 0.2f));
            var slateEnd = SlateDown[SlateDown.Length - 1];
            Flight(boards["06b-sending"], cleanStage, true, PhoneUp, PhoneUpAlpha, PhoneFlight);
            Flight(boards["06b-sending"], cleanStage, false, new[] { SlateDown[0] }, new[] { 0.5f }, 0f);
            Flight(boards["06c-landed"], cleanStage, true, new Rect[0], null, 0f);
            Flight(boards["06c-landed"], cleanStage, false, SlateDown, SlateDownAlpha, SlateFlight);
            Flight(boards["06c-5-landed"], cleanStage, true, new Rect[0], null, 0f);
            Flight(boards["06c-5-landed"], cleanStage, false, new[] { slateEnd }, new[] { 1f }, 0f);
            Flight(boards["09r-0-slate-sends-back"], cleanStage, true, new Rect[0], null, 0f);
            Flight(boards["09r-0-slate-sends-back"], cleanStage, false, Reversed(SlateDown), Reversed(SlateDownAlphaBack), SlateFlight);
            Flight(boards["09r-6-phone-receives"], cleanStage, true, Reversed(PhoneUp), Reversed(PhoneUpAlpha), PhoneFlight);
            Flight(boards["09r-6-phone-receives"], cleanStage, false, new Rect[0], null, 0f);
            Flight(boards["09r-11-phone-receives"], cleanStage, true, new[] { PhoneUp[0] }, new[] { 1f }, 0f);
            Flight(boards["09r-11-phone-receives"], cleanStage, false, new Rect[0], null, 0f);
            // "nice pick." and the prompt on the slate show the pebble you picked, not always pebble 1.
            boards["06-your-pick"].Decorate(new FlightDecorator(null, true, new[] { new Rect(81, 323, 240, 214) }, new[] { 1f }, 0f, bareStage: true));
            boards["07-prompt-on-slate"].Decorate(new PebbleVariantDecorator(PathOf(boards["07-prompt-on-slate"], "btn: pebble")));

            // The phone's real status bar replaces Figma's "3:00 ●●●" row.
            foreach (var b in boards.Values) b.Decorate(StatusBar);

            // Connect: the slates actually connected to this phone, the selected one in blue.
            var connect = boards["02-connect"];
            Replace(boards, "02-connect", "btn: slate card", f => f.SelectSlate(0));
            connect.Decorate(new SlateListDecorator(PathOf(connect, "btn: slate card")));
            // Slate settings: the paired slate's real state and battery.
            boards["22-slate---timer"].Decorate(new LabelDecorator("connected · batter", (n, _) => SlateLine(n)));

            // The kept drawing's detail shows the time it actually had.
            foreach (var key in new[] { "14-drawing-detail", "14x-toss---today" })
                boards[key].Decorate(new LabelDecorator("3 min · only you", (n, _) => $"{n.KeptMinutes} min · only you can see this"));

            // Milestones: one stone per day actually drawn (kept or skipped). The new day's stone falls onto the
            // cairn, the count updates as it lands, and a tall cairn scrolls.
            Before(boards, "10-keep-or-toss", "btn: keep", f => f.RecordDrawingDay());
            Before(boards, "10-keep-or-toss", "btn: toss", f => f.RecordDrawingDay());
            boards["10c-cairn--today"].After(0.6f, f => f.Go("10d-cairn--1--landed", 0.45f));
            boards["12c-cairn--today"].After(0.6f, f => f.Go("12d-cairn--1--landed", 0.45f));
            foreach (var key in new[] { "15-cairn", "10d-cairn--1--landed", "12d-cairn--1--landed" })
            {
                boards[key].Decorate(new LabelDecorator("days of drawing", (n, _) => Days(n) == 1 ? "day of drawing" : "days of drawing"));
                boards[key].Decorate(new LabelDecorator("one stone per day", (n, _) => $"one stone per day · next milestone at {NextMilestone(Days(n))}"));
            }
            boards["15-cairn"].Decorate(new CairnDecorator(PebbleNodes.Cairn15, CairnMode.All));
            boards["10c-cairn--today"].Decorate(new CairnDecorator(PebbleNodes.Cairn10c, CairnMode.BeforeToday));
            boards["10d-cairn--1--landed"].Decorate(new CairnDecorator(PebbleNodes.Cairn10d, CairnMode.Drop));
            boards["12c-cairn--today"].Decorate(new CairnDecorator(PebbleNodes.Cairn12c, CairnMode.BeforeToday));
            boards["12d-cairn--1--landed"].Decorate(new CairnDecorator(PebbleNodes.Cairn12d, CairnMode.Drop));
            foreach (var key in new[] { "10c-cairn--today", "10d-cairn--1--landed", "12c-cairn--today", "12d-cairn--1--landed" })
                boards[key].Decorate(new LabelDecorator("a stone for today", (n, figma) => n.B("stone_new") ? figma : "today already has its stone. this one counts too."));
        }

        /// <summary>
        /// Figma auto-layout item spacing: a leading margin on every visible, in-flow child but the first.
        /// Wrapping grids spread their items across the row and space the rows.
        /// </summary>
        public static void ApplyGap(VisualElement box, LayoutGap gap)
        {
            if (box == null) return;
            var wrap = gap.WrapSpacing > 0f;
            if (wrap) box.style.justifyContent = Justify.SpaceBetween;
            var first = true;
            foreach (var c in box.Children())
            {
                // Hidden or absolutely positioned children take no part in Figma's spacing. The imported UXML
                // sets these inline, which code only sees once styles resolve (the view re-applies after layout).
                if (Inline(c.style.display, DisplayStyle.None) || c.resolvedStyle.display == DisplayStyle.None
                    || Inline(c.style.position, Position.Absolute) || c.resolvedStyle.position == Position.Absolute) continue;
                var lead = first || wrap ? 0f : gap.Spacing;
                if (gap.Horizontal) c.style.marginLeft = lead;
                else c.style.marginTop = lead;
                if (wrap) c.style.marginBottom = gap.WrapSpacing;
                first = false;
            }
        }

        static bool Inline<T>(StyleEnum<T> s, T value) where T : struct, IConvertible =>
            s.keyword == StyleKeyword.Undefined && s.value.Equals(value);

        /// <summary>A Figma text box: fixed height, text centred vertically, horizontal alignment kept.</summary>
        public static void SetLineBox(TextElement label, float height)
        {
            label.style.height = height;
            var align = label.style.unityTextAlign.keyword == StyleKeyword.Undefined ? label.style.unityTextAlign.value : TextAnchor.UpperLeft;
            switch (align)
            {
                case TextAnchor.UpperCenter:
                case TextAnchor.MiddleCenter:
                case TextAnchor.LowerCenter:
                    label.style.unityTextAlign = TextAnchor.MiddleCenter;
                    break;
                case TextAnchor.UpperRight:
                case TextAnchor.MiddleRight:
                case TextAnchor.LowerRight:
                    label.style.unityTextAlign = TextAnchor.MiddleRight;
                    break;
                default:
                    label.style.unityTextAlign = TextAnchor.MiddleLeft;
                    break;
            }
        }

        /// <summary>Sets picking on an element and everything inside it.</summary>
        public static void SetPicking(VisualElement root, bool clickable)
        {
            var mode = clickable ? PickingMode.Position : PickingMode.Ignore;
            root.Query<VisualElement>().ForEach(e => e.pickingMode = mode);
            root.pickingMode = mode;
        }

        public static string Clock(float seconds)
        {
            var s = Mathf.CeilToInt(Mathf.Max(0f, seconds));
            return $"{s / 60}:{s % 60:00}";
        }

        static readonly StatusBarDecorator StatusBar = new StatusBarDecorator();

        /// <summary>The screen library, for decorators that borrow layers from other boards (set by the player).</summary>
        public static PebbleScreenLibrary Screens;

        const float PhoneFlight = 1.3f;
        const float SlateFlight = 1.5f;
        // Where Figma's flipbook frames put the pebble (Figma px of the phone and the slate screens).
        static readonly Rect[] PhoneUp =
        {
            new Rect(38, 388, 150, 134), new Rect(81, 330, 135, 121), new Rect(136, 284, 115, 103),
            new Rect(193, 241, 100, 89), new Rect(251, 203, 85, 76), new Rect(293, 170, 70, 70)
        };
        static readonly float[] PhoneUpAlpha = { 1f, 1f, 1f, 1f, 1f, 0f };
        static readonly Rect[] SlateDown =
        {
            new Rect(283, 183, 90, 90), new Rect(340, 209, 120, 107), new Rect(415, 244, 150, 133),
            new Rect(498, 294, 185, 164), new Rect(590, 357, 220, 196), new Rect(687, 439, 250, 223)
        };
        static readonly float[] SlateDownAlpha = { 0.5f, 1f, 1f, 1f, 1f, 1f };
        static readonly float[] SlateDownAlphaBack = { 0f, 1f, 1f, 1f, 1f, 1f };

        static T[] Reversed<T>(T[] a)
        {
            var r = (T[])a.Clone();
            Array.Reverse(r);
            return r;
        }

        static int[] Append(int[] path, int index)
        {
            var p = new int[path.Length + 1];
            path.CopyTo(p, 0);
            p[path.Length] = index;
            return p;
        }

        static void Flight(Board board, int[] cleanStage, bool phone, Rect[] keys, float[] alpha, float seconds) =>
            board.Decorate(new FlightDecorator(cleanStage, phone, keys, alpha, seconds));

        /// <summary>The pebble picked on 05 (chosen1..4), 1 when none is set.</summary>
        public static int Chosen(PebbleNode n)
        {
            for (var i = 1; i <= 4; i++)
                if (n.B("chosen" + i)) return i;
            return 1;
        }

        static readonly int[][] PickArt = { new[] { 0, 0, 9, 0, 0, 0 }, new[] { 0, 0, 9, 0, 1, 0 }, new[] { 0, 0, 9, 1, 0, 0 }, new[] { 0, 0, 9, 1, 1, 0 } };

        /// <summary>A copy of a pebble's artwork from the pick-a-prompt screen, absolutely positioned.</summary>
        static VisualElement PebbleArt(int chosen)
        {
            var uxml = Screens != null ? Screens.Get("05-pick-a-prompt") : null;
            var art = uxml == null ? null : Board.Resolve(uxml.Instantiate(), PickArt[Mathf.Clamp(chosen, 1, 4) - 1]);
            if (art == null) return null;
            art.RemoveFromHierarchy();
            art.style.position = Position.Absolute;
            art.style.flexShrink = 0f;
            SetPicking(art, false);
            return art;
        }

        public static int Days(PebbleNode n) => int.TryParse(n.S("days"), out var d) ? Mathf.Max(0, d) : 0;

        static int NextMilestone(int days)
        {
            foreach (var m in new[] { 5, 10, 20, 30, 50, 75, 100, 150, 200, 365 })
                if (m > days) return m;
            return (days / 100 + 1) * 100;
        }

        static string SlateLine(PebbleNode n)
        {
            var s = n.PairedSlateInfo;
            if (s == null) return n.PairedSlate == null ? "connected" : "reconnecting… keep pebble open on the iPad";
            return s.Battery >= 0f ? $"connected · battery {Mathf.RoundToInt(s.Battery * 100f)}%" : "connected";
        }

        static void Replace(Dictionary<string, Board> boards, string key, string tapName, Action<IFlow> run)
        {
            var tap = boards[key].Taps.Find(t => t.Name == tapName);
            if (tap == null) Debug.LogWarning($"[pebble] hi-fi: no tap '{tapName}' on {key}.");
            else tap.Run = run;
        }

        const string TossedCatLoaf = "tossed_cat_loaf";
        const string TossedMountains = "tossed_mountains";

        static int[] PathOf(Board board, string tapName)
        {
            var tap = board.Taps.Find(t => t.Name == tapName);
            if (tap == null) throw new InvalidOperationException($"[pebble] hi-fi: no tap '{tapName}' on {board.Key}.");
            return tap.Path;
        }

        static void Before(Dictionary<string, Board> boards, string key, string tapName, Action<IFlow> before)
        {
            var found = false;
            foreach (var t in boards[key].Taps)
            {
                if (t.Name != tapName) continue;
                var original = t.Run;
                t.Run = f =>
                {
                    before(f);
                    original(f);
                };
                found = true;
            }
            if (!found) Debug.LogWarning($"[pebble] hi-fi: no tap '{tapName}' on {key}.");
        }

        static void SetBorder(IStyle s, float width, Color color, float radius)
        {
            s.borderLeftWidth = width;
            s.borderRightWidth = width;
            s.borderTopWidth = width;
            s.borderBottomWidth = width;
            s.borderLeftColor = color;
            s.borderRightColor = color;
            s.borderTopColor = color;
            s.borderBottomColor = color;
            s.borderTopLeftRadius = radius;
            s.borderTopRightRadius = radius;
            s.borderBottomLeftRadius = radius;
            s.borderBottomRightRadius = radius;
        }

        /// <summary>Slate 08: live canvas, Figma color swatches and undo.</summary>
        sealed class CanvasDecorator : IBoardDecorator
        {
            static readonly KeyValuePair<int[], Color>[] Swatches =
            {
                new KeyValuePair<int[], Color>(PebbleNodes.SwatchInk, new Color32(0x2B, 0x2A, 0x28, 0xFF)),
                new KeyValuePair<int[], Color>(PebbleNodes.SwatchWhite, Color.white),
                new KeyValuePair<int[], Color>(PebbleNodes.SwatchBlue, new Color32(0x76, 0xB8, 0xE1, 0xFF)),
                new KeyValuePair<int[], Color>(PebbleNodes.SwatchCoral, new Color32(0xFF, 0x8D, 0x73, 0xFF)),
                new KeyValuePair<int[], Color>(PebbleNodes.SwatchGreen, new Color32(0xC0, 0xD5, 0x3A, 0xFF)),
                new KeyValuePair<int[], Color>(PebbleNodes.SwatchYellow, new Color32(0xFF, 0xF0, 0xA6, 0xFF)),
            };

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return PebbleNodes.DrawCanvas;
                    yield return PebbleNodes.DrawSketch;
                    yield return PebbleNodes.DrawUndo;
                    foreach (var s in Swatches) yield return s.Key;
                }
            }

            public void Attach(BoardView v)
            {
                if (v.IsPhone) return;
                var canvas = v.Get(PebbleNodes.DrawCanvas);
                if (canvas == null) return;
                var sketch = v.Get(PebbleNodes.DrawSketch);
                if (sketch != null) sketch.style.display = DisplayStyle.None;

                var surface = new DrawingSurface(true)
                {
                    Strokes = () => v.Node.Strokes,
                    Finished = s => v.Node.AddStroke(s),
                    Ink = v.Node.Ink
                };
                canvas.Insert(0, surface);
                v.Data[this] = surface;

                foreach (var swatch in Swatches)
                {
                    var el = v.Get(swatch.Key);
                    if (el == null) continue;
                    var color = swatch.Value;
                    SetPicking(el, true);
                    el.RegisterCallback<ClickEvent>(e =>
                    {
                        e.StopPropagation();
                        v.Node.Ink = color;
                        surface.Ink = color;
                        MarkSelected(v);
                    });
                }
                var undo = v.Get(PebbleNodes.DrawUndo);
                if (undo != null)
                {
                    SetPicking(undo, true);
                    undo.RegisterCallback<ClickEvent>(e =>
                    {
                        e.StopPropagation();
                        v.Node.Undo();
                    });
                }
                MarkSelected(v);
            }

            static void MarkSelected(BoardView v)
            {
                foreach (var swatch in Swatches)
                {
                    var el = v.Get(swatch.Key);
                    if (el == null) continue;
                    var on = swatch.Value == v.Node.Ink;
                    el.style.scale = new Scale(on ? new Vector2(1.2f, 1.2f) : Vector2.one);
                }
            }

            public void Refresh(BoardView v)
            {
                if (v.Data.TryGetValue(this, out var o) && o is VisualElement surface) surface.MarkDirtyRepaint();
            }
        }

        /// <summary>Phone: show the slate drawing in place of the Figma butterfly (which stays as a fallback when nothing was drawn).</summary>
        sealed class PreviewDecorator : IBoardDecorator
        {
            readonly int[] frame;
            readonly bool kept;

            /// <param name="kept">Show the drawing kept in my garden rather than the one just drawn.</param>
            public PreviewDecorator(int[] frame, bool kept)
            {
                this.frame = frame;
                this.kept = kept;
            }

            List<Stroke> Source(BoardView v) => kept ? v.Node.KeptStrokes : v.Node.Strokes;

            public IEnumerable<int[]> Paths
            {
                get { yield return frame; }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !v.IsMine(frame)) return;
                var host = v.Get(frame);
                if (host == null) return;
                var card = new VisualElement { pickingMode = PickingMode.Ignore };
                card.style.position = Position.Absolute;
                card.style.left = 0f;
                card.style.top = 0f;
                card.style.right = 0f;
                card.style.bottom = 0f;
                card.style.backgroundColor = Color.white;
                SetBorder(card.style, 2f, InkColor, 16f);
                var surface = new DrawingSurface(false) { FitToContent = true, Strokes = () => Source(v) };
                surface.style.left = 14f;
                surface.style.top = 14f;
                surface.style.right = 14f;
                surface.style.bottom = 14f;
                card.Add(surface);
                SetPicking(card, false);
                host.Add(card);
                v.Data[this] = card;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!v.Data.TryGetValue(this, out var o) || !(o is VisualElement card)) return;
                card.style.display = Source(v).Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (card.childCount > 0) card[0].MarkDirtyRepaint();
            }
        }

        /// <summary>Phone 13: the kept drawing as a pebble in the garden, styled like the Figma pebbles.</summary>
        sealed class GardenStoneDecorator : IBoardDecorator
        {
            // A clear patch of sand between the top-right rock and the middle rock (Figma px).
            static readonly Vector2 Spot = new Vector2(196f, 238f);
            readonly int[] model;

            /// <param name="model">A Figma garden pebble to copy the look from.</param>
            public GardenStoneDecorator(int[] model) => this.model = model;

            public IEnumerable<int[]> Paths
            {
                get { yield return model; }
            }

            public VisualElement Element(BoardView v) => v.Data.TryGetValue(this, out var o) ? o as VisualElement : null;

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || v.Source == null) return;
                var live = v.Get(model);
                var parent = live?.hierarchy.parent;
                var stone = Board.Resolve(v.Source.Instantiate(), model);
                if (parent == null || stone == null) return;
                stone.RemoveFromHierarchy();
                stone.name = "pebble: today";
                stone.style.left = Spot.x;
                stone.style.top = Spot.y;
                // The drawing sits on the light face of the stone, clear of its shaded edge.
                var drawing = new DrawingSurface(false) { FitToContent = true, Strokes = () => v.Node.KeptStrokes };
                drawing.style.left = new Length(16f, LengthUnit.Percent);
                drawing.style.right = new Length(30f, LengthUnit.Percent);
                drawing.style.top = new Length(22f, LengthUnit.Percent);
                drawing.style.bottom = new Length(18f, LengthUnit.Percent);
                stone.Add(drawing);
                SetPicking(stone, false);
                parent.hierarchy.Insert(parent.hierarchy.IndexOf(live) + 1, stone);
                v.Data[this] = stone;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(Element(v) is VisualElement stone)) return;
                stone.style.display = v.Node.B("kept") ? DisplayStyle.Flex : DisplayStyle.None;
                stone[stone.childCount - 1].MarkDirtyRepaint();
            }
        }

        /// <summary>
        /// Phone 13c: the imported pooled view still has the "today" card Figma later hid; show it for the kept
        /// drawing, with the drawing in place of the sample butterfly.
        /// </summary>
        sealed class TodayCardDecorator : IBoardDecorator
        {
            readonly int[] sibling;

            /// <param name="sibling">Another card in the same grid.</param>
            public TodayCardDecorator(int[] sibling) => this.sibling = sibling;

            public IEnumerable<int[]> Paths
            {
                get { yield return sibling; }
            }

            public VisualElement Element(BoardView v) => v.Data.TryGetValue(this, out var o) ? o as VisualElement : null;

            public void Attach(BoardView v)
            {
                if (!v.IsPhone) return;
                var grid = v.Get(sibling)?.hierarchy.parent;
                if (grid == null) return;
                VisualElement card = null;
                foreach (var c in grid.Children())
                {
                    var label = c.Q<Label>();
                    if (label != null && label.text.StartsWith("today", StringComparison.Ordinal)) card = c;
                }
                if (card == null)
                {
                    Debug.LogWarning("[pebble] hi-fi: the pooled garden has no 'today' card to show the kept drawing in.");
                    return;
                }
                if (card.childCount > 0)
                {
                    var art = card[0];
                    var sample = new List<VisualElement>(art.Children());
                    var drawing = new DrawingSurface(false) { FitToContent = true, Strokes = () => v.Node.KeptStrokes };
                    art.Add(drawing);
                    v.Data[art] = sample;
                    v.Data[this] = card;
                }
                SetPicking(card, false);
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(Element(v) is VisualElement card)) return;
                card.style.display = v.Node.B("kept") ? DisplayStyle.Flex : DisplayStyle.None;
                var art = card[0];
                var drawn = v.Node.KeptStrokes.Count > 0;
                if (v.Data.TryGetValue(art, out var o) && o is List<VisualElement> sample)
                    foreach (var s in sample) s.style.display = drawn ? DisplayStyle.None : DisplayStyle.Flex;
                art[art.childCount - 1].MarkDirtyRepaint();
            }
        }

        /// <summary>
        /// Phone: Figma's fake status row ("3:00 ●●●"). On a device it is hidden (keeping its space) so the system
        /// status bar shows through; in the Editor it shows the real time.
        /// </summary>
        sealed class StatusBarDecorator : IBoardDecorator
        {
            public IEnumerable<int[]> Paths
            {
                get { yield break; }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone) return;
                foreach (var part in v.Board.PhoneParts)
                {
                    var root = v.Get(part);
                    if (root == null) continue;
                    foreach (var row in root.Children())
                    {
                        Label clock = null, dots = null;
                        foreach (var k in row.Children())
                            if (k is Label l) { if (l.text == "3:00") clock = l; else if (l.text == "●●●") dots = l; }
                        if (clock == null || dots == null) continue;
                        if (Application.isMobilePlatform)
                        {
                            row.style.visibility = Visibility.Hidden;
                            return;
                        }
                        v.Data[this] = clock;
                        Refresh(v);
                        clock.schedule.Execute(() => Refresh(v)).Every(10000);
                        return;
                    }
                }
            }

            public void Refresh(BoardView v)
            {
                if (v.Data.TryGetValue(this, out var o) && o is Label clock) clock.text = DateTime.Now.ToString("h:mm");
            }
        }

        /// <summary>Sets a phone label (found by how its Figma text starts) from live state and its Figma text.</summary>
        sealed class LabelDecorator : IBoardDecorator
        {
            readonly string startsWith;
            readonly Func<PebbleNode, string, string> text;

            public LabelDecorator(string startsWith, Func<PebbleNode, string, string> text)
            {
                this.startsWith = startsWith;
                this.text = text;
            }

            public IEnumerable<int[]> Paths
            {
                get { yield break; }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone) return;
                foreach (var part in v.Board.PhoneParts)
                    v.Get(part)?.Query<Label>().ForEach(l =>
                    {
                        if (!v.Data.ContainsKey(this) && l.text.StartsWith(startsWith, StringComparison.Ordinal)) v.Data[this] = new KeyValuePair<Label, string>(l, l.text);
                    });
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (v.Data.TryGetValue(this, out var o) && o is KeyValuePair<Label, string> kv) kv.Key.text = text(v.Node, kv.Value);
            }
        }

        /// <summary>
        /// Phone 02: one Figma slate card per slate actually connected to the phone (named by the iPad), the
        /// selected card in blue. With no slate around it says so instead.
        /// </summary>
        sealed class SlateListDecorator : IBoardDecorator
        {
            static readonly Color Muted = new Color32(0x8A, 0x87, 0x84, 0xFF);
            readonly int[] card;

            sealed class State
            {
                public readonly List<VisualElement> Cards = new List<VisualElement>();
                public Label Hint;
            }

            public SlateListDecorator(int[] card) => this.card = card;

            public IEnumerable<int[]> Paths
            {
                get { yield return card; }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone) return;
                var first = v.Get(card);
                if (first?.hierarchy.parent == null) return;
                var st = new State();
                st.Cards.Add(first);
                foreach (var part in v.Board.PhoneParts)
                    v.Get(part)?.Query<Label>().ForEach(l =>
                    {
                        if (st.Hint == null && l.text.StartsWith("1 slate nearby", StringComparison.Ordinal)) st.Hint = l;
                    });
                v.Data[this] = st;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var slates = v.Node.Slates;
                var shown = Mathf.Max(1, slates.Count);
                while (st.Cards.Count < shown && AddCard(v, st)) { }
                for (var i = 0; i < st.Cards.Count; i++)
                {
                    var c = st.Cards[i];
                    c.style.display = i < shown ? DisplayStyle.Flex : DisplayStyle.None;
                    if (i >= shown) continue;
                    var labels = c.Query<Label>().ToList();
                    var none = slates.Count == 0;
                    var selected = !none && slates[i].Id == v.Node.SelectedSlate;
                    if (labels.Count > 1)
                    {
                        labels[0].text = none ? "no slate yet" : "slate";
                        labels[1].text = none ? "open pebble on the iPad, on the same hotspot as this phone"
                            : $"{slates[i].Device} · {(slates[i].Id == v.Node.PairedSlate ? "paired" : "ready to pair")}";
                        labels[0].style.color = selected ? Color.white : InkColor;
                        labels[1].style.color = selected ? new Color(1f, 1f, 1f, 0.9f) : Muted;
                    }
                    c.style.backgroundColor = selected ? Accent : Color.white;
                    SetBorder(c.style, 2f, selected ? Accent : InkColor, 18f);
                    c.style.opacity = none ? 0.6f : 1f;
                }
                // Copies get the Figma spacing the first card has (applied once their styles resolve).
                foreach (var g in v.Board.Gaps)
                {
                    if (!Board.IsUnder(g.Path, card)) continue;
                    var rel = new int[g.Path.Length - card.Length];
                    Array.Copy(g.Path, card.Length, rel, 0, rel.Length);
                    for (var i = 1; i < st.Cards.Count; i++) ApplyGap(Board.Resolve(st.Cards[i], rel), g);
                }
                if (st.Hint != null)
                    st.Hint.text = slates.Count == 0 ? "looking for your slate…"
                        : slates.Count == 1 ? "1 slate nearby. tap it to select, then pair."
                        : $"{slates.Count} slates nearby. tap one to select, then pair.";
            }

            /// <summary>Another card: a fresh copy of the Figma card, after the last one.</summary>
            bool AddCard(BoardView v, State st)
            {
                if (v.Source == null) return false;
                var copy = Board.Resolve(v.Source.Instantiate(), card);
                if (copy == null) return false;
                copy.RemoveFromHierarchy();
                var model = st.Cards[0];
                var from = model.Query<Label>().ToList();
                var to = copy.Query<Label>().ToList();
                for (var i = 0; i < from.Count && i < to.Count; i++)
                {
                    to[i].style.unityFontDefinition = from[i].style.unityFontDefinition;
                    to[i].style.height = from[i].style.height;
                    to[i].style.unityTextAlign = from[i].style.unityTextAlign;
                }
                copy.style.marginTop = 12f;
                SetPicking(copy, true);
                var index = st.Cards.Count;
                copy.RegisterCallback<ClickEvent>(e =>
                {
                    e.StopPropagation();
                    v.Node.SelectSlate(index);
                });
                var last = st.Cards[st.Cards.Count - 1];
                var parent = last.hierarchy.parent;
                parent.hierarchy.Insert(parent.hierarchy.IndexOf(last) + 1, copy);
                st.Cards.Add(copy);
                return true;
            }
        }

        /// <summary>
        /// The picked pebble on a rainbow frame: hides Figma's baked-in pebble 1 (a pebble-free stage on the phone,
        /// the pebble layer on the slate) and draws the chosen pebble still, or flying through the keyframes along a
        /// smooth curve, easing in and out.
        /// </summary>
        sealed class FlightDecorator : IBoardDecorator
        {
            readonly int[] cleanStage;
            readonly bool phone;
            readonly Rect[] keys;
            readonly float[] alpha;
            readonly float seconds;
            readonly bool bareStage;

            public FlightDecorator(int[] cleanStage, bool phone, Rect[] keys, float[] alpha, float seconds, bool bareStage = false)
            {
                this.cleanStage = cleanStage;
                this.phone = phone;
                this.keys = keys;
                this.alpha = alpha;
                this.seconds = seconds;
                this.bareStage = bareStage;
            }

            public IEnumerable<int[]> Paths
            {
                get { yield break; }
            }

            public void Attach(BoardView v)
            {
                if (v.IsPhone != phone) return;
                var parts = phone ? v.Board.PhoneParts : v.Board.SlateParts;
                if (parts.Count == 0) return;
                var root = v.Get(parts[parts.Count - 1]);
                if (root == null) return;

                if (phone && root.childCount > 3)
                {
                    var stage = root[3];
                    if (bareStage) stage.style.backgroundImage = new StyleBackground(StyleKeyword.None);
                    else if (cleanStage != null && Screens != null)
                    {
                        var clean = Board.Resolve(Screens.Get("06c-landed").Instantiate(), cleanStage);
                        if (clean != null)
                        {
                            clean.RemoveFromHierarchy();
                            SetPicking(clean, false);
                            stage.style.display = DisplayStyle.None;
                            root.Insert(root.IndexOf(stage) + 1, clean);
                        }
                    }
                }
                else if (!phone && root.childCount > 2) root[2].style.display = DisplayStyle.None;

                if (keys.Length == 0) return;
                var art = PebbleArt(Chosen(v.Node));
                if (art == null) return;
                root.Add(art);
                var start = Time.realtimeSinceStartup;
                void Place()
                {
                    var t = keys.Length == 1 || seconds <= 0f ? 1f : Mathf.Clamp01((Time.realtimeSinceStartup - start) / seconds);
                    t = t * t * (3f - 2f * t);
                    var r = Along(keys, t, out var a);
                    art.style.left = r.x;
                    art.style.top = r.y;
                    art.style.width = r.width;
                    art.style.height = r.height;
                    art.style.opacity = a;
                }
                float At(int i) => alpha == null || i >= alpha.Length ? 1f : alpha[i];
                Rect Along(Rect[] k, float t, out float a)
                {
                    if (k.Length == 1)
                    {
                        a = At(0);
                        return k[0];
                    }
                    var f = t * (k.Length - 1);
                    var i = Mathf.Min((int)f, k.Length - 2);
                    var u = f - i;
                    // Catmull-Rom through the frame centres; size and opacity blend frame to frame.
                    Vector2 C(int j) => k[Mathf.Clamp(j, 0, k.Length - 1)].center;
                    var p0 = C(i - 1);
                    var p1 = C(i);
                    var p2 = C(i + 1);
                    var p3 = C(i + 2);
                    var c = 0.5f * (2f * p1 + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u * u + (-p0 + 3f * p1 - 3f * p2 + p3) * u * u * u);
                    var size = Vector2.Lerp(k[i].size, k[i + 1].size, u);
                    a = Mathf.Lerp(At(i), At(i + 1), u);
                    return new Rect(c - size * 0.5f, size);
                }
                Place();
                if (keys.Length > 1) art.schedule.Execute(Place).Every(16).Until(() => Time.realtimeSinceStartup - start > seconds + 0.2f);
            }

            public void Refresh(BoardView v) { }
        }

        /// <summary>Slate 07: Figma drew a variant per pebble under the prompt's pebble button; show the picked one.</summary>
        sealed class PebbleVariantDecorator : IBoardDecorator
        {
            readonly int[] button;

            public PebbleVariantDecorator(int[] button) => this.button = button;

            public IEnumerable<int[]> Paths
            {
                get { yield return button; }
            }

            public void Attach(BoardView v) => Refresh(v);

            public void Refresh(BoardView v)
            {
                if (v.IsPhone || !(v.Get(button) is VisualElement b)) return;
                var chosen = Chosen(v.Node) - 1;
                for (var i = 0; i < b.hierarchy.childCount; i++) b.hierarchy[i].style.display = i == chosen ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        enum CairnMode
        {
            /// <summary>Every day's stone.</summary>
            All,
            /// <summary>Without today's stone if it is new (it falls on the next screen).</summary>
            BeforeToday,
            /// <summary>Today's new stone falls from the top and lands; the count updates as it does.</summary>
            Drop
        }

        /// <summary>
        /// Phone milestones: a cairn of one stone per day drawn, built from Figma's stone artwork (smaller towards
        /// the top, a little off-centre and tilted, the same every time), in a vertical scroll view.
        /// </summary>
        sealed class CairnDecorator : IBoardDecorator
        {
            static readonly int[][] Art = { PebbleNodes.Stone1, PebbleNodes.Stone2, PebbleNodes.Stone3 };
            static readonly Vector2[] ArtSize = { new Vector2(230f, 115.638f), new Vector2(176f, 115.631f), new Vector2(200f, 100.555f) };
            // Phone px: the scroll area runs from the top of the screen (behind the header, so a new stone drops in
            // from above) to the days bubble; Figma's bottom stone ends at 745.
            const float Top = 0f, Bottom = 762f, Base = 745f, Overlap = 18f, Width = 402f;
            const float Fall = 0.9f, Squash = 0.2f;
            readonly int[] cairn;
            readonly CairnMode mode;

            public CairnDecorator(int[] cairn, CairnMode mode)
            {
                this.cairn = cairn;
                this.mode = mode;
            }

            public IEnumerable<int[]> Paths
            {
                get { yield return cairn; }
            }

            struct Stone
            {
                public int Art;
                public Rect Rect;
                public float Tilt;
                public bool Mirror;
            }

            static float Jitter(int k, int salt)
            {
                var h = Mathf.Sin(k * 12.9898f + salt * 78.233f) * 43758.5453f;
                return (h - Mathf.Floor(h)) * 2f - 1f;
            }

            static List<Stone> Layout(int count)
            {
                var stones = new List<Stone>();
                var top = Base;
                for (var k = 0; k < count; k++)
                {
                    // Figma's two drawn stones, alternating and sometimes mirrored (stone 3 only has a placeholder image).
                    var art = k % 2;
                    var scale = k < 2 ? 1f : Mathf.Lerp(1f, 0.62f, (k - 1f) / (k + 7f)) * (0.94f + 0.06f * Jitter(k, 1));
                    var size = ArtSize[art] * scale;
                    var bottom = k == 0 ? Base : top + Overlap;
                    var cx = Width * 0.5f + (k == 0 ? 0f : 13f * Jitter(k, 2));
                    var rect = new Rect(cx - size.x * 0.5f, bottom - size.y, size.x, size.y);
                    stones.Add(new Stone { Art = art, Rect = rect, Tilt = k == 0 ? 0f : 5f * Jitter(k, 3), Mirror = k >= 2 && Jitter(k, 4) > 0f });
                    top = rect.y;
                }
                return stones;
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || v.Source == null) return;
                var frame = v.Get(cairn);
                var root = frame?.hierarchy.parent;
                if (root == null) return;
                frame.style.display = DisplayStyle.None;

                var days = Days(v.Node);
                var isNew = v.Node.B("stone_new") && days > 0;
                var count = mode == CairnMode.BeforeToday && isNew ? days - 1 : days;
                var falling = mode == CairnMode.Drop && isNew;
                var stones = Layout(count);
                var stackTop = stones.Count > 0 ? stones[stones.Count - 1].Rect.y : Base;
                var view = Bottom - Top;
                var height = Mathf.Max(view, Bottom - stackTop + 160f);
                float InContent(float y) => height - (Bottom - y);

                var scroll = new ScrollView(ScrollViewMode.Vertical)
                {
                    touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic,
                    verticalScrollerVisibility = ScrollerVisibility.Hidden,
                    horizontalScrollerVisibility = ScrollerVisibility.Hidden
                };
                scroll.name = "cairn";
                scroll.style.position = Position.Absolute;
                scroll.style.left = 0f;
                scroll.style.top = Top;
                scroll.style.width = Width;
                scroll.style.height = view;
                scroll.RegisterCallback<ClickEvent>(e => e.StopPropagation());
                var content = new VisualElement { pickingMode = PickingMode.Ignore };
                content.style.width = Width;
                content.style.height = height;
                scroll.Add(content);
                // Behind the header (the fade, status row and title stay on top), in front of the backdrop.
                var at = root.IndexOf(frame) + 1;
                for (var i = 0; i < root.childCount && at == root.IndexOf(frame) + 1; i++)
                    foreach (var k in root[i].Children())
                        if (k is Label l && l.text == "●●●")
                        {
                            at = Mathf.Max(0, i - 1); // the status row, after the header fade
                            break;
                        }
                root.Insert(at, scroll);

                // Each copy of the board gives one of each stone; take all three before moving any (paths shift).
                var pool = new[] { new Queue<VisualElement>(), new Queue<VisualElement>(), new Queue<VisualElement>() };
                VisualElement Take(int art)
                {
                    if (pool[art].Count == 0)
                    {
                        // The "today" cairn board has all three stones drawn (others keep stone 3 as an empty, hidden slot).
                        var source = Screens != null ? Screens.Get("10c-cairn--today") : null;
                        var copy = (source != null ? source : v.Source).Instantiate();
                        var found = new VisualElement[Art.Length];
                        for (var i = 0; i < Art.Length; i++) found[i] = Board.Resolve(copy, Art[i]);
                        for (var i = 0; i < Art.Length; i++) pool[i].Enqueue(found[i] ?? new VisualElement());
                    }
                    return pool[art].Dequeue();
                }
                VisualElement Make(Stone s)
                {
                    var e = Take(s.Art);
                    e.RemoveFromHierarchy();
                    e.style.display = DisplayStyle.Flex;
                    e.style.position = Position.Absolute;
                    var size = ArtSize[s.Art];
                    var k = s.Rect.width / size.x;
                    e.style.left = s.Rect.center.x - size.x * 0.5f;
                    e.style.top = InContent(s.Rect.center.y) - size.y * 0.5f;
                    e.style.scale = new Scale(new Vector2(s.Mirror ? -k : k, k));
                    e.style.rotate = new Rotate(new Angle(s.Tilt));
                    SetPicking(e, false);
                    content.Add(e);
                    return e;
                }
                var made = new List<VisualElement>();
                foreach (var s in stones) made.Add(Make(s));

                // Start at the bottom of the cairn, or where today's stone lands when the cairn is taller than the view.
                var landing = stones.Count > 0 ? InContent(stones[stones.Count - 1].Rect.y) : height;
                var offset = Mathf.Max(0f, height - view);
                if (falling) offset = Mathf.Clamp(landing - 140f, 0f, height - view);
                EventCallback<GeometryChangedEvent> settle = null;
                settle = _ =>
                {
                    scroll.UnregisterCallback(settle);
                    scroll.scrollOffset = new Vector2(0f, offset);
                };
                scroll.RegisterCallback(settle);

                if (!falling || made.Count == 0)
                {
                    v.Data[this] = true;
                    return;
                }
                // Today's stone drops from above the view, lands with a little squash, and the count ticks up.
                var stone = made[made.Count - 1];
                var last = stones[stones.Count - 1];
                var restTop = stone.style.top.value.value;
                // Element top and visual top differ by a constant (the stone scales about its centre).
                var from = offset - last.Rect.height - 40f - (InContent(last.Rect.y) - restTop);
                var start = Time.realtimeSinceStartup;
                v.Data[this] = false;
                var baseScale = last.Rect.width / ArtSize[last.Art].x;
                var flip = last.Mirror ? -1f : 1f;
                void Tick()
                {
                    var t = Time.realtimeSinceStartup - start;
                    if (t < Fall)
                    {
                        var u = t / Fall;
                        stone.style.top = Mathf.Lerp(from, restTop, u * u);
                        return;
                    }
                    stone.style.top = restTop;
                    var w = Mathf.Clamp01((t - Fall) / Squash);
                    var squash = Mathf.Sin(w * Mathf.PI) * 0.12f;
                    stone.style.scale = new Scale(new Vector2(flip * baseScale * (1f + squash), baseScale * (1f - squash)));
                    if (!(v.Data[this] is bool landed && landed))
                    {
                        v.Data[this] = true;
                        Refresh(v);
                    }
                }
                Tick();
                stone.schedule.Execute(Tick).Every(16).Until(() => Time.realtimeSinceStartup - start > Fall + Squash + 0.05f);
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                // The count shows the days before today's stone until it lands, then the days with it.
                if (!v.IsPhone || mode != CairnMode.Drop || !v.Data.TryGetValue(this, out var o) || !(o is bool landed)) return;
                var shown = landed ? Days(v.Node) : Mathf.Max(0, Days(v.Node) - 1);
                foreach (var kv in v.Board.TextFrom)
                {
                    if (kv.Key != "days" || !(v.Get(kv.Value) is TextElement t)) continue;
                    t.text = shown.ToString();
                    t.parent?.Query<Label>().ForEach(l =>
                    {
                        if (l.text.EndsWith("of drawing", StringComparison.Ordinal)) l.text = shown == 1 ? "day of drawing" : "days of drawing";
                    });
                }
            }
        }

        /// <summary>Hide layers once a variable is set (a tossed pebble leaves the garden).</summary>
        sealed class HideWhenDecorator : IBoardDecorator
        {
            readonly KeyValuePair<string, int[]>[] rules;

            public HideWhenDecorator(params KeyValuePair<string, int[]>[] rules) => this.rules = rules;

            public IEnumerable<int[]> Paths
            {
                get
                {
                    foreach (var r in rules) yield return r.Value;
                }
            }

            public void Attach(BoardView v) => Refresh(v);

            public void Refresh(BoardView v)
            {
                if (!v.IsPhone) return;
                foreach (var r in rules)
                {
                    var e = v.Get(r.Value);
                    if (e != null) e.style.display = v.Node.B(r.Key) ? DisplayStyle.None : DisplayStyle.Flex;
                }
            }
        }

        /// <summary>Phone 22/22b: Figma only drew the "3 min" knob as selected, so draw whichever length is chosen.</summary>
        sealed class TimerChoiceDecorator : IBoardDecorator
        {
            readonly int[] three;
            readonly int[] five;
            readonly int[] ten;

            public TimerChoiceDecorator(int[] three, int[] five, int[] ten)
            {
                this.three = three;
                this.five = five;
                this.ten = ten;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return three;
                    yield return five;
                    yield return ten;
                }
            }

            public void Attach(BoardView v) => Refresh(v);

            public void Refresh(BoardView v)
            {
                if (!v.IsPhone) return;
                var five = v.Node.B("timer5");
                var ten = v.Node.B("timer10");
                Mark(v.Get(three), !five && !ten);
                Mark(v.Get(this.five), five);
                Mark(v.Get(this.ten), ten);
            }

            static void Mark(VisualElement e, bool on)
            {
                if (e == null) return;
                e.style.backgroundColor = on ? Color.white : Color.clear;
                SetBorder(e.style, on ? 3f : 0f, Accent, 26f);
            }
        }
    }
}
