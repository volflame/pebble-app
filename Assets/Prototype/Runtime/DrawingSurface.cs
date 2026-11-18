using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Vector drawing surface. Interactive on the slate (finger or Pencil); read-only on the phone, where it
    /// fits the drawing's bounds into whatever box it sits in.
    /// </summary>
    public sealed class DrawingSurface : VisualElement
    {
        public Func<IReadOnlyList<Stroke>> Strokes;
        public Action<Stroke> Finished;
        public Color Ink = new Color32(0x2B, 0x2A, 0x28, 0xFF);
        /// <summary>Line width as a fraction of the canvas width.</summary>
        public float Width = 0.0075f;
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
            // Strokes are not taps: keep them from reaching the hotspot "miss" flash.
            RegisterCallback<ClickEvent>(e => e.StopPropagation());
        }

        Vector2 ToCanvas(Vector3 local)
        {
            var w = Mathf.Max(1f, contentRect.width);
            return new Vector2(local.x / w, local.y / w);
        }

        void OnDown(PointerDownEvent e)
        {
            if (pointer != PointerId.invalidPointerId) return;
            pointer = e.pointerId;
            this.CapturePointer(pointer);
            live = new Stroke { id = Guid.NewGuid().ToString("N").Substring(0, 12), color = Ink, width = Width };
            live.points.Add(ToCanvas(e.localPosition));
            MarkDirtyRepaint();
            e.StopPropagation();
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
                foreach (var s in list) Draw(p, s, scale, offset);
            if (live != null) Draw(p, live, scale, offset);
        }

        static void Draw(Painter2D p, Stroke s, float scale, Vector2 offset)
        {
            if (s == null || s.points == null || s.points.Count == 0) return;
            p.strokeColor = s.color;
            p.lineWidth = Mathf.Clamp(s.width * scale, 1.5f, 40f);
            p.BeginPath();
            var first = s.points[0] * scale + offset;
            p.MoveTo(first);
            if (s.points.Count == 1) p.LineTo(first + new Vector2(0.1f, 0f));
            for (var i = 1; i < s.points.Count; i++) p.LineTo(s.points[i] * scale + offset);
            p.Stroke();
        }

        static bool Bounds(IReadOnlyList<Stroke> list, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            var any = false;
            if (list == null) return false;
            foreach (var s in list)
            {
                if (s?.points == null) continue;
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
}
