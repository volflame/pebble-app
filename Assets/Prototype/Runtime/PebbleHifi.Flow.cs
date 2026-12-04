using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Flow fixes from the hi-fi walkthrough: "done!" asks before the drawing goes back to the phone; the cairn waits
    /// for a tap before "added to your garden"; "see my garden" points out the pebble just added; and "done" on
    /// "link copied!" only closes the pop-up.
    /// </summary>
    public static partial class PebbleHifi
    {
        static void ApplyFlow(Dictionary<string, Board> boards)
        {
            // Finishing early asks first, on both devices, with the countdown paused; "keep drawing" picks it up again.
            var drawing = boards[PebbleNode.DrawingBoard];
            System.Action<IFlow> send = null;
            foreach (var name in new[] { "btn: done early", "btn: done!" })
            {
                var tap = drawing.Taps.Find(t => t.Name == name);
                if (tap == null)
                {
                    Debug.LogWarning($"[pebble] hi-fi: no tap '{name}' on {drawing.Key}.");
                    continue;
                }
                send ??= tap.Run;
                tap.Run = f =>
                {
                    f.StopTimer();
                    f.Set("done_ask", true);
                };
            }
            drawing.After(0f, f => f.Set("done_ask", false));
            var ask = new DoneAskDecorator(drawing.PhoneParts[0], drawing.SlateParts[0]);
            drawing.Decorate(ask);
            System.Action<IFlow> sendIt = f =>
            {
                f.Set("done_ask", false);
                send?.Invoke(f);
            };
            System.Action<IFlow> keepDrawing = f =>
            {
                f.Set("done_ask", false);
                f.ResumeTimer();
            };
            drawing.OnTap("btn: send it", drawing.PhoneParts[0], v => ask.Element(v, true), sendIt);
            drawing.OnTap("btn: keep drawing", drawing.PhoneParts[0], v => ask.Element(v, false), keepDrawing);
            drawing.OnTap("slate: send it", drawing.SlateParts[0], v => ask.Element(v, true), sendIt);
            drawing.OnTap("slate: keep drawing", drawing.SlateParts[0], v => ask.Element(v, false), keepDrawing);

            // The cairn waits: the stone lands, then a tap anywhere goes on to "added to your garden" (or "skipped").
            foreach (var (key, next) in new[] { ("10d-cairn--1--landed", "11-kept"), ("12d-cairn--1--landed", "12-skipped") })
            {
                var cairn = boards[key];
                cairn.NoAfter();
                cairn.OnTap("tap to continue", cairn.PhoneParts[0], f => f.Go(next, 0.3f));
                cairn.Decorate(new ContinueHintDecorator(cairn.PhoneParts[0]));
            }

            // Skipping: one smooth throw instead of Figma's eleven flipbook frames (12s-1..12s-11, a board each, which made
            // the phone stutter and both screens blink frame to frame). The tap goes straight to 12s-1, where the stone
            // skips across the lake and sinks; then the cairn.
            Replace(boards, "12s-tap-to-skip", "tap to skip", f => f.Go("12s-1", 0f));
            boards["12s-1"].After(TossDecorator.Seconds + 0.3f, f => f.Go("12c-cairn--today", 0.3f));
            boards["12s-1"].Decorate(new TossDecorator());

            // "see my garden" right after keeping a drawing points out its pebble, for that visit only: any way out of
            // the garden (its buttons, or opening a pebble) stops it.
            Before(boards, "11-kept", "btn: see my garden", f => f.Set("garden_highlight", true));
            foreach (var t in boards["13-my-garden"].Taps)
            {
                var run = t.Run;
                t.Run = f =>
                {
                    f.Set("garden_highlight", false);
                    run(f);
                };
            }

            // "link copied!": "done" closes the pop-up, back to the invite page under it.
            Replace(boards, "17s-link-copied", "btn: done", f => f.Go("17-invite", 0.2f));

            // "added to your garden": the pebble picked for this drawing instead of Figma's green blob.
            boards["11-kept"].Decorate(new KeptPebbleDecorator(new[] { 0, 0, 4, 0 }));
        }

        /// <summary>
        /// 11, "added to your garden": Figma's green blob gives way to the pebble picked on 05 for this drawing, at its
        /// pick-a-prompt size, centred and resting on the title like the blob did.
        /// </summary>
        sealed class KeptPebbleDecorator : IBoardDecorator
        {
            readonly int[] blob;

            public KeptPebbleDecorator(int[] blob) => this.blob = blob;

            public IEnumerable<int[]> Paths
            {
                get { yield return blob; }
            }

            public void Attach(BoardView v) => Refresh(v);

            public void Refresh(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(blob) is VisualElement box)) return;
                var chosen = Chosen(v.Node);
                var art = box.Q<VisualElement>("kept pebble");
                if (art != null && art.userData is int shown && shown == chosen) return;
                art?.RemoveFromHierarchy();
                box.style.unityBackgroundImageTintColor = Color.clear;
                box.style.overflow = Overflow.Visible;
                art = PebbleArt(chosen);
                if (art == null) return;
                art.name = "kept pebble";
                art.userData = chosen;
                var size = PickArtSize[chosen - 1];
                var s = art.style;
                s.width = size.x;
                s.height = size.y;
                s.left = Length.Percent(50f);
                s.top = StyleKeyword.Auto;
                s.bottom = 0f;
                s.translate = new Translate(Length.Percent(-50f), 0f);
                box.Add(art);
            }
        }

        /// <summary>
        /// 08: "all done?" over the drawing (phone and slate) while "done_ask" is set. Element(v, true/false) is its
        /// "send it" / "keep drawing" button.
        /// </summary>
        sealed class DoneAskDecorator : IBoardDecorator
        {
            readonly int[] phonePart, slatePart;

            sealed class State
            {
                public VisualElement Veil, Card, Send, Keep;
            }

            public DoneAskDecorator(int[] phonePart, int[] slatePart)
            {
                this.phonePart = phonePart;
                this.slatePart = slatePart;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return phonePart;
                    yield return slatePart;
                }
            }

            public VisualElement Element(BoardView v, bool send)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return null;
                return send ? st.Send : st.Keep;
            }

            public void Attach(BoardView v)
            {
                var part = v.IsPhone ? phonePart : slatePart;
                if (!(v.Get(part) is VisualElement host)) return;
                var k = v.IsPhone ? 1f : 1.4f;

                var veil = new VisualElement { name = "done veil" };
                var vs = veil.style;
                vs.position = Position.Absolute;
                vs.left = 0f;
                vs.top = 0f;
                vs.right = 0f;
                vs.bottom = 0f;
                vs.backgroundColor = new Color(InkColor.r, InkColor.g, InkColor.b, 0.45f);
                vs.alignItems = Align.Center;
                vs.justifyContent = Justify.Center;
                // Blocks the canvas while the question is up.
                veil.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                veil.RegisterCallback<ClickEvent>(e => e.StopPropagation());

                var card = new VisualElement { name = "done card" };
                var cs = card.style;
                cs.width = 346f * k;
                cs.paddingLeft = 24f * k;
                cs.paddingRight = 24f * k;
                cs.paddingTop = 28f * k;
                cs.paddingBottom = 22f * k;
                cs.backgroundColor = Color.white;
                cs.alignItems = Align.Stretch;
                SetBorder(cs, 0f, Color.white, 24f * k);

                var title = Text("all done?", 30f * k, true);
                var body = Text("your drawing goes to your phone. you'll decide there whether to keep it.", 16f * k, false);
                body.style.marginTop = 10f * k;
                body.style.marginBottom = 22f * k;
                var send = Pill("send it", Accent, Accent, k);
                var keep = Pill("keep drawing", Color.white, new Color32(0xCC, 0xCC, 0xCC, 0xFF), k);
                keep.style.marginTop = 12f * k;
                send.name = "done send";
                keep.name = "done keep";
                card.Add(title);
                card.Add(body);
                card.Add(send);
                card.Add(keep);
                veil.Add(card);
                host.Add(veil);
                v.Data[this] = new State { Veil = veil, Card = card, Send = send, Keep = keep };
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var open = v.Node.B("done_ask");
                st.Veil.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                if (open) st.Veil.BringToFront();
            }

            static Label Text(string text, float size, bool heading)
            {
                var l = new Label(text);
                l.style.fontSize = size;
                l.style.color = InkColor;
                l.style.whiteSpace = WhiteSpace.Normal;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                l.style.marginLeft = 0f;
                l.style.marginRight = 0f;
                l.style.paddingLeft = 0f;
                l.style.paddingRight = 0f;
                if (heading) Player?.SetHeadingFont(l);
                else Player?.SetUiFont(l);
                return l;
            }

            static VisualElement Pill(string text, Color fill, Color line, float k)
            {
                var b = new VisualElement();
                var s = b.style;
                s.height = 60f * k;
                s.justifyContent = Justify.Center;
                s.alignItems = Align.Center;
                s.backgroundColor = fill;
                SetBorder(s, 2f, line, 30f * k);
                var l = Text(text, 22f * k, true);
                b.Add(l);
                return b;
            }
        }

        /// <summary>A "tap to continue" pill under the page description, fading in once the stone has landed.</summary>
        sealed class ContinueHintDecorator : IBoardDecorator
        {
            const long DelayMs = 1500;
            readonly int[] part;

            public ContinueHintDecorator(int[] part) => this.part = part;

            public IEnumerable<int[]> Paths
            {
                get { yield return part; }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(part) is VisualElement host)) return;
                var row = new VisualElement { name = "continue hint", pickingMode = PickingMode.Ignore };
                var rs = row.style;
                rs.position = Position.Absolute;
                rs.left = 0f;
                rs.right = 0f;
                // Under the page's description, clear of the cairn and the count bubble at the bottom.
                rs.top = 200f;
                rs.alignItems = Align.Center;
                var pill = new Label("tap to continue") { pickingMode = PickingMode.Ignore };
                var ps = pill.style;
                ps.fontSize = 16f;
                ps.color = InkColor;
                ps.paddingLeft = 18f;
                ps.paddingRight = 18f;
                ps.paddingTop = 8f;
                ps.paddingBottom = 8f;
                ps.backgroundColor = new Color(1f, 1f, 1f, 0.92f);
                SetBorder(ps, 0f, Color.white, 18f);
                Player?.SetUiFont(pill);
                row.Add(pill);
                rs.opacity = 0f;
                rs.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
                rs.transitionDuration = new List<TimeValue> { new TimeValue(0.5f, TimeUnit.Second) };
                host.Add(row);
                row.schedule.Execute(() => row.style.opacity = 1f).ExecuteLater(DelayMs);
            }

            public void Refresh(BoardView v)
            {
            }
        }

        /// <summary>
        /// 12s-1, skipping a drawing: the stone from "tap to skip your pebble" skips across the lake in five hops that get
        /// shorter and further away, a ring spreading on the water at each touch, then sinks. Figma's frames give the
        /// touch points and the tops of the hops (centres and sizes, phone px); the stone moves on a parabola between
        /// them, so it never jumps frame to frame.
        /// </summary>
        sealed class TossDecorator : IBoardDecorator
        {
            static readonly int[] Stone = { 0, 0, 3 }, Pill = { 0, 0, 4 };
            // Touch, top, touch, top, ... sink: Figma's 12s-tap-to-skip, 12s-1 ... 12s-9 and the ripple on 12s-10.
            static readonly Vector2[] Centre =
            {
                new Vector2(201f, 700f), new Vector2(222f, 600f), new Vector2(238f, 636.5f), new Vector2(254f, 560f),
                new Vector2(266f, 590.5f), new Vector2(276f, 520f), new Vector2(284f, 545.5f), new Vector2(291f, 480.5f),
                new Vector2(297f, 498f), new Vector2(302f, 455.5f), new Vector2(304f, 468.5f)
            };
            static readonly Vector2[] Size =
            {
                new Vector2(130f, 74f), new Vector2(112f, 64f), new Vector2(100f, 57f), new Vector2(88f, 50f), new Vector2(76f, 43f),
                new Vector2(64f, 36f), new Vector2(54f, 31f), new Vector2(44f, 25f), new Vector2(36f, 20f), new Vector2(30f, 17f),
                new Vector2(26f, 15f)
            };
            static readonly float[] Hop = { 0.5f, 0.42f, 0.36f, 0.31f, 0.27f };
            const float Sink = 0.3f, Ring = 0.7f;

            public static float Seconds
            {
                get
                {
                    var t = Sink + Ring * 0.5f;
                    foreach (var h in Hop) t += h;
                    return t;
                }
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return Stone;
                    yield return Pill;
                }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(Stone) is VisualElement frame) || frame.hierarchy.parent == null) return;
                var root = frame.hierarchy.parent;
                // The stone as it sat on "tap to skip" (Figma's frames alternate stone pictures).
                var source = Screens != null ? Screens.Get("12s-tap-to-skip") : null;
                var stone = source == null ? null : Board.Resolve(source.Instantiate(), Stone);
                if (stone == null) return;
                stone.RemoveFromHierarchy();
                stone.name = "toss stone";
                SetPicking(stone, false);
                frame.style.display = DisplayStyle.None;
                root.Insert(root.IndexOf(frame) + 1, stone);
                if (v.Get(Pill) is VisualElement pill)
                {
                    pill.style.opacity = 1f;
                    pill.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
                    pill.style.transitionDuration = new List<TimeValue> { new TimeValue(0.25f, TimeUnit.Second) };
                    pill.schedule.Execute(() => pill.style.opacity = 0f).ExecuteLater(30);
                }

                var start = Time.realtimeSinceStartup;
                var rings = 0;
                void Put(Vector2 c, Vector2 size, float alpha)
                {
                    stone.style.left = c.x - size.x * 0.5f;
                    stone.style.top = c.y - size.y * 0.5f;
                    stone.style.width = size.x;
                    stone.style.height = size.y;
                    stone.style.opacity = alpha;
                }
                void Step()
                {
                    var t = Time.realtimeSinceStartup - start;
                    var at = 0f;
                    for (var h = 0; h < Hop.Length; h++)
                    {
                        if (t < at + Hop[h])
                        {
                            var u = (t - at) / Hop[h];
                            int a = 2 * h, top = a + 1, b = a + 2;
                            // A parabola through the touch, the top of the hop and the next touch.
                            var lift = (Centre[a] + Centre[b]) * 0.5f - Centre[top];
                            var c = Vector2.Lerp(Centre[a], Centre[b], u) - 4f * u * (1f - u) * lift;
                            var size = u < 0.5f ? Vector2.Lerp(Size[a], Size[top], u * 2f) : Vector2.Lerp(Size[top], Size[b], u * 2f - 1f);
                            Put(c, size, 1f);
                            return;
                        }
                        at += Hop[h];
                        // Each touch of the water (and the last one, where it sinks) leaves a ring.
                        if (rings <= h)
                        {
                            rings = h + 1;
                            Splash(root, Centre[2 * h + 2], Size[2 * h + 2], h == Hop.Length - 1);
                        }
                    }
                    var s = Mathf.Clamp01((t - at) / Sink);
                    var end = Centre[Centre.Length - 1];
                    Put(end + new Vector2(0f, 4f * s), Size[Size.Length - 1] * (1f - 0.35f * s), 1f - s);
                }
                Step();
                stone.schedule.Execute(Step).Every(16).Until(() => Time.realtimeSinceStartup - start > Seconds + 0.2f);
            }

            /// <summary>A flat ring spreading out and fading where the stone touched the water.</summary>
            static void Splash(VisualElement root, Vector2 c, Vector2 stone, bool last)
            {
                var ring = new VisualElement { name = "toss ring", pickingMode = PickingMode.Ignore };
                var r = ring.style;
                r.position = Position.Absolute;
                SetBorder(r, 2f, new Color(1f, 1f, 1f, 0.9f), 0f);
                ring.style.borderTopLeftRadius = Length.Percent(50f);
                ring.style.borderTopRightRadius = Length.Percent(50f);
                ring.style.borderBottomLeftRadius = Length.Percent(50f);
                ring.style.borderBottomRightRadius = Length.Percent(50f);
                root.Add(ring);
                var from = new Vector2(stone.x * 0.7f, stone.x * 0.22f);
                var to = new Vector2(stone.x * (last ? 3.2f : 2.2f), stone.x * (last ? 1.0f : 0.7f));
                var start = Time.realtimeSinceStartup;
                void Step()
                {
                    var t = Mathf.Clamp01((Time.realtimeSinceStartup - start) / Ring);
                    var e = 1f - (1f - t) * (1f - t);
                    var size = Vector2.Lerp(from, to, e);
                    r.left = c.x - size.x * 0.5f;
                    r.top = c.y + stone.y * 0.3f - size.y * 0.5f;
                    r.width = size.x;
                    r.height = size.y;
                    r.opacity = 0.9f * (1f - t);
                    if (t >= 1f) ring.RemoveFromHierarchy();
                }
                Step();
                ring.schedule.Execute(Step).Every(16).Until(() => ring.parent == null);
            }

            public void Refresh(BoardView v) { }
        }
    }
}
