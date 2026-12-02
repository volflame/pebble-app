using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>What a stroke is: a pencil line, an eraser line (paints the paper back), or a paint-bucket fill.</summary>
    public static class DrawTool
    {
        public const int Pencil = 0, Eraser = 1, Fill = 2;
    }

    /// <summary>
    /// Vector drawing surface. Interactive on the slate (finger or Pencil); read-only on the phone, where it
    /// fits the drawing's bounds into whatever box it sits in. Strokes are drawn in order: pencil and eraser lines as
    /// vectors, paint-bucket fills as textures (see <see cref="Fills"/>).
    /// </summary>
    public sealed class DrawingSurface : VisualElement
    {
        /// <summary>The canvas colour: the eraser paints it back.</summary>
        public static readonly Color Paper = Color.white;
        public const float EraserWidth = 0.035f;

        public Func<IReadOnlyList<Stroke>> Strokes;
        public Action<Stroke> Finished;
        public Color Ink = new Color32(0x2B, 0x2A, 0x28, 0xFF);
        /// <summary>Line width as a fraction of the canvas width.</summary>
        public float Width = 0.0075f;
        /// <summary><see cref="DrawTool"/>: pencil, eraser or fill.</summary>
        public int Tool;
        public bool FitToContent;

        readonly bool interactive;
        Stroke live;
        int pointer = PointerId.invalidPointerId;

        public DrawingSurface(bool interactive)
        {
            this.interactive = interactive;
            pickingMode = interactive ? PickingMode.Position : PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.top = 0f;
            style.right = 0f;
            style.bottom = 0f;
            generateVisualContent += Paint;
            if (!interactive) return;
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCancelEvent>(OnCancel);
            RegisterCallback<PointerCaptureOutEvent>(_ => Finish());
            // Strokes are not taps.
            RegisterCallback<ClickEvent>(e => e.StopPropagation());
        }

        Vector2 ToCanvas(Vector3 local)
        {
            var w = Mathf.Max(1f, contentRect.width);
            return new Vector2(local.x / w, local.y / w);
        }

        float Aspect => contentRect.width < 1f ? 0.6f : contentRect.height / contentRect.width;

        static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 12);

        void OnDown(PointerDownEvent e)
        {
            if (pointer != PointerId.invalidPointerId) return;
            e.StopPropagation();
            var at = ToCanvas(e.localPosition);
            if (Tool == DrawTool.Fill)
            {
                // One tap, one fill: the paint bucket floods the area under the finger (if it isn't that colour already).
                var fill = new Stroke { id = NewId(), color = Ink, tool = DrawTool.Fill, aspect = Aspect };
                fill.points.Add(at);
                if (Fills.WouldChange(Strokes?.Invoke(), fill)) Finished?.Invoke(fill);
                MarkDirtyRepaint();
                return;
            }
            pointer = e.pointerId;
            this.CapturePointer(pointer);
            var eraser = Tool == DrawTool.Eraser;
            live = new Stroke
            {
                id = NewId(),
                color = eraser ? Paper : Ink,
                width = eraser ? EraserWidth : Width,
                tool = eraser ? DrawTool.Eraser : DrawTool.Pencil,
                aspect = Aspect
            };
            live.points.Add(at);
            MarkDirtyRepaint();
        }

        void OnMove(PointerMoveEvent e)
        {
            if (e.pointerId != pointer || live == null) return;
            var p = ToCanvas(e.localPosition);
            var last = live.points[live.points.Count - 1];
            if ((p - last).sqrMagnitude < 0.0000025f) return;
            live.points.Add(p);
            MarkDirtyRepaint();
        }

        void OnUp(PointerUpEvent e)
        {
            if (e.pointerId == pointer) Finish();
        }

        void OnCancel(PointerCancelEvent e)
        {
            if (e.pointerId == pointer) Finish();
        }

        void Finish()
        {
            if (pointer == PointerId.invalidPointerId) return;
            var id = pointer;
            var stroke = live;
            pointer = PointerId.invalidPointerId;
            live = null;
            if (this.HasPointerCapture(id)) this.ReleasePointer(id);
            if (stroke != null) Finished?.Invoke(stroke);
            MarkDirtyRepaint();
        }

        void Paint(MeshGenerationContext ctx)
        {
            var rect = contentRect;
            if (rect.width < 1f || rect.height < 1f) return;
            var list = Strokes?.Invoke();

            var scale = rect.width;
            var offset = Vector2.zero;
            if (FitToContent)
            {
                if (!Bounds(list, out var min, out var max)) return;
                var pad = 0.03f;
                min -= new Vector2(pad, pad);
                max += new Vector2(pad, pad);
                var size = max - min;
                scale = Mathf.Min(rect.width / Mathf.Max(size.x, 0.001f), rect.height / Mathf.Max(size.y, 0.001f));
                scale = Mathf.Min(scale, rect.width / 0.3f);
                offset = new Vector2(rect.width, rect.height) * 0.5f - (min + size * 0.5f) * scale;
            }

            var p = ctx.painter2D;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            if (list != null)
                for (var i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if (s == null) continue;
                    if (s.tool == DrawTool.Fill) DrawFill(ctx, Fills.For(list, i), scale, offset);
                    else Draw(p, s, scale, offset);
                }
            if (live != null) Draw(p, live, scale, offset);
        }

        static void Draw(Painter2D p, Stroke s, float scale, Vector2 offset)
        {
            if (s == null || s.points == null || s.points.Count == 0) return;
            p.strokeColor = s.color;
            p.lineWidth = Mathf.Clamp(s.width * scale, 1.5f, s.tool == DrawTool.Eraser ? 120f : 40f);
            p.BeginPath();
            var first = s.points[0] * scale + offset;
            p.MoveTo(first);
            if (s.points.Count == 1) p.LineTo(first + new Vector2(0.1f, 0f));
            for (var i = 1; i < s.points.Count; i++) p.LineTo(s.points[i] * scale + offset);
            p.Stroke();
        }

        /// <summary>A fill's texture covers the whole canvas (1 × aspect canvas units), transparent outside the fill.</summary>
        static void DrawFill(MeshGenerationContext ctx, Fills.Result fill, float scale, Vector2 offset)
        {
            if (fill == null || fill.Texture == null) return;
            var w = scale;
            var h = fill.Aspect * scale;
            var mesh = ctx.Allocate(4, 6, fill.Texture);
            var tint = Color.white;
            var z = Vertex.nearZ;
            mesh.SetNextVertex(new Vertex { position = new Vector3(offset.x, offset.y, z), tint = tint, uv = new Vector2(0f, 1f) });
            mesh.SetNextVertex(new Vertex { position = new Vector3(offset.x + w, offset.y, z), tint = tint, uv = new Vector2(1f, 1f) });
            mesh.SetNextVertex(new Vertex { position = new Vector3(offset.x + w, offset.y + h, z), tint = tint, uv = new Vector2(1f, 0f) });
            mesh.SetNextVertex(new Vertex { position = new Vector3(offset.x, offset.y + h, z), tint = tint, uv = new Vector2(0f, 0f) });
            mesh.SetNextIndex(0);
            mesh.SetNextIndex(1);
            mesh.SetNextIndex(2);
            mesh.SetNextIndex(0);
            mesh.SetNextIndex(2);
            mesh.SetNextIndex(3);
        }

        /// <summary>What the drawing covers, in canvas units: pencil lines and fills (erasing doesn't make it bigger).</summary>
        static bool Bounds(IReadOnlyList<Stroke> list, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            var any = false;
            if (list == null) return false;
            for (var i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (s?.points == null || s.tool == DrawTool.Eraser) continue;
                if (s.tool == DrawTool.Fill)
                {
                    var f = Fills.For(list, i);
                    if (f == null || f.Area.width <= 0f) continue;
                    min = Vector2.Min(min, f.Area.min);
                    max = Vector2.Max(max, f.Area.max);
                    any = true;
                    continue;
                }
                foreach (var pt in s.points)
                {
                    min = Vector2.Min(min, pt);
                    max = Vector2.Max(max, pt);
                    any = true;
                }
            }
            return any;
        }
    }

    /// <summary>
    /// Paint-bucket fills. A fill floods the area of one colour around the point tapped, as the canvas looked just
    /// before it: every earlier line, eraser line and fill is rasterised at a fixed size (so the slate and the phone get
    /// the same area), then a flood fill from the tapped pixel gives a mask, drawn as a texture in the fill's colour.
    /// Results are cached per fill and the strokes before it.
    /// </summary>
    public static class Fills
    {
        /// <summary>Raster width; the height follows the canvas's aspect.</summary>
        public const int RasterWidth = 1024;
        const int MaxCached = 48;
        const int White = unchecked((int)0xFFFFFFFF);

        public sealed class Result
        {
            public Texture2D Texture;
            /// <summary>The filled pixels (row-major from the top), for later fills.</summary>
            public bool[] Mask;
            public int Width, Height;
            public float Aspect;
            /// <summary>The filled area in canvas units (empty when nothing was filled).</summary>
            public Rect Area;
        }

        static readonly Dictionary<string, Result> cache = new Dictionary<string, Result>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();

        static void Clear()
        {
            foreach (var r in cache.Values)
                if (r.Texture != null) UnityEngine.Object.Destroy(r.Texture);
            cache.Clear();
        }

        static string Key(IReadOnlyList<Stroke> list, int index)
        {
            var h = 17;
            unchecked
            {
                for (var i = 0; i < index; i++) h = h * 31 + (list[i]?.id?.GetHashCode() ?? 0);
            }
            return list[index].id + ":" + index + ":" + h;
        }

        /// <summary>The fill at <paramref name="index"/> (computed once, then cached).</summary>
        public static Result For(IReadOnlyList<Stroke> list, int index)
        {
            if (list == null || index < 0 || index >= list.Count || list[index] == null || list[index].tool != DrawTool.Fill) return null;
            var key = Key(list, index);
            if (cache.TryGetValue(key, out var hit)) return hit;
            if (cache.Count >= MaxCached) Clear();
            var r = Compute(list, index);
            cache[key] = r;
            return r;
        }

        /// <summary>Whether a new fill would change anything (not on an area that is already its colour).</summary>
        public static bool WouldChange(IReadOnlyList<Stroke> list, Stroke fill)
        {
            var aspect = fill.aspect > 0f ? fill.aspect : 0.6f;
            var w = RasterWidth;
            var h = Mathf.Max(1, Mathf.RoundToInt(w * aspect));
            var px = Rasterise(list, list?.Count ?? 0, w, h, aspect);
            if (!Seed(fill, w, h, out var seed)) return false;
            return px[seed] != Pack(fill.color);
        }

        static Result Compute(IReadOnlyList<Stroke> list, int index)
        {
            var fill = list[index];
            var aspect = fill.aspect > 0f ? fill.aspect : 0.6f;
            var w = RasterWidth;
            var h = Mathf.Max(1, Mathf.RoundToInt(w * aspect));
            var result = new Result { Width = w, Height = h, Aspect = aspect, Mask = new bool[w * h] };
            var px = Rasterise(list, index, w, h, aspect);
            if (!Seed(fill, w, h, out var seed)) return result;
            var target = px[seed];
            if (target == Pack(fill.color)) return result;

            // Flood fill, four-connected, over pixels exactly the colour under the tap.
            var mask = result.Mask;
            var stack = new Stack<int>();
            stack.Push(seed);
            mask[seed] = true;
            int minX = w, minY = h, maxX = -1, maxY = -1;
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                var x = i % w;
                var y = i / w;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
                if (x > 0) Visit(i - 1);
                if (x < w - 1) Visit(i + 1);
                if (y > 0) Visit(i - w);
                if (y < h - 1) Visit(i + w);
            }

            void Visit(int j)
            {
                if (mask[j] || px[j] != target) return;
                mask[j] = true;
                stack.Push(j);
            }

            var colour = (Color32)fill.color;
            colour.a = 255;
            var clear = new Color32(colour.r, colour.g, colour.b, 0);
            var pixels = new Color32[w * h];
            // Texture rows run from the bottom.
            for (var y = 0; y < h; y++)
            {
                var row = (h - 1 - y) * w;
                var src = y * w;
                for (var x = 0; x < w; x++) pixels[row + x] = mask[src + x] ? colour : clear;
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            result.Texture = tex;
            result.Area = Rect.MinMaxRect(minX / (float)w, minY / (float)w, (maxX + 1) / (float)w, (maxY + 1) / (float)w);
            return result;
        }

        static bool Seed(Stroke fill, int w, int h, out int seed)
        {
            seed = -1;
            if (fill.points == null || fill.points.Count == 0) return false;
            var x = Mathf.FloorToInt(fill.points[0].x * w);
            var y = Mathf.FloorToInt(fill.points[0].y * w);
            if (x < 0 || y < 0 || x >= w || y >= h) return false;
            seed = y * w + x;
            return true;
        }

        static int Pack(Color c)
        {
            var c32 = (Color32)c;
            return (c32.r << 24) | (c32.g << 16) | (c32.b << 8) | 0xFF;
        }

        /// <summary>The canvas as it looks before stroke <paramref name="upTo"/>, one packed colour per pixel.</summary>
        static int[] Rasterise(IReadOnlyList<Stroke> list, int upTo, int w, int h, float aspect)
        {
            var px = new int[w * h];
            for (var i = 0; i < px.Length; i++) px[i] = White;
            if (list == null) return px;
            for (var i = 0; i < upTo && i < list.Count; i++)
            {
                var s = list[i];
                if (s?.points == null || s.points.Count == 0) continue;
                var colour = Pack(s.color);
                if (s.tool == DrawTool.Fill)
                {
                    var f = For(list, i);
                    if (f?.Mask == null || f.Width != w || f.Height != h) continue;
                    for (var j = 0; j < px.Length; j++)
                        if (f.Mask[j]) px[j] = colour;
                    continue;
                }
                // A touch under the line's drawn half-width, so a fill tucks just under the line's soft edge.
                var r = Mathf.Max(0.75f, s.width * w * 0.5f - 0.5f);
                var a = s.points[0] * w;
                if (s.points.Count == 1) Capsule(px, w, h, a, a, r, colour);
                for (var k = 1; k < s.points.Count; k++)
                {
                    var b = s.points[k] * w;
                    Capsule(px, w, h, a, b, r, colour);
                    a = b;
                }
            }
            return px;
        }

        static void Capsule(int[] px, int w, int h, Vector2 a, Vector2 b, float r, int colour)
        {
            var x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - r));
            var x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + r));
            var y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - r));
            var y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + r));
            var ab = b - a;
            var len2 = ab.sqrMagnitude;
            var r2 = r * r;
            for (var y = y0; y <= y1; y++)
            {
                var row = y * w;
                for (var x = x0; x <= x1; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    var t = len2 > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0f;
                    if ((a + ab * t - p).sqrMagnitude <= r2) px[row + x] = colour;
                }
            }
        }
    }
}
