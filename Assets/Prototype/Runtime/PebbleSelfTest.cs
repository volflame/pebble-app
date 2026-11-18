#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// End-to-end sync test (Pebble > Run Sync Self-Test). Runs the phone and the slate as two nodes talking over
    /// localhost, walks the main task through the slate's link, draws, undoes, ends and extends the timer, and
    /// logs "[pebble] selftest ok/FAIL" lines plus screenshots in Logs/.
    /// </summary>
    public static class PebbleSelfTest
    {
        public const string FlagKey = "pebble.selftest";
        public const string PreviousRoleKey = "pebble.selftest.prevrole";

        public static IEnumerator Run(PebblePrototypePlayer player)
        {
            var failures = new List<string>();
            void Check(bool ok, string what)
            {
                Debug.Log($"[pebble] selftest {(ok ? "ok  " : "FAIL")} {what}");
                if (!ok) failures.Add(what);
            }

            if (player.Nodes.Count < 2)
            {
                Check(false, "needs the networked sync-test role");
                yield break;
            }
            var phone = player.Nodes[0];
            var slate = player.Nodes[1];

            for (var t = 0f; t < 6f && !slate.Connected; t += Time.unscaledDeltaTime) yield return null;
            Check(slate.Connected && phone.Connected, "slate connects to the phone over TCP");

            phone.Command("restart");
            phone.Command("set short_timers true");
            yield return Wait(0.6f);
            Check(slate.Board == "00-loading" && slate.B("short_timers"), "restart and variables reach the slate");

            // The slate's taps go to the phone, which owns the flow.
            Tap(slate, "tap anywhere", Check);
            yield return Until(() => phone.Board == "01-home--not-connected" && slate.Board == phone.Board, 3f);
            Check(phone.Board == "01-home--not-connected" && slate.Board == phone.Board, "slate tap navigates both devices (00 -> 01)");

            Tap(phone, "tile: pick a prompt", Check);
            yield return Wait(0.5f);
            Tap(phone, "btn: connect slate", Check);
            yield return Wait(0.5f);
            Tap(phone, "btn: slate card", Check);
            yield return Wait(0.3f);
            Tap(phone, "btn: pair with this slate", Check);
            yield return Until(() => slate.Board == "03-connected", 3f);
            Check(slate.Board == "03-connected" && slate.B("paired"), "pairing sets 'paired' on the slate");
            yield return Shot("connected");

            Tap(phone, "btn: take me home", Check);
            yield return Wait(0.5f);
            Tap(phone, "tile: pick a prompt", Check);
            yield return Wait(0.5f);
            Tap(phone, "btn: pebble 1", Check);
            yield return Wait(0.8f);
            Tap(phone, "btn: send to slate", Check);
            yield return Until(() => phone.Board == "07-prompt-on-slate" && slate.Board == phone.Board, 10f);
            Check(slate.Board == "07-prompt-on-slate", "send-to-slate animation chain lands on 07 on both devices");

            Tap(slate, "btn: pebble", Check);
            yield return Until(() => phone.Board == PebbleNode.DrawingBoard && slate.TimerOn, 3f);
            Check(phone.Board == PebbleNode.DrawingBoard && slate.Board == PebbleNode.DrawingBoard, "slate pebble tap starts drawing (08)");
            Check(phone.TimerOn && Mathf.Abs(phone.TimerTotal - 30f) < 0.5f, $"short 3-min timer runs for 30 s (total {phone.TimerTotal:0.0})");
            Check(slate.TimerOn && Mathf.Abs(slate.TimerLeft - phone.TimerLeft) < 1.5f, "slate shows the phone's countdown");

            foreach (var s in Smiley()) slate.AddStroke(s);
            yield return Wait(0.5f);
            Check(phone.Strokes.Count == 4, $"4 slate strokes reach the phone (phone has {phone.Strokes.Count})");
            slate.Undo();
            yield return Wait(0.5f);
            Check(phone.Strokes.Count == 3 && slate.Strokes.Count == 3, "undo on the slate removes the stroke on both");
            slate.AddStroke(Smiley()[3]);
            yield return Wait(0.5f);
            Check(phone.Strokes.Count == 4, "redrawn stroke arrives");

            // Real input path: a pointer drag on the slate canvas becomes a stroke on the phone.
            var canvas = FindCanvas(slate);
            Check(canvas != null, "slate shows a live canvas on 08");
            if (canvas != null)
            {
                var r = canvas.worldBound;
                var drag = new List<Vector2>();
                for (var i = 0; i <= 12; i++)
                    drag.Add(new Vector2(r.xMin + r.width * (0.15f + 0.05f * i), r.yMin + r.height * (0.8f + 0.05f * Mathf.Sin(i))));
                Pointer(canvas, EventType.MouseDown, drag[0]);
                for (var i = 1; i < drag.Count; i++) Pointer(canvas, EventType.MouseDrag, drag[i]);
                Pointer(canvas, EventType.MouseUp, drag[drag.Count - 1]);
                yield return Wait(0.5f);
                Check(phone.Strokes.Count == 5 && phone.Strokes[4].points.Count >= 10,
                    $"a drag on the slate canvas becomes a stroke on the phone ({phone.Strokes.Count} strokes)");
            }
            yield return Shot("drawing");

            slate.Command("timer end");
            yield return Until(() => phone.Board == PebbleNode.TimesUpBoard && slate.Board == phone.Board, 3f);
            Check(slate.Board == PebbleNode.TimesUpBoard, "timer running out moves both to 09 time's up");

            Tap(slate, "btn: +1 min", Check);
            yield return Until(() => phone.Board == PebbleNode.DrawingBoard && slate.Board == phone.Board, 3f);
            Check(slate.Board == PebbleNode.DrawingBoard && phone.TimerOn && phone.TimerLeft > 8f && phone.TimerLeft <= 10.5f,
                $"+1 min (short = 10 s) returns to drawing with time added ({phone.TimerLeft:0.0} s left)");
            Check(phone.Strokes.Count == 5, "drawing survives the time extension");
            var before = phone.TimerLeft;
            Tap(phone, "btn: + 2 min", Check);
            yield return Wait(0.2f);
            Check(phone.TimerLeft > before + 15f, $"phone '+ 2 min' adds time while drawing ({before:0.0} -> {phone.TimerLeft:0.0} s)");

            Tap(slate, "btn: done!", Check);
            yield return Until(() => phone.Board == "10-keep-or-toss" && slate.Board == phone.Board, 10f);
            Check(phone.Board == "10-keep-or-toss" && !phone.TimerOn, "done -> send-back chain -> keep or toss, timer stopped");
            yield return Wait(0.6f);
            yield return Shot("keep-or-toss");

            Tap(phone, "btn: keep", Check);
            yield return Until(() => phone.Board == "11-kept" && slate.Board == phone.Board, 8f);
            Check(phone.Board == "11-kept" && slate.S("days") == "3", "keep -> cairn (+1 day reaches the slate) -> kept");

            // My garden: the kept drawing is a pebble that takes a real (hit-tested) tap, like the Figma pebbles.
            Tap(phone, "btn: see my garden", Check);
            yield return Until(() => phone.Board == "13-my-garden", 3f);
            yield return Wait(0.5f);
            Check(phone.B("kept") && phone.KeptStrokes.Count == 5, $"keep puts the drawing in my garden ({phone.KeptStrokes.Count} strokes)");
            var reach = Reach(phone, "pebble: today");
            Check(reach == "ok", $"today's pebble shows in the garden and can be tapped ({reach})");
            reach = Reach(phone, "btn: pebble 1") + " / " + Reach(phone, "btn: pebble 2");
            Check(reach == "ok / ok", $"the Figma garden pebbles can be tapped ({reach})");
            yield return Shot("garden");
            Tap(phone, "pebble: today", Check);
            yield return Until(() => phone.Board == "14-drawing-detail", 3f);
            Check(phone.Board == "14-drawing-detail", "tapping today's pebble opens the drawing (14)");
            yield return Wait(0.5f);
            yield return Shot("detail");
            phone.Command("jump 13c-my-garden--pooled");
            yield return Until(() => phone.Board == "13c-my-garden--pooled", 3f);
            yield return Wait(0.5f);
            reach = Reach(phone, "thumb: today");
            Check(reach == "ok", $"the pooled view has a 'today' card for it ({reach})");
            yield return Shot("pooled");
            Tap(phone, "thumb: today", Check);
            yield return Until(() => phone.Board == "14-drawing-detail", 3f);
            Tap(phone, "btn: toss it", Check);
            yield return Until(() => phone.Board == "14x-toss---today", 3f);
            Tap(phone, "btn: confirm toss", Check);
            yield return Wait(0.5f);
            Check(!phone.B("kept") && phone.KeptStrokes.Count == 0, "tossing it takes it out of the garden");

            // Lose the connection: the slate keeps going alone, then takes the phone's state back.
            slate.Net.Dispose();
            yield return Wait(0.5f);
            Check(!slate.Connected && slate.IsAuthority, "slate runs on its own when the phone drops");
            slate.Reconnect();
            phone.Command("jump 13-my-garden");
            yield return Until(() => slate.Connected && slate.Board == "13-my-garden", 6f);
            Check(slate.Connected && slate.Board == "13-my-garden", "slate reconnects and follows the phone again");
            yield return Wait(0.4f);
            reach = Reach(phone, "pebble: today");
            Check(reach == "hidden", $"the tossed drawing is gone from the garden ({reach})");

            // Full-screen layouts the devices use, and the wizard panel.
            PlayerPrefs.SetInt(PebblePrototypePlayer.RoleKeyName, (int)PebbleRole.Phone);
            player.Rebuild();
            yield return Wait(1.2f);
            yield return Shot("device-phone");
            PlayerPrefs.SetInt(PebblePrototypePlayer.RoleKeyName, (int)PebbleRole.Slate);
            player.Rebuild();
            yield return Wait(1.2f);
            Check(player.Nodes.Count == 1 && !player.Nodes[0].Connected && player.Nodes[0].Board == "00-loading", "slate alone starts by itself while no phone is around");
            yield return Shot("device-slate");
            player.OpenWizard(player.Nodes[0], player.Nodes[0].Views[0].Screen);
            yield return Wait(0.6f);
            yield return Shot("wizard-slate");

            Debug.Log(failures.Count == 0
                ? "[pebble] selftest PASSED"
                : $"[pebble] selftest FAILED ({failures.Count}): {string.Join("; ", failures)}");
            PlayerPrefs.SetInt(PebblePrototypePlayer.RoleKeyName, PlayerPrefs.GetInt(PreviousRoleKey, 0));
            PlayerPrefs.Save();
#if UNITY_EDITOR
            yield return Wait(0.5f);
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        public const int TapAuditFlag = 2;

        /// <summary>
        /// Pebble > Run Tap Audit: shows every board on both devices and hit-tests every Figma tap the way a finger
        /// would (panel.Pick over a grid inside the hotspot), with 'paired' off and on. Runs once with Unity's
        /// default picking and once with Figma-style picking, and logs "[pebble] audit ..." lines.
        /// </summary>
        public static IEnumerator TapAudit(PebblePrototypePlayer player)
        {
            var node = player.Nodes[0];
            node.HoldAfter = true;
            var boards = new List<Board>(node.AllBoards);
            boards.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            var summary = new List<string>();
            foreach (var figma in new[] { false, true })
            {
                PebbleDeviceView.FigmaPicking = figma;
                var status = new SortedDictionary<string, string>();
                foreach (var paired in new[] { false, true })
                {
                    foreach (var board in boards)
                    {
                        node.Vars["paired"] = paired;
                        node.Vars["kept"] = paired;
                        node.Navigate(board.Key, 0f);
                        yield return null;
                        yield return null;
                        yield return null;
                        foreach (var view in node.Views)
                        {
                            var bv = view.Current;
                            if (bv == null || bv.Board != board) continue;
                            foreach (var tap in board.Taps)
                            {
                                if (!bv.IsMine(tap.Path)) continue;
                                var key = $"{board.Key} / {tap.Name} ({(view.IsPhone ? "phone" : "slate")})";
                                var result = Probe(view, bv, tap);
                                if (result.StartsWith("BLOCKED")) result += $" (paired={paired.ToString().ToLowerInvariant()})";
                                if (!status.TryGetValue(key, out var prev) || Rank(result) > Rank(prev)) status[key] = result;
                            }
                        }
                    }
                }
                int ok = 0, blocked = 0, hidden = 0, missing = 0;
                foreach (var kv in status)
                {
                    if (kv.Value == "ok") { ok++; continue; }
                    if (kv.Value.StartsWith("BLOCKED")) blocked++;
                    else if (kv.Value == "hidden") hidden++;
                    else missing++;
                    Debug.Log($"[pebble] audit {(figma ? "figma" : "unity")} {kv.Key}: {kv.Value}");
                }
                var line = $"{(figma ? "figma-style" : "unity default")} picking: {status.Count} taps, {ok} ok, {blocked} blocked, {hidden} never visible, {missing} missing";
                Debug.Log("[pebble] audit " + line);
                summary.Add(line);
            }

            PebbleDeviceView.FigmaPicking = true;
            node.HoldAfter = false;
            node.Restart();
            Debug.Log("[pebble] audit done | " + string.Join(" | ", summary));
            PlayerPrefs.SetInt(PebblePrototypePlayer.RoleKeyName, PlayerPrefs.GetInt(PreviousRoleKey, 0));
            PlayerPrefs.Save();
#if UNITY_EDITOR
            yield return Wait(0.5f);
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        static int Rank(string result) =>
            result.StartsWith("BLOCKED") ? 3 : result == "ok" ? 2 : result == "hidden" ? 1 : 0;

        /// <summary>Hit-tests a tap like a finger: "ok", "BLOCKED by ...", "hidden" or "missing".</summary>
        static string Probe(PebbleDeviceView view, BoardView bv, Tap tap)
        {
            var e = bv.Resolve(tap);
            if (e == null) return "missing";
            for (var p = e; p != null && p != bv.Layer; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden) return "hidden";

            // Area of the hotspot including its children (an imported instance can itself be 0x0), clipped to the screen.
            var area = e.worldBound;
            var any = area.width >= 1f && area.height >= 1f;
            e.Query<VisualElement>().ForEach(c =>
            {
                var w = c.worldBound;
                if (w.width < 1f || w.height < 1f) return;
                area = any ? Rect.MinMaxRect(Mathf.Min(area.xMin, w.xMin), Mathf.Min(area.yMin, w.yMin), Mathf.Max(area.xMax, w.xMax), Mathf.Max(area.yMax, w.yMax)) : w;
                any = true;
            });
            var screen = view.Screen.worldBound;
            var r = Rect.MinMaxRect(Mathf.Max(area.xMin, screen.xMin), Mathf.Max(area.yMin, screen.yMin), Mathf.Min(area.xMax, screen.xMax), Mathf.Min(area.yMax, screen.yMax));
            if (!any || r.width < 1f || r.height < 1f) return "hidden";

            var hits = 0;
            VisualElement blocker = null;
            for (var gx = 0; gx < 5; gx++)
            for (var gy = 0; gy < 5; gy++)
            {
                var pt = new Vector2(r.xMin + r.width * (0.1f + 0.2f * gx), r.yMin + r.height * (0.1f + 0.2f * gy));
                var picked = view.Screen.panel.Pick(pt);
                if (picked != null && (picked == e || e.Contains(picked))) hits++;
                else if (blocker == null) blocker = picked;
            }
            return hits > 0 ? "ok" : "BLOCKED by " + Describe(blocker);
        }

        static string Reach(PebbleNode node, string tapName)
        {
            foreach (var v in node.Views)
            {
                var bv = v.Current;
                var tap = bv?.Board.Taps.Find(t => t.Name == tapName);
                if (tap == null || !bv.IsMine(tap.Path)) continue;
                return Probe(v, bv, tap);
            }
            return "missing";
        }

        static string Describe(VisualElement e)
        {
            if (e == null) return "nothing";
            var parts = new List<string>();
            for (var p = e; p != null && parts.Count < 3; p = p.parent)
                parts.Add(string.IsNullOrEmpty(p.name) ? p.GetType().Name : "'" + p.name + "'");
            return string.Join(" in ", parts);
        }

        static void Tap(PebbleNode node, string name, Action<bool, string> check)
        {
            var board = node.CurrentBoard;
            var index = board == null ? -1 : board.Taps.FindIndex(t => t.Name == name);
            if (index < 0)
            {
                check(false, $"tap '{name}' exists on {board?.Key}");
                return;
            }
            node.Tap(board.Key, index);
        }

        static DrawingSurface FindCanvas(PebbleNode node)
        {
            foreach (var v in node.Views)
            {
                var surface = v.Screen.Q<DrawingSurface>();
                if (surface != null) return surface;
            }
            return null;
        }

        static void Pointer(VisualElement target, EventType type, Vector2 position)
        {
            var e = new Event { type = type, mousePosition = position, button = 0, clickCount = 1 };
            EventBase evt;
            if (type == EventType.MouseDown) evt = PointerDownEvent.GetPooled(e);
            else if (type == EventType.MouseUp) evt = PointerUpEvent.GetPooled(e);
            else evt = PointerMoveEvent.GetPooled(e);
            using (evt)
            {
                evt.target = target;
                target.SendEvent(evt);
            }
        }

        static IEnumerator Wait(float seconds)
        {
            for (var t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }

        static IEnumerator Until(Func<bool> done, float timeout)
        {
            for (var t = 0f; t < timeout && !done(); t += Time.unscaledDeltaTime) yield return null;
        }

        static IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot($"Logs/selftest-{name}.png", 2);
            yield return Wait(0.3f);
        }

        static List<Stroke> Smiley()
        {
            var ink = new Color32(0x2B, 0x2A, 0x28, 0xFF);
            var coral = new Color32(0xFF, 0x8D, 0x73, 0xFF);
            var face = new Stroke { id = "test-face", color = ink, width = 0.008f };
            for (var i = 0; i <= 48; i++)
            {
                var a = i / 48f * Mathf.PI * 2f;
                face.points.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.14f, 0.3f + Mathf.Sin(a) * 0.14f));
            }
            var left = new Stroke { id = "test-eye-l", color = ink, width = 0.02f };
            left.points.Add(new Vector2(0.45f, 0.26f));
            var right = new Stroke { id = "test-eye-r", color = ink, width = 0.02f };
            right.points.Add(new Vector2(0.55f, 0.26f));
            var smile = new Stroke { id = "test-smile", color = coral, width = 0.012f };
            for (var i = 0; i <= 20; i++)
            {
                var a = Mathf.Lerp(0.15f, 0.85f, i / 20f) * Mathf.PI;
                smile.points.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.08f, 0.31f + Mathf.Sin(a) * 0.06f));
            }
            return new List<Stroke> { face, left, right, smile };
        }
    }
}
#endif
