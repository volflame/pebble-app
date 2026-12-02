using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Figma art the UXML importer lost, redrawn with Painter2D: layers it exported as empty boxes or blank images
    /// (hidden layers export as a 1x1 transparent PNG; zero-height lines get no box), and dashed strokes, which UI
    /// Toolkit borders can't draw. Geometry is Figma's, in Figma px of the element being drawn into.
    /// </summary>
    public static class PebbleFigmaArt
    {
        /// <summary>Class on every element this file draws into (the self-test looks for it).</summary>
        public const string ArtClass = "pebble-figma-art";

        static readonly Color Accent = new Color32(0x76, 0xB8, 0xE1, 0xFF);
        static readonly Color PebbleGrey = new Color32(0x8A, 0x87, 0x84, 0xFF);
        static readonly Color Yours = new Color32(0xFF, 0x00, 0x00, 0xFF);
        static readonly Color Sams = new Color32(0x27, 0x00, 0xD4, 0xFF);

        public static void Apply(Dictionary<string, Board> boards)
        {
            // Slate: the "connected!" link glyph (phone — ✓ — slate) and the "not connected…" glyph's boxes.
            foreach (var b in boards.Values) b.Decorate(SlateGlyphs);

            // Phone, not connected: the "slate not connected" pill and the settings tile are dashed in Figma.
            foreach (var key in new[] { "01-home--not-connected", "01b-connect-first" })
            {
                boards[key].Decorate(new DashedDecorator(new[] { 0, 0, 3, 1 }, 6f, 5f));
                boards[key].Decorate(new DashedDecorator(new[] { 0, 0, 7, 1, 1, 0 }, 10f, 7f, aboveChildren: true));
            }

            // Home tiles: Figma strokes a frame over its contents, but UI Toolkit draws a border under its children,
            // so tile art that reaches the edge (my garden's rock) covered the outline. It is drawn again on top.
            int[][] tiles =
            {
                new[] { 0, 0, 7, 0, 0, 0 }, new[] { 0, 0, 7, 0, 1, 0 }, new[] { 0, 0, 7, 1, 0, 0 }, new[] { 0, 0, 7, 2, 0 }
            };
            foreach (var key in new[] { "01-home--not-connected", "01b-connect-first", "04-home" })
                boards[key].Decorate(new FrameOnTopDecorator(tiles));

            // 19: the six pebbles in the pond and the legend's two swatches were empty frames.
            boards["19-garden-with-Sam"].Decorate(new GardenPebblesDecorator());
        }

        static readonly SlateGlyphDecorator SlateGlyphs = new SlateGlyphDecorator();

        /// <summary>
        /// 19's pebble <paramref name="index"/> (0, 2, 4: yours, outlined red; 1, 3, 5: Sam's, blue) drawn into
        /// <paramref name="e"/>, a 104x90 frame, for the 2D shared garden's own pebbles.
        /// </summary>
        public static void DrawSharedPebble(VisualElement e, int index) => GardenPebblesDecorator.DrawPebble(e, index);

        // ---------------------------------------------------------------------------------------------------------
        // Slate glyphs

        /// <summary>
        /// Slate: under "connected!", Figma's link glyph sits in a 320x120 row whose vectors were hidden in the
        /// component, so they imported blank; it is drawn here. Under "not connected…" the art imported, but in the
        /// wrong boxes (see FitNotConnected).
        /// </summary>
        sealed class SlateGlyphDecorator : IBoardDecorator
        {
            public IEnumerable<int[]> Paths
            {
                get { yield break; }
            }

            public void Attach(BoardView v)
            {
                if (v.IsPhone) return;
                foreach (var part in v.Board.SlateParts)
                    v.Get(part)?.Query<Label>().ForEach(l =>
                    {
                        var row = GlyphRow(l);
                        if (row == null) return;
                        if (l.text == "connected!") DrawInto(row, ConnectedGlyph);
                        else if (l.text == "not connected…") FitNotConnected(row);
                    });
            }

            public void Refresh(BoardView v) { }

            /// <summary>The 320x120 glyph row two below the status label (a spacer sits between), if this is one.</summary>
            static VisualElement GlyphRow(Label l)
            {
                if (l.text != "connected!" && l.text != "not connected…") return null;
                var column = l.parent;
                if (column == null) return null;
                var i = column.IndexOf(l) + 2;
                return i < column.childCount && column[i].childCount == 7 ? column[i] : null;
            }

            /// <summary>
            /// "not connected…": the dashed connector line had no height, so it never showed; and the phone, slate, ⓧ
            /// ring and ✕ were exported with their stroke but boxed to Figma's stroke-less bounds, so each shrank to
            /// fit. Each gets the box its export was cut to: Figma's bounds plus half the stroke all round.
            /// </summary>
            static void FitNotConnected(VisualElement row)
            {
                if (row.ClassListContains(ArtClass)) return;
                row.AddToClassList(ArtClass);
                Box(row[0], 4f, 16f, 52f, 88f);    // phone: 48x84, stroke 4
                Box(row[2], 188f, 20f, 128f, 84f); // slate: 124x80, stroke 4
                Box(row[4], 56f, 58f, 132f, 4f);   // connector: x 58–186 at y 60, stroke 4, round caps (gap for ⓧ baked in)
                Box(row[5], 98f, 36f, 48f, 48f);   // ⓧ ring: 44x44, stroke 4
                Box(row[6], 112f, 50f, 20f, 20f);  // ✕: 16x16, stroke 4
            }

            static void Box(VisualElement e, float x, float y, float w, float h)
            {
                e.style.left = x;
                e.style.top = y;
                e.style.width = w;
                e.style.height = h;
                e.style.right = StyleKeyword.Auto;
                e.style.bottom = StyleKeyword.Auto;
            }

            static void ConnectedGlyph(Painter2D p, float k)
            {
                p.lineJoin = LineJoin.Round;
                p.strokeColor = Color.white;
                p.fillColor = Color.white;
                p.lineWidth = 4f * k;
                RoundRect(p, new Rect(6f, 18f, 48f, 84f), 10f, k); // phone
                p.Stroke();
                RoundRect(p, new Rect(190f, 22f, 124f, 80f), 10f, k); // slate
                p.Stroke();
                RoundRect(p, new Rect(22f, 24f, 16f, 4f), 2f, k); // phone's speaker
                p.Fill();
                RoundRect(p, new Rect(240f, 104f, 24f, 4f), 2f, k); // slate's stand
                p.Fill();
                p.lineCap = LineCap.Round;
                p.BeginPath();
                p.MoveTo(new Vector2(58f, 60f) * k);
                p.LineTo(new Vector2(186f, 60f) * k);
                p.Stroke();
                Circle(p, new Vector2(122f, 60f), 22f, k);
                p.Fill();
                p.strokeColor = Accent;
                p.lineWidth = 5f * k;
                p.BeginPath();
                p.MoveTo(new Vector2(110f, 61f) * k);
                p.LineTo(new Vector2(118f, 69f) * k);
                p.LineTo(new Vector2(134f, 51f) * k);
                p.Stroke();
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // 19: pebbles in the pond

        /// <summary>Figma's pebble outlines (vector-relative cubic paths: start, then 4 x (c1, c2, end)).</summary>
        static readonly float[] BlobA =
        {
            0.7786f, 40.4180f, -4.7598f, 16.8796f, 20.1633f, -2.5050f, 46.4710f, 0.2642f, 72.7787f, 3.0334f, 92.1633f, 22.4180f,
            86.6248f, 43.1873f, 81.0863f, 63.9565f, 57.5479f, 76.4180f, 31.2402f, 73.6488f, 4.9325f, 70.8796f, 6.3171f, 63.9565f,
            0.7786f, 40.4180f,
        };

        static readonly float[] BlobB =
        {
            0.5746f, 34.9951f, 3.3439f, 10.0720f, 28.2669f, -2.3895f, 51.8054f, 0.3797f, 75.3439f, 3.1490f, 94.7285f, 23.9182f,
            86.4208f, 44.6874f, 78.1131f, 65.4567f, 51.8054f, 75.1490f, 28.2669f, 70.9951f, 4.7285f, 66.8413f, -2.1946f, 59.9182f,
            0.5746f, 34.9951f,
        };

        static readonly float[] BlobC =
        {
            2.2086f, 30.5874f, 7.7471f, 5.6643f, 32.6702f, -4.0280f, 54.8240f, 1.5105f, 76.9779f, 7.0490f, 86.6702f, 31.9720f,
            79.7471f, 54.1259f, 72.8240f, 76.2797f, 45.1317f, 80.4336f, 22.9779f, 74.8951f, 0.8240f, 69.3566f, -3.3298f, 55.5105f,
            2.2086f, 30.5874f,
        };

        static readonly float[] BlobD =
        {
            0.5034f, 45.6923f, -3.6505f, 20.7692f, 18.5034f, 0f, 44.8111f, 0f, 71.1188f, 0f, 91.8880f, 18.0000f,
            87.7342f, 42.9231f, 83.5803f, 67.8462f, 60.0418f, 80.3077f, 33.7342f, 77.5385f, 7.4265f, 74.7692f, 4.6572f, 70.6154f,
            0.5034f, 45.6923f,
        };

        static readonly Vector2 SizeA = new Vector2(87.574f, 74.032f);
        static readonly Vector2 SizeB = new Vector2(88.378f, 71.939f);
        static readonly Vector2 SizeC = new Vector2(81.950f, 77.104f);
        static readonly Vector2 SizeD = new Vector2(88.265f, 77.918f);

        /// <summary>
        /// 19 "you &amp; Sam": grey pebbles outlined red (yours) or blue (Sam's), and the legend's matching swatches.
        /// Each is drawn into the frame Figma gave it (104x90 pebbles, 28x24 swatches), at Figma's offset in it.
        /// </summary>
        sealed class GardenPebblesDecorator : IBoardDecorator
        {
            struct Spec
            {
                public int[] Path;
                public float[] Shape;
                public Vector2 Size, Offset, Frame;
                public float Scale;
                public Color Outline;
            }

            static readonly Vector2 Pebble = new Vector2(104f, 90f);
            static readonly Vector2 Swatch = new Vector2(28f, 24f);

            static readonly Spec[] Specs =
            {
                new Spec { Path = new[] { 0, 0, 9, 0, 0 }, Shape = BlobA, Size = SizeA, Offset = new Vector2(13f, 8f), Frame = Pebble, Scale = 1f, Outline = Yours },
                new Spec { Path = new[] { 0, 0, 9, 1, 0 }, Shape = BlobB, Size = SizeB, Offset = new Vector2(9f, 5f), Frame = Pebble, Scale = 1f, Outline = Sams },
                new Spec { Path = new[] { 0, 0, 9, 2, 0 }, Shape = BlobC, Size = SizeC, Offset = new Vector2(16f, 7f), Frame = Pebble, Scale = 1f, Outline = Yours },
                new Spec { Path = new[] { 0, 0, 9, 3, 0 }, Shape = BlobD, Size = SizeD, Offset = new Vector2(8f, 7f), Frame = Pebble, Scale = 1f, Outline = Sams },
                new Spec { Path = new[] { 0, 0, 9, 4, 0 }, Shape = BlobD, Size = SizeD, Offset = new Vector2(8f, 7f), Frame = Pebble, Scale = 1f, Outline = Yours },
                new Spec { Path = new[] { 0, 0, 9, 5, 0 }, Shape = BlobA, Size = SizeA, Offset = new Vector2(13f, 8f), Frame = Pebble, Scale = 1f, Outline = Sams },
                new Spec { Path = new[] { 0, 0, 7, 0 }, Shape = BlobA, Size = SizeA, Offset = new Vector2(4f, 2f), Frame = Swatch, Scale = 0.26667f, Outline = Yours },
                new Spec { Path = new[] { 0, 0, 7, 3 }, Shape = BlobB, Size = SizeB, Offset = new Vector2(3f, 1f), Frame = Swatch, Scale = 0.26667f, Outline = Sams },
            };

            public IEnumerable<int[]> Paths
            {
                get
                {
                    foreach (var s in Specs) yield return s.Path;
                }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone) return;
                foreach (var s in Specs)
                    if (v.IsMine(s.Path) && v.Get(s.Path) is VisualElement e) Draw(e, s);
            }

            /// <summary>Draws pebble <paramref name="index"/> of the six (Figma's order: yours at 0, 2, 4, Sam's at 1, 3, 5).</summary>
            public static void DrawPebble(VisualElement e, int index) => Draw(e, Specs[((index % 6) + 6) % 6]);

            static void Draw(VisualElement e, Spec spec)
            {
                e.AddToClassList(ArtClass);
                e.generateVisualContent += ctx =>
                {
                    var k = e.layout.width / spec.Frame.x;
                    if (!(k > 0f)) return;
                    var p = ctx.painter2D;
                    var size = spec.Size * spec.Scale;
                    // Figma strokes these 2 px inside: fill the outline, then stroke 1 px in from its edge.
                    p.fillColor = PebbleGrey;
                    Shape(p, spec.Shape, spec.Offset, spec.Scale, Vector2.one, size, k);
                    p.Fill();
                    p.strokeColor = spec.Outline;
                    p.lineWidth = 2f * k;
                    p.lineJoin = LineJoin.Round;
                    var inset = new Vector2((size.x - 2f) / size.x, (size.y - 2f) / size.y);
                    Shape(p, spec.Shape, spec.Offset, spec.Scale, inset, size, k);
                    p.Stroke();
                };
                e.MarkDirtyRepaint();
            }

            public void Refresh(BoardView v) { }

            /// <summary>One closed cubic outline, scaled by <paramref name="inset"/> about its own centre.</summary>
            static void Shape(Painter2D p, float[] s, Vector2 offset, float scale, Vector2 inset, Vector2 size, float k)
            {
                var centre = size * 0.5f;
                Vector2 At(int i)
                {
                    var local = new Vector2(s[i], s[i + 1]) * scale;
                    local = centre + Vector2.Scale(local - centre, inset);
                    return (offset + local) * k;
                }

                p.BeginPath();
                p.MoveTo(At(0));
                for (var i = 2; i + 5 < s.Length; i += 6) p.BezierCurveTo(At(i), At(i + 2), At(i + 4));
                p.ClosePath();
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // Dashed borders

        /// <summary>Phone: one element's solid border, dashed as in Figma (same colour, width and radius; stroke inside).</summary>
        sealed class DashedDecorator : IBoardDecorator
        {
            readonly int[] path;
            readonly float dash, gap;
            readonly bool aboveChildren;

            public DashedDecorator(int[] path, float dash, float gap, bool aboveChildren = false)
            {
                this.path = path;
                this.dash = dash;
                this.gap = gap;
                this.aboveChildren = aboveChildren;
            }

            public IEnumerable<int[]> Paths
            {
                get { yield return path; }
            }

            public void Attach(BoardView v)
            {
                if (v.IsPhone && v.IsMine(path) && v.Get(path) is VisualElement e) Dash(e, dash, gap, aboveChildren);
            }

            public void Refresh(BoardView v) { }
        }

        /// <summary>
        /// Swaps an element's border for a dashed one: the border keeps its width (so layout doesn't move) but turns
        /// clear, and the dashes are drawn over it, inside the element's rounded outline. Drawn on the element itself,
        /// the dashes sit under its children. With aboveChildren they go on an overlay over the border box, on top of the
        /// children, and the element stops hiding its overflow: with its border clear it clips everything to inside the
        /// border, so the settings tile's dashes showed only at the corners. (Its art sits well inside it.)
        /// </summary>
        public static void Dash(VisualElement e, float dash, float gap, bool aboveChildren = false)
        {
            Color? colour = null;
            float width = 0f, radius = 0f;
            e.AddToClassList(ArtClass);
            var target = e;
            if (aboveChildren)
            {
                target = new VisualElement { pickingMode = PickingMode.Ignore };
                target.style.position = Position.Absolute;
                e.Add(target);
                e.style.overflow = Overflow.Visible;
                target.RegisterCallback<GeometryChangedEvent>(_ => target.MarkDirtyRepaint());
            }
            e.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (colour.HasValue) return;
                var s = e.resolvedStyle;
                colour = s.borderTopColor;
                width = s.borderTopWidth;
                radius = s.borderTopLeftRadius;
                e.style.borderTopColor = Color.clear;
                e.style.borderRightColor = Color.clear;
                e.style.borderBottomColor = Color.clear;
                e.style.borderLeftColor = Color.clear;
                if (target != e)
                {
                    target.style.left = -width;
                    target.style.top = -width;
                    target.style.right = -width;
                    target.style.bottom = -width;
                }
                target.MarkDirtyRepaint();
            });
            target.generateVisualContent += ctx =>
            {
                if (!colour.HasValue || width <= 0f) return;
                var w = target.layout.width;
                var h = target.layout.height;
                if (!(w > 0f) || !(h > 0f)) return;
                var half = width * 0.5f;
                var r = new Rect(half, half, w - width, h - width);
                var points = RoundRectPoints(r, Mathf.Max(0f, Mathf.Min(radius - half, Mathf.Min(r.width, r.height) * 0.5f)));
                var p = ctx.painter2D;
                p.strokeColor = colour.Value;
                p.lineWidth = width;
                p.lineCap = LineCap.Butt;
                p.lineJoin = LineJoin.Round;
                DashedPolyline(p, points, dash, gap);
            };
        }

        /// <summary>Redraws each element's border on top of its children (see FrameOnTop).</summary>
        sealed class FrameOnTopDecorator : IBoardDecorator
        {
            readonly int[][] paths;

            public FrameOnTopDecorator(int[][] paths) => this.paths = paths;

            public IEnumerable<int[]> Paths => paths;

            public void Attach(BoardView v)
            {
                if (!v.IsPhone) return;
                foreach (var path in paths)
                    if (v.IsMine(path) && v.Get(path) is VisualElement e) FrameOnTop(e);
            }

            public void Refresh(BoardView v) { }
        }

        /// <summary>
        /// Draws an element's border again on an overlay over its border box, above its children, the way Figma
        /// strokes a frame over its contents. Width, colour and corner radii are the element's own; taps pass through.
        /// </summary>
        public static void FrameOnTop(VisualElement e)
        {
            var frame = new VisualElement { pickingMode = PickingMode.Ignore };
            frame.style.position = Position.Absolute;
            e.Add(frame);
            var done = false;
            e.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (done) return;
                done = true;
                var s = e.resolvedStyle;
                var w = s.borderTopWidth;
                if (w <= 0f)
                {
                    frame.RemoveFromHierarchy();
                    return;
                }
                var f = frame.style;
                f.left = -w;
                f.top = -w;
                f.right = -w;
                f.bottom = -w;
                f.borderTopWidth = w;
                f.borderRightWidth = w;
                f.borderBottomWidth = w;
                f.borderLeftWidth = w;
                f.borderTopColor = s.borderTopColor;
                f.borderRightColor = s.borderTopColor;
                f.borderBottomColor = s.borderTopColor;
                f.borderLeftColor = s.borderTopColor;
                f.borderTopLeftRadius = s.borderTopLeftRadius;
                f.borderTopRightRadius = s.borderTopRightRadius;
                f.borderBottomRightRadius = s.borderBottomRightRadius;
                f.borderBottomLeftRadius = s.borderBottomLeftRadius;
            });
        }

        /// <summary>A closed rounded rectangle as a polyline, clockwise from the end of the top-left corner.</summary>
        static List<Vector2> RoundRectPoints(Rect r, float radius)
        {
            const int steps = 10;
            var pts = new List<Vector2>();
            void Corner(Vector2 centre, float from)
            {
                for (var i = 0; i <= steps; i++)
                {
                    var a = (from + 90f * i / steps) * Mathf.Deg2Rad;
                    pts.Add(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
                }
            }

            Corner(new Vector2(r.xMax - radius, r.yMin + radius), -90f);
            Corner(new Vector2(r.xMax - radius, r.yMax - radius), 0f);
            Corner(new Vector2(r.xMin + radius, r.yMax - radius), 90f);
            Corner(new Vector2(r.xMin + radius, r.yMin + radius), 180f);
            pts.Add(pts[0]);
            return pts;
        }

        /// <summary>Strokes dashes along a closed polyline, the period stretched so a whole number of dashes fits.</summary>
        static void DashedPolyline(Painter2D p, List<Vector2> pts, float dash, float gap)
        {
            var cum = new float[pts.Count];
            for (var i = 1; i < pts.Count; i++) cum[i] = cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
            var total = cum[pts.Count - 1];
            if (total <= 0f) return;
            var n = Mathf.Max(1, Mathf.RoundToInt(total / (dash + gap)));
            var period = total / n;
            var on = period * dash / (dash + gap);

            Vector2 At(float d, ref int seg)
            {
                while (seg < pts.Count - 2 && cum[seg + 1] < d) seg++;
                var len = cum[seg + 1] - cum[seg];
                return len > 0f ? Vector2.Lerp(pts[seg], pts[seg + 1], (d - cum[seg]) / len) : pts[seg];
            }

            p.BeginPath();
            var s = 0;
            for (var k = 0; k < n; k++)
            {
                var a = k * period;
                var b = a + on;
                p.MoveTo(At(a, ref s));
                var t = s;
                while (t + 1 < pts.Count && cum[t + 1] < b) p.LineTo(pts[++t]);
                p.LineTo(At(b, ref t));
            }
            p.Stroke();
        }

        // ---------------------------------------------------------------------------------------------------------
        // Shared drawing

        static void DrawInto(VisualElement e, System.Action<Painter2D, float> draw)
        {
            if (e.ClassListContains(ArtClass)) return;
            e.AddToClassList(ArtClass);
            e.generateVisualContent += ctx =>
            {
                var k = e.layout.width / 320f;
                if (k > 0f) draw(ctx.painter2D, k);
            };
            e.MarkDirtyRepaint();
        }

        const float Kappa = 0.5523f;

        static void RoundRect(Painter2D p, Rect r, float radius, float k)
        {
            var c = radius * Kappa;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + radius, r.yMin) * k);
            p.LineTo(new Vector2(r.xMax - radius, r.yMin) * k);
            p.BezierCurveTo(new Vector2(r.xMax - radius + c, r.yMin) * k, new Vector2(r.xMax, r.yMin + radius - c) * k, new Vector2(r.xMax, r.yMin + radius) * k);
            p.LineTo(new Vector2(r.xMax, r.yMax - radius) * k);
            p.BezierCurveTo(new Vector2(r.xMax, r.yMax - radius + c) * k, new Vector2(r.xMax - radius + c, r.yMax) * k, new Vector2(r.xMax - radius, r.yMax) * k);
            p.LineTo(new Vector2(r.xMin + radius, r.yMax) * k);
            p.BezierCurveTo(new Vector2(r.xMin + radius - c, r.yMax) * k, new Vector2(r.xMin, r.yMax - radius + c) * k, new Vector2(r.xMin, r.yMax - radius) * k);
            p.LineTo(new Vector2(r.xMin, r.yMin + radius) * k);
            p.BezierCurveTo(new Vector2(r.xMin, r.yMin + radius - c) * k, new Vector2(r.xMin + radius - c, r.yMin) * k, new Vector2(r.xMin + radius, r.yMin) * k);
            p.ClosePath();
        }

        static void Circle(Painter2D p, Vector2 centre, float radius, float k)
        {
            RoundRect(p, new Rect(centre.x - radius, centre.y - radius, radius * 2f, radius * 2f), radius, k);
        }
    }
}
