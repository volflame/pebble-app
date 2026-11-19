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
            yield return Until(() => phone.Slates.Count == 1, 3f);
            Check(phone.Slates.Count == 1 && phone.Slates[0].Device == SystemInfo.deviceName,
                $"phone lists the slate by its device name ({(phone.Slates.Count > 0 ? phone.Slates[0].Device : "none")})");

            // A second iPad: listed too, and left on "not connected" once the phone pairs with the first.
            var others = new Dictionary<string, Board>();
            foreach (var b in phone.AllBoards) others[b.Key] = b;
            var second = new PebbleNode(others, PebbleNode.Kind.Client, "slate-b", "127.0.0.1") { IdOverride = "test-second-ipad", DeviceOverride = "second iPad" };
            var ticking = true;
            player.StartCoroutine(TickWhile(second, () => ticking));
            yield return Until(() => phone.Slates.Count == 2, 4f);
            Check(phone.Slates.Count == 2 && phone.Slates[1].Device == "second iPad", $"a second iPad shows up as a second slate ({phone.Slates.Count})");

            var savedDays = PlayerPrefs.GetString(PebbleNode.DaysKey, string.Empty);
            phone.Command("restart");
            phone.Command("day clear");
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
            yield return Wait(0.3f);
            Check(FindLabel(phone, l => l.text.StartsWith("second iPad ·")) != null && FindLabel(phone, l => l.text.StartsWith("2 slates nearby")) != null,
                "the connect screen shows a card per slate");
            Check(FindLabel(phone, l => l.text == DateTime.Now.ToString("h:mm") || l.text == DateTime.Now.AddMinutes(-1).ToString("h:mm")) != null,
                "the phone's status bar shows the real time, not Figma's 3:00");
            Tap(phone, "btn: slate card", Check);
            yield return Wait(0.4f);
            var card = FindLabel(phone, l => l.text.StartsWith(SystemInfo.deviceName + " ·"))?.parent?.parent;
            var blue = card != null && card.resolvedStyle.backgroundColor.b > 0.8f && card.resolvedStyle.backgroundColor.r < 0.6f;
            Check(phone.SelectedSlate == phone.Slates[0].Id && blue, "tapping a slate selects it and turns its card blue");
            yield return Shot("connect-selected");
            Tap(phone, "btn: pair with this slate", Check);
            yield return Until(() => slate.Board == "03-connected" && second.Board == "01-home--not-connected", 3f);
            Check(slate.Board == "03-connected" && slate.B("paired"), "pairing sets 'paired' on the slate");
            Check(second.Board == "01-home--not-connected" && !second.B("paired") && phone.PairedSlate == phone.Slates[0].Id,
                $"only the selected slate pairs; the other stays on 'not connected' ({second.Board})");
            ticking = false;
            second.Dispose();
            yield return Until(() => phone.Slates.Count == 1, 3f);
            yield return Shot("connected");

            Tap(phone, "btn: take me home", Check);
            yield return Wait(0.5f);
            Tap(phone, "tile: pick a prompt", Check);
            yield return Wait(0.5f);
            Tap(phone, "btn: pebble 3", Check);
            yield return Wait(0.8f);
            yield return Shot("nice-pick");
            Tap(phone, "btn: send to slate", Check);
            // The picked pebble flies up the phone's rainbow, then down the slate's, in one smooth motion.
            yield return Until(() => phone.Board == "06b-sending", 3f);
            var flightStart = Time.realtimeSinceStartup;
            yield return Wait(0.55f);
            yield return Shot("flight-phone");
            yield return Until(() => slate.Board == "06c-landed", 3f);
            yield return Wait(0.7f);
            yield return Shot("flight-slate");
            yield return Until(() => phone.Board == "07-prompt-on-slate" && slate.Board == phone.Board, 10f);
            var flight = Time.realtimeSinceStartup - flightStart;
            Check(slate.Board == "07-prompt-on-slate" && flight < 5f, $"the pebble's flight lands on 07 on both devices ({flight:0.0} s)");
            Check(PebbleHifi.Chosen(slate) == 3, "the slate knows which pebble was picked (pebble 3)");
            var button = slate.CurrentBoard.Taps.Find(t => t.Name == "btn: pebble");
            var shown = -1;
            var bv = slate.Views[0].Current;
            var holder = bv?.Get(button.Path);
            if (holder != null)
                for (var i = 0; i < holder.hierarchy.childCount; i++)
                    if (holder.hierarchy[i].resolvedStyle.display == DisplayStyle.Flex) shown = i;
            Check(shown == 2, $"the slate's prompt shows the picked pebble (variant {shown + 1})");
            yield return Shot("prompt-pebble");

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
            // Milestones: the first day's stone falls onto an empty cairn and the count becomes 1 as it lands.
            yield return Until(() => phone.Board == "10d-cairn--1--landed", 4f);
            yield return Wait(0.45f);
            yield return Shot("cairn-drop");
            yield return Wait(0.9f);
            Check(CairnStones(phone) == 1 && FindLabel(phone, l => l.text == "1") != null && FindLabel(phone, l => l.text == "day of drawing") != null,
                $"today's stone lands on the cairn and the count reads 1 day ({CairnStones(phone)} stones)");
            yield return Until(() => phone.Board == "11-kept" && slate.Board == phone.Board, 8f);
            Check(phone.Board == "11-kept" && slate.S("days") == "1", $"keep -> cairn -> kept, with the real day count on the slate too ({slate.S("days")})");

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
            yield return Wait(0.3f);
            // 30 s (3 min short) + 10 s + 20 s added = 6 minutes of drawing.
            Check(FindLabel(phone, l => l.text == "6 min · only you can see this") != null, $"the detail shows the time the drawing had ({phone.KeptMinutes} min)");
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

            // Slate settings: the timer choice is the real drawing length, and the slate line is live.
            phone.Command("jump 22-slate---timer");
            yield return Until(() => phone.Board == "22-slate---timer", 3f);
            Tap(phone, "btn: 5 min", Check);
            yield return Wait(0.4f);
            Check(Mathf.Abs(phone.TimerDuration() - 50f) < 0.5f && slate.B("timer5"), $"choosing 5 min makes drawings 5 min long (short: {phone.TimerDuration():0} s)");
            Check(FindLabel(phone, l => l.text.StartsWith("connected")) != null, "slate settings shows the paired slate as connected");
            yield return Shot("slate-settings");
            Tap(phone, "btn: 3 min", Check);
            yield return Wait(0.2f);

            // A long streak: 13 earlier days, then tomorrow's drawing. The cairn grows taller than the screen and scrolls.
            var streak = new List<string>();
            for (var d = 13; d >= 1; d--) streak.Add(DateTime.Now.AddDays(-d).ToString("yyyy-MM-dd"));
            streak.Add(DateTime.Now.ToString("yyyy-MM-dd"));
            PlayerPrefs.SetString(PebbleNode.DaysKey, string.Join(",", streak));
            phone.Command("day next");
            phone.RecordDrawingDay();
            phone.Command("jump 10d-cairn--1--landed");
            yield return Until(() => phone.Board == "10d-cairn--1--landed", 3f);
            yield return Wait(0.5f);
            yield return Shot("cairn-tall-drop");
            yield return Wait(1f);
            var scroll = FindCairn(phone);
            Check(CairnStones(phone) == 15 && scroll != null && scroll.contentContainer.layout.height > scroll.layout.height + 200f && scroll.scrollOffset.y > 0f,
                $"15 days make a cairn taller than the screen, scrolled to where today's stone lands ({CairnStones(phone)} stones)");
            Check(FindLabel(phone, l => l.text == "15") != null && FindLabel(phone, l => l.text.EndsWith("next milestone at 20")) != null, "the count and next milestone follow the stack");
            phone.Command("jump 15-cairn");
            yield return Until(() => phone.Board == "15-cairn", 3f);
            yield return Wait(0.6f);
            scroll = FindCairn(phone);
            Check(scroll != null && Mathf.Abs(scroll.scrollOffset.y - (scroll.contentContainer.layout.height - scroll.layout.height)) < 2f,
                "milestones opens at the bottom of the cairn and scrolls up");
            yield return Shot("cairn-tall");
            PlayerPrefs.SetString(PebbleNode.DaysKey, savedDays);
            PlayerPrefs.Save();
            phone.DayOffset = 0;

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

        /// <summary>Every visible label on the device: text, then x, y, width, height in Figma px.</summary>
        static string TextRects(PebbleDeviceView view)
        {
            var sb = new System.Text.StringBuilder();
            var screen = view.Screen.worldBound;
            var k = screen.width / view.Size.x;
            view.Current?.Layer.Query<TextElement>().ForEach(t =>
            {
                for (var p = (VisualElement)t; p != null; p = p.parent)
                    if (p.resolvedStyle.display == DisplayStyle.None) return;
                var r = t.worldBound;
                if (r.width < 1f || !screen.Overlaps(r)) return;
                sb.AppendLine($"{t.text.Replace("\n", " ").Replace("\t", " ")}\t{(r.x - screen.x) / k:0.0}\t{(r.y - screen.y) / k:0.0}\t{r.width / k:0.0}\t{r.height / k:0.0}");
            });
            return sb.ToString();
        }

        public const int TapAuditFlag = 2;
        public const int SnapshotFlag = 3;

        /// <summary>
        /// Pebble > Snapshot Screens: every board (paired) rendered off-screen at 2x Figma size to Logs/snap/&lt;key&gt;[-phone|-slate].png,
        /// for comparing with Figma. Limit with Logs/snap-only.txt (comma-separated board keys).
        /// </summary>
        public static IEnumerator Snapshots(PebblePrototypePlayer player)
        {
            var node = player.Nodes[0];
            node.HoldAfter = true;
            var only = System.IO.File.Exists("Logs/snap-only.txt") ? System.IO.File.ReadAllText("Logs/snap-only.txt").Trim() : string.Empty;
            var boards = new List<Board>(node.AllBoards);
            boards.RemoveAll(b => only.Length > 0 && Array.IndexOf(only.Split(','), b.Key) < 0);
            boards.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            System.IO.Directory.CreateDirectory("Logs/snap");

            // Render the panel into a texture: the Game view is usually far smaller than the device screens.
            var panel = player.GetComponent<UIDocument>().panelSettings;
            var size = player.Role == PebbleRole.Phone ? Board.PhoneSize * 2f
                : player.Role == PebbleRole.Slate ? Board.SlateSize * 2f
                : new Vector2(3520f, 2080f);
            var rt = new RenderTexture((int)size.x, (int)size.y, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            var clear = panel.clearColor;
            panel.clearColor = true;
            panel.targetTexture = rt;
            var suffix = player.Role == PebbleRole.Phone ? "-phone" : player.Role == PebbleRole.Slate ? "-slate" : string.Empty;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            try
            {
                foreach (var board in boards)
                {
                    node.Vars["paired"] = true;
                    node.Navigate(board.Key, 0f);
                    yield return Wait(0.35f);
                    yield return new WaitForEndOfFrame();
                    var previous = RenderTexture.active;
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = previous;
                    System.IO.File.WriteAllBytes($"Logs/snap/{board.Key}{suffix}.png", tex.EncodeToPNG());
                    if (suffix.Length > 0) System.IO.File.WriteAllText($"Logs/snap/{board.Key}{suffix}.txt", TextRects(node.Views[0]));
                }
            }
            finally
            {
                panel.targetTexture = null;
                panel.clearColor = clear;
                rt.Release();
                UnityEngine.Object.Destroy(tex);
            }
            Debug.Log($"[pebble] snapshots done: {boards.Count} screens in Logs/snap");
            node.HoldAfter = false;
            node.Restart();
            PlayerPrefs.SetInt(PebblePrototypePlayer.RoleKeyName, PlayerPrefs.GetInt(PreviousRoleKey, 0));
            PlayerPrefs.Save();
#if UNITY_EDITOR
            yield return Wait(0.5f);
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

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

        static ScrollView FindCairn(PebbleNode node)
        {
            foreach (var v in node.Views)
            {
                var s = v.Current?.Layer.Q<ScrollView>("cairn");
                if (s != null) return s;
            }
            return null;
        }

        static int CairnStones(PebbleNode node) => FindCairn(node)?.contentContainer[0].childCount ?? -1;

        static IEnumerator TickWhile(PebbleNode node, Func<bool> keep)
        {
            while (keep())
            {
                node.Tick(Time.unscaledDeltaTime, Time.realtimeSinceStartup);
                yield return null;
            }
        }

        static Label FindLabel(PebbleNode node, Func<Label, bool> match)
        {
            foreach (var v in node.Views)
            {
                Label found = null;
                v.Current?.Layer.Query<Label>().ForEach(l =>
                {
                    if (found != null || !match(l)) return;
                    for (var p = (VisualElement)l; p != null; p = p.parent)
                        if (p.resolvedStyle.display == DisplayStyle.None) return;
                    found = l;
                });
                if (found != null) return found;
            }
            return null;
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
