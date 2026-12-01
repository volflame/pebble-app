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
    }
}
