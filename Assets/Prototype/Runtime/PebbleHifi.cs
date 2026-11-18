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

            boards["22-slate---timer"].Decorate(new TimerChoiceDecorator(PebbleNodes.Timer5, PebbleNodes.Timer10));
            boards["22b-slate-settings--not-connected"].Decorate(new TimerChoiceDecorator(PebbleNodes.Timer5NotConnected, PebbleNodes.Timer10NotConnected));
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
                // Figma spaces the cards 14 px apart; the import lost that, which shows once a third card wraps.
                grid.style.justifyContent = Justify.SpaceBetween;
                foreach (var c in grid.Children()) c.style.marginBottom = 14f;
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

        /// <summary>Phone 22/22b: Figma only built the "3 min" knob, so draw the selection for 5 and 10 min.</summary>
        sealed class TimerChoiceDecorator : IBoardDecorator
        {
            readonly int[] five;
            readonly int[] ten;

            public TimerChoiceDecorator(int[] five, int[] ten)
            {
                this.five = five;
                this.ten = ten;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return five;
                    yield return ten;
                }
            }

            public void Attach(BoardView v) => Refresh(v);

            public void Refresh(BoardView v)
            {
                if (!v.IsPhone) return;
                Mark(v.Get(five), v.Node.B("timer5"));
                Mark(v.Get(ten), v.Node.B("timer10"));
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
