using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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
            drawing.OnTap("btn: + 2 min", PebbleNodes.DrawPlusTwo, f =>
            {
                if (!f.B("extended")) f.AddTime(2f);
            });
            Before(boards, PebbleNode.DrawingBoard, "btn: done!", f => f.StopTimer());

            // A drawing gets one extension (+1 or +2 min, at time's up or from the phone while drawing). After that,
            // time's up only offers "done".
            var timesUp = boards[PebbleNode.TimesUpBoard];
            Extend(timesUp, "btn: + 1 min", 1f);
            Extend(timesUp, "btn: +1 min", 1f);
            Extend(timesUp, "btn: + 2 min", 2f);
            Extend(timesUp, "btn: +2 min", 2f);
            Before(boards, PebbleNode.TimesUpBoard, "btn: no, I'm done", f => f.StopTimer());
            timesUp.Decorate(new ExtensionDecorator(
                new[] { PathOf(timesUp, "btn: + 1 min"), PathOf(timesUp, "btn: + 2 min"), PathOf(timesUp, "btn: +1 min"), PathOf(timesUp, "btn: +2 min") },
                new[] { "want a little longer?", "would you like to extend your time?", "no, I'm done", "no" },
                new[] { "that was your extra time.", "that was your extra time. nice work!", "I'm done", "done" }));
            drawing.Decorate(new ExtensionDecorator(new[] { PebbleNodes.DrawPlusTwo }, new string[0], new string[0]));

            boards["10-keep-or-toss"].Decorate(new PreviewDecorator(PebbleNodes.KeepDrawing, false));
            boards["14-drawing-detail"].Decorate(new PreviewDecorator(PebbleNodes.DetailDrawing, true));
            boards["14x-toss---today"].Decorate(new PreviewDecorator(PebbleNodes.TossDrawing, true));

            // My garden starts empty. Each drawing kept is a pebble (one of Figma's two, picked at random) in a
            // repeating pattern that grows to the right and upwards and scrolls both ways. A pebble opens its drawing
            // (14) with the date and time it was drawn. The pooled view lists the same drawings, newest first.
            Before(boards, "10-keep-or-toss", "btn: keep", f => f.KeepDrawing());
            var garden = boards["13-my-garden"];
            garden.Decorate(new GardenDecorator(new[] { PathOf(garden, "btn: pebble 1"), PathOf(garden, "btn: pebble 2") },
                new[] { 0, 0, 0 }, new[] { 0, 0, 1 }, new[] { 0, 0, 8 }));
            var pooled = boards["13c-my-garden--pooled"];
            pooled.Decorate(new PooledDecorator(PathOf(pooled, "thumb: cat loaf")));

            // Tossing a pebble takes it out of the garden.
            Before(boards, "14x-toss---today", "btn: confirm toss", f => f.TossKeptDrawing());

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
            // Figma's pebble 2-4 variants on 07 are empty placeholders: the slate draws the picked pebble itself.
            boards["07-prompt-on-slate"].Decorate(new SlatePebbleDecorator(PathOf(boards["07-prompt-on-slate"], "btn: pebble")));
            // Figma showed the slate's prompt only when pebble 1 was picked; it shows for every pebble.
            Unbind(boards["07-prompt-on-slate"], "chosen1", new[] { 0, 0, 1, 1 });
            Unbind(boards[PebbleNode.DrawingBoard], "chosen1", new[] { 0, 1, 0, 0, 0 });
            Unbind(boards[PebbleNode.TimesUpBoard], "chosen1", new[] { 0, 1, 0, 0, 0 });

            // Home: "pick a prompt", the main thing to do, sits above the four tiles.
            foreach (var key in new[] { "04-home", "01-home--not-connected", "01b-connect-first" })
                boards[key].Decorate(new MoveFirstDecorator(new[] { 0, 0, 7 }, 2, "pick a prompt"));

            // The phone's real status bar replaces Figma's "3:00 ●●●" row.
            foreach (var b in boards.Values) b.Decorate(StatusBar);

            // Connect: the slates actually connected to this phone, the selected one in blue.
            var connect = boards["02-connect"];
            Replace(boards, "02-connect", "btn: slate card", f => f.SelectSlate(0));
            connect.Decorate(new SlateListDecorator(PathOf(connect, "btn: slate card")));
            // Slate settings (Figma 22): every slate the phone knows as a status row with a switch to use it, a
            // button to connect a new one, and the timer and toggles live whether or not a slate is paired. Figma's
            // 22b (no slate: everything greyed out) folds into it.
            var settings = boards["22-slate---timer"];
            int[] slateCard = { 0, 0, 5 }, timerTitle = { 0, 0, 7 }, settingsButton = { 0, 0, 15 };
            int[][] toggleRows = { new[] { 0, 0, 13, 0 }, new[] { 0, 0, 13, 1 }, new[] { 0, 0, 13, 2 } };
            string[] toggleVars = { "nudge_off", "quiet_hours_off", "prompt_on_phone" };
            string[] toggleNames = { "switch: daily nudge", "switch: quiet hours", "switch: prompt on phone" };
            var slateRows = new SlateSettingsDecorator(slateCard, timerTitle, settingsButton, toggleRows, toggleVars);
            settings.Decorate(slateRows);
            for (var i = 0; i < SlateSettingsDecorator.MaxRows; i++)
            {
                var row = i;
                settings.OnTap($"row: slate {i + 1}", slateCard, v => slateRows.RowElement(v, row), f => f.ToggleSlate(row));
            }
            settings.OnTap("btn: connect a new slate", settingsButton, f => f.Go("02-connect", 0.25f));
            for (var i = 0; i < toggleRows.Length; i++)
            {
                var key = toggleVars[i];
                settings.OnTap(toggleNames[i], toggleRows[i], f => f.Set(key, !f.B(key)));
            }
            foreach (var key in new[] { "01-home--not-connected", "01b-connect-first" })
                Replace(boards, key, "tile: slate & timer", f => f.Go("22-slate---timer", 0.25f));
            boards["22b-slate-settings--not-connected"].After(0f, f => f.Go("22-slate---timer", 0f));

            // A kept drawing's detail: the day it was drawn as the title, and the date, time of day and minutes it had.
            foreach (var key in new[] { "14-drawing-detail", "14x-toss---today" })
            {
                boards[key].Decorate(new LabelDecorator("today", (n, figma) => n.SelectedDrawing == null ? figma : DayName(n.SelectedDrawing.When, n.Now)));
                boards[key].Decorate(new LabelDecorator("3 min · only you", (n, figma) => n.SelectedDrawing == null ? figma : Caption(n.SelectedDrawing)));
            }

            // One drawing a day. Home's "pick a prompt" shows whether today's is waiting or done; once done, it does
            // nothing until tomorrow (the wizard's "pretend it's tomorrow" skips ahead).
            foreach (var key in new[] { "04-home", "01-home--not-connected", "01b-connect-first" })
                boards[key].Decorate(new TodayTileDecorator(new[] { 0, 0, 7, 2 }));
            foreach (var key in new[] { "04-home", "01-home--not-connected" })
                Unless(boards[key], "tile: pick a prompt", f => f.B("drawn_today"));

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

        /// <summary>Drops a Figma "visible when" binding.</summary>
        static void Unbind(Board board, string variable, int[] path)
        {
            var key = string.Join(",", path);
            if (board.VisibleIf.RemoveAll(kv => kv.Key == variable && string.Join(",", kv.Value) == key) == 0)
                Debug.LogWarning($"[pebble] hi-fi: {board.Key} has no '{variable}' binding on {key}.");
        }

        /// <summary>A copy of an imported label takes the font and text box the original was given at runtime.</summary>
        static void CopyText(TextElement from, TextElement to, bool height)
        {
            to.style.unityFontDefinition = from.style.unityFontDefinition;
            to.style.unityTextAlign = from.style.unityTextAlign;
            if (height) to.style.height = from.style.height;
        }

        /// <summary>A fresh copy of a layer from the board's UXML, out of its tree.</summary>
        static VisualElement CopyOf(BoardView v, int[] path)
        {
            var e = v.Source == null ? null : Board.Resolve(v.Source.Instantiate(), path);
            e?.RemoveFromHierarchy();
            return e;
        }

        static void Replace(Dictionary<string, Board> boards, string key, string tapName, Action<IFlow> run)
        {
            var tap = boards[key].Taps.Find(t => t.Name == tapName);
            if (tap == null) Debug.LogWarning($"[pebble] hi-fi: no tap '{tapName}' on {key}.");
            else tap.Run = run;
        }

        /// <summary>A Figma time's-up button that adds time, unless this drawing already had its extension.</summary>
        static void Extend(Board board, string tapName, float minutes)
        {
            var tap = board.Taps.Find(t => t.Name == tapName);
            if (tap == null)
            {
                Debug.LogWarning($"[pebble] hi-fi: no tap '{tapName}' on {board.Key}.");
                return;
            }
            var go = tap.Run;
            tap.Run = f =>
            {
                if (f.B("extended")) return;
                f.AddTime(minutes);
                go(f);
            };
        }

        /// <summary>A Figma tap that does nothing while <paramref name="blocked"/> holds.</summary>
        static void Unless(Board board, string tapName, Func<IFlow, bool> blocked)
        {
            var tap = board.Taps.Find(t => t.Name == tapName);
            if (tap == null)
            {
                Debug.LogWarning($"[pebble] hi-fi: no tap '{tapName}' on {board.Key}.");
                return;
            }
            var run = tap.Run;
            tap.Run = f =>
            {
                if (!blocked(f)) run(f);
            };
        }

        /// <summary>"today", "yesterday", a weekday this past week, else the date.</summary>
        public static string DayName(DateTime when, DateTime today)
        {
            var days = (today.Date - when.Date).Days;
            if (days <= 0) return "today";
            if (days == 1) return "yesterday";
            if (days < 7) return when.ToString("dddd", CultureInfo.InvariantCulture).ToLowerInvariant();
            return when.ToString("MMM d", CultureInfo.InvariantCulture).ToLowerInvariant();
        }

        /// <summary>A kept drawing's caption: date, time of day and minutes, e.g. "thu, nov 19 · 8:12 pm · 3 min".</summary>
        public static string Caption(PebbleNode.KeptDrawing d) =>
            d.When.ToString("ddd, MMM d · h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant() + $" · {d.minutes} min";

        static string ShortPrompt(string prompt) =>
            prompt != null && prompt.StartsWith("draw a ", StringComparison.Ordinal) ? prompt.Substring(7) : prompt;

        /// <summary>A little no-shake, for a tap that can't do anything right now.</summary>
        static void Shake(VisualElement e)
        {
            var start = Time.realtimeSinceStartup;
            e.schedule.Execute(() =>
            {
                var t = Time.realtimeSinceStartup - start;
                e.style.translate = new Translate(t >= 0.45f ? 0f : Mathf.Sin(t * 42f) * 8f * (1f - t / 0.45f), 0f);
            }).Every(16).Until(() => Time.realtimeSinceStartup - start > 0.5f);
            e.schedule.Execute(() => e.style.translate = new Translate(0f, 0f)).StartingIn(520);
        }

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
                    // The row is a child of the phone frame, or one level further in on screens built from a Figma
                    // component (08, 09, 10, ...).
                    VisualElement row = null;
                    Label clock = null;
                    root.Query<VisualElement>().ForEach(r =>
                    {
                        if (row != null) return;
                        Label c = null, d = null;
                        foreach (var k in r.Children())
                            if (k is Label l)
                            {
                                if (l.text == "3:00") c = l;
                                else if (l.text == "●●●") d = l;
                            }
                        if (c == null || d == null) return;
                        row = r;
                        clock = c;
                    });
                    if (row != null)
                    {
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

        /// <summary>
        /// Slate 07: the picked pebble on the "tap the pebble to start drawing" button, scaled to Figma's 260 px. Figma's
        /// variants for pebbles 2-4 there are empty placeholders, so picking them used to leave the button blank.
        /// </summary>
        sealed class SlatePebbleDecorator : IBoardDecorator
        {
            const float Box = 260f;
            // Figma px of the pick-a-prompt pebbles (PickArt); on 07 each is scaled to fit the 260 px button.
            static readonly Vector2[] ArtSize = { new Vector2(150f, 134f), new Vector2(98f, 150f), new Vector2(104f, 150f), new Vector2(150f, 108f) };
            readonly int[] button;

            sealed class State
            {
                public int Chosen;
                public VisualElement Art;
            }

            public SlatePebbleDecorator(int[] button) => this.button = button;

            public IEnumerable<int[]> Paths
            {
                get { yield return button; }
            }

            public void Attach(BoardView v) => Refresh(v);

            public void Refresh(BoardView v)
            {
                if (v.IsPhone || !(v.Get(button) is VisualElement b)) return;
                State st;
                if (v.Data.TryGetValue(this, out var o) && o is State found) st = found;
                else v.Data[this] = st = new State();
                var chosen = Chosen(v.Node);
                if (st.Art == null || st.Chosen != chosen)
                {
                    st.Art?.RemoveFromHierarchy();
                    st.Art = PebbleArt(chosen);
                    st.Chosen = chosen;
                    if (st.Art != null) b.Add(st.Art);
                }
                foreach (var c in b.Children()) c.style.display = c == st.Art ? DisplayStyle.Flex : DisplayStyle.None;
                if (st.Art == null) return;
                var size = ArtSize[chosen - 1];
                var k = Mathf.Min(Box / size.x, Box / size.y);
                st.Art.style.width = size.x * k;
                st.Art.style.height = size.y * k;
                st.Art.style.left = (Box - size.x * k) / 2f;
                st.Art.style.top = (Box - size.y * k) / 2f;
            }
        }

        /// <summary>Moves one child of a Figma column to the top; Figma's spacing follows the new order.</summary>
        sealed class MoveFirstDecorator : IBoardDecorator
        {
            readonly int[] box;
            readonly int index;
            readonly string label;

            public MoveFirstDecorator(int[] box, int index, string label)
            {
                this.box = box;
                this.index = index;
                this.label = label;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return box;
                    yield return Append(box, index);
                }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(box) is VisualElement b) || !(v.Get(Append(box, index)) is VisualElement item)) return;
                if (item.Q<Label>()?.text != label)
                {
                    Debug.LogWarning($"[pebble] hi-fi: {v.Board.Key} has no '{label}' at {string.Join(",", Append(box, index))}.");
                    return;
                }
                item.RemoveFromHierarchy();
                b.Insert(0, item);
            }

            public void Refresh(BoardView v) { }
        }

        /// <summary>
        /// Phone 22, slate settings. Every slate the phone knows (the paired one first, even when out of reach, then
        /// the other connected iPads) is a plain status row, not a button, with a switch to use it: one slate at a
        /// time, off unpairs. "Connect a new slate" pairs another; with none found it is the main button. Section
        /// titles are black, the timer and toggles stay live without a slate, and the toggles switch.
        /// </summary>
        sealed class SlateSettingsDecorator : IBoardDecorator
        {
            public const int MaxRows = 4;
            static readonly Color SwitchOff = new Color32(0xCC, 0xCC, 0xCC, 0xFF);
            readonly int[] card;
            readonly int[] timerTitle;
            readonly int[] button;
            readonly int[][] toggleRows;
            readonly string[] toggleVars;

            sealed class Row
            {
                public VisualElement Root, Icon, Switch;
                public Label Title, Status;
            }

            sealed class State
            {
                public readonly List<Row> Rows = new List<Row>();
                public Row Empty;
                public VisualElement Button;
                public Label ButtonLabel;
            }

            public SlateSettingsDecorator(int[] card, int[] timerTitle, int[] button, int[][] toggleRows, string[] toggleVars)
            {
                this.card = card;
                this.timerTitle = timerTitle;
                this.button = button;
                this.toggleRows = toggleRows;
                this.toggleVars = toggleVars;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return card;
                    yield return timerTitle;
                    yield return button;
                    foreach (var r in toggleRows) yield return Append(r, 1);
                }
            }

            /// <summary>Row <paramref name="i"/>'s tap target (rows past the slates known are hidden).</summary>
            public VisualElement RowElement(BoardView v, int i) =>
                v.Data.TryGetValue(this, out var o) && o is State st && i < st.Rows.Count ? st.Rows[i].Root : null;

            /// <summary>Variables named "..._off" are on by default (as Figma drew them).</summary>
            public static bool On(IFlow f, string variable) =>
                variable.EndsWith("_off", StringComparison.Ordinal) ? !f.B(variable) : f.B(variable);

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(card) is VisualElement model) || model.hierarchy.parent == null) return;
                var models = model.Query<Label>().ToList();
                if (models.Count < 2 || v.Source == null) return;
                var parent = model.hierarchy.parent;
                var at = parent.hierarchy.IndexOf(model);
                model.style.display = DisplayStyle.None;
                var st = new State();

                // A section title like "drawing timer"; both are black.
                if (v.Get(timerTitle) is Label timer)
                {
                    timer.style.color = InkColor;
                    if (CopyOf(v, timerTitle) is Label title)
                    {
                        CopyText(timer, title, true);
                        title.text = "your slates";
                        title.style.color = InkColor;
                        title.style.marginTop = 8f;
                        title.style.marginBottom = 4f;
                        SetPicking(title, false);
                        parent.hierarchy.Insert(at++, title);
                    }
                }
                st.Empty = MakeRow(v, models, false);
                if (st.Empty == null) return;
                parent.hierarchy.Insert(at++, st.Empty.Root);
                for (var i = 0; i < MaxRows; i++)
                {
                    var row = MakeRow(v, models, true);
                    st.Rows.Add(row);
                    parent.hierarchy.Insert(at++, row.Root);
                }
                st.Button = v.Get(button);
                st.ButtonLabel = st.Button?.Q<Label>();
                v.Data[this] = st;
                Refresh(v);
            }

            /// <summary>A settings-list row made from Figma's slate card: icon, name, status line and a switch.</summary>
            Row MakeRow(BoardView v, List<Label> models, bool withSwitch)
            {
                var root = CopyOf(v, card);
                if (root == null || root.hierarchy.childCount < 3) return null;
                var s = root.style;
                s.display = DisplayStyle.None;
                s.backgroundColor = Color.clear;
                SetBorder(s, 0f, Color.clear, 0f);
                s.borderBottomWidth = 1f;
                s.borderBottomColor = Color.white;
                s.paddingLeft = 0f;
                s.paddingRight = 0f;
                s.paddingTop = 14f;
                s.paddingBottom = 14f;
                var r = new Row { Root = root, Icon = root.hierarchy[0] };
                r.Icon.style.width = 48f;
                r.Icon.style.height = 35f;
                root.hierarchy[1].style.marginLeft = 14f;
                root.hierarchy[2].style.display = DisplayStyle.None; // Figma's blue check, which read as a button
                var labels = root.Query<Label>().ToList();
                r.Title = labels[0];
                r.Status = labels[1];
                CopyText(models[0], r.Title, true);
                CopyText(models[1], r.Status, false);
                foreach (var l in labels)
                {
                    l.style.alignSelf = Align.Stretch;
                    l.style.flexShrink = 1f;
                }
                r.Title.style.overflow = Overflow.Hidden;
                r.Title.style.textOverflow = TextOverflow.Ellipsis;
                r.Status.style.whiteSpace = WhiteSpace.Normal;
                r.Status.style.marginTop = 2f;
                if (withSwitch && CopyOf(v, Append(toggleRows[0], 1)) is VisualElement sw)
                {
                    sw.style.marginLeft = 12f;
                    root.Add(sw);
                    r.Switch = sw;
                }
                SetPicking(root, false);
                return r;
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var n = v.Node;
                var known = n.KnownSlates();
                st.Empty.Root.style.display = known.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                st.Empty.Title.text = "no slate found";
                st.Empty.Status.text = "open pebble on the iPad, on the same hotspot as this phone";
                st.Empty.Icon.style.opacity = 0.45f;
                for (var i = 0; i < st.Rows.Count; i++)
                {
                    var r = st.Rows[i];
                    var shown = i < known.Count;
                    r.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!shown) continue;
                    var slate = known[i];
                    var paired = slate.Id == n.PairedSlate;
                    var here = n.Slates.Exists(x => x.Id == slate.Id);
                    var battery = slate.Battery >= 0f ? $" · battery {Mathf.RoundToInt(slate.Battery * 100f)}%" : string.Empty;
                    r.Title.text = string.IsNullOrEmpty(slate.Device) ? "slate" : slate.Device;
                    r.Status.text = !here ? "not reachable · open pebble on the iPad" : (paired ? "in use" : "available") + battery;
                    r.Icon.style.opacity = here ? 1f : 0.45f;
                    SetSwitch(r.Switch, paired);
                }
                for (var i = 0; i < toggleRows.Length; i++)
                    SetSwitch(v.Get(Append(toggleRows[i], 1)), On(n, toggleVars[i]));
                if (st.ButtonLabel != null) st.ButtonLabel.text = known.Count == 0 ? "connect a slate" : "connect a new slate";
                if (st.Button != null) st.Button.style.backgroundColor = known.Count == 0 ? Accent : Color.white;
            }

            /// <summary>Figma's toggle: on is blue with the knob right, off is grey with it left.</summary>
            static void SetSwitch(VisualElement sw, bool on)
            {
                if (sw == null) return;
                sw.style.justifyContent = on ? Justify.FlexEnd : Justify.FlexStart;
                sw.style.backgroundColor = on ? Accent : SwitchOff;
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

        /// <summary>
        /// One extension per drawing: once a drawing has had its +1 or +2 min, the extend buttons go away and time's
        /// up offers only "done" (with its text to match).
        /// </summary>
        sealed class ExtensionDecorator : IBoardDecorator
        {
            readonly int[][] buttons;
            readonly string[] figma;
            readonly string[] after;

            public ExtensionDecorator(int[][] buttons, string[] figma, string[] after)
            {
                this.buttons = buttons;
                this.figma = figma;
                this.after = after;
            }

            public IEnumerable<int[]> Paths => buttons;

            public void Attach(BoardView v)
            {
                var found = new List<KeyValuePair<Label, int>>();
                foreach (var part in v.IsPhone ? v.Board.PhoneParts : v.Board.SlateParts)
                    v.Get(part)?.Query<Label>().ForEach(l =>
                    {
                        var i = Array.IndexOf(figma, l.text.Trim());
                        if (i >= 0) found.Add(new KeyValuePair<Label, int>(l, i));
                    });
                v.Data[this] = found;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                var extended = v.Node.B("extended");
                foreach (var b in buttons)
                    if (v.IsMine(b) && v.Get(b) is VisualElement e) e.style.display = extended ? DisplayStyle.None : DisplayStyle.Flex;
                if (v.Data.TryGetValue(this, out var o) && o is List<KeyValuePair<Label, int>> found)
                    foreach (var kv in found) kv.Key.text = extended ? after[kv.Value] : figma[kv.Value];
            }
        }

        /// <summary>
        /// Phone home: the "pick a prompt" tile says whether today's drawing is still waiting (a "ready" badge that
        /// breathes) or done (dimmed, "done for today", "see you tomorrow"); a tap on a done tile just shakes it.
        /// </summary>
        sealed class TodayTileDecorator : IBoardDecorator
        {
            static readonly string[] Footers = { "today's prompt is waiting", "connect your slate to start drawing" };
            const string DoneFooter = "you drew today. a new prompt opens tomorrow.";
            readonly int[] tile;

            sealed class State
            {
                public VisualElement Art;
                public Label Badge, Name, Footer;
                public string NameText, FooterText;
            }

            public TodayTileDecorator(int[] tile) => this.tile = tile;

            public IEnumerable<int[]> Paths
            {
                get { yield return tile; }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(tile) is VisualElement box) || box.childCount < 2) return;
                var st = new State { Art = box[0], Name = box.Q<Label>() };
                if (st.Name == null) return;
                st.NameText = st.Name.text;
                foreach (var part in v.Board.PhoneParts)
                    v.Get(part)?.Query<Label>().ForEach(l =>
                    {
                        if (st.Footer == null && Array.Exists(Footers, f => l.text.StartsWith(f, StringComparison.Ordinal))) st.Footer = l;
                    });
                st.FooterText = st.Footer?.text;

                var badge = new Label();
                CopyText(st.Name, badge, false);
                var s = badge.style;
                s.position = Position.Absolute;
                s.right = 12f;
                s.top = 12f;
                s.paddingLeft = 12f;
                s.paddingRight = 12f;
                s.paddingTop = 4f;
                s.paddingBottom = 4f;
                s.fontSize = 15f;
                s.unityTextAlign = TextAnchor.MiddleCenter;
                SetBorder(s, 2f, InkColor, 14f);
                SetPicking(badge, false);
                box.Add(badge);
                st.Badge = badge;
                // Not done yet: the badge breathes.
                var start = Time.realtimeSinceStartup;
                badge.schedule.Execute(() =>
                {
                    var k = v.Node.B("drawn_today") ? 1f : 1f + 0.06f * Mathf.Sin((Time.realtimeSinceStartup - start) * 4f);
                    badge.style.scale = new Scale(new Vector2(k, k));
                }).Every(33);
                box.RegisterCallback<ClickEvent>(_ =>
                {
                    if (v.Node.B("drawn_today")) Shake(box);
                });
                v.Data[this] = st;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var done = v.Node.B("drawn_today");
                st.Art.style.opacity = done ? 0.4f : 1f;
                st.Badge.text = done ? "done for today" : "ready";
                st.Badge.style.backgroundColor = done ? Color.white : Accent;
                st.Badge.style.color = done ? InkColor : Color.white;
                st.Name.text = done ? "see you tomorrow" : st.NameText;
                if (st.Footer != null) st.Footer.text = done ? DoneFooter : st.FooterText;
            }
        }

        /// <summary>
        /// Phone 13, my garden: empty at day 0, then one pebble per drawing kept, in a repeating pattern in raked sand.
        /// Per screen width, rows alternate two pebbles and one; the first screen fills bottom-up, then the garden
        /// grows to the right and upwards. It scrolls both ways (drag, or mouse-drag in the Editor) and opens at the
        /// bottom-left. A pebble (one of Figma's two, picked at random per drawing) opens its drawing.
        /// </summary>
        sealed class GardenDecorator : IBoardDecorator
        {
            // Figma px, measured from the garden's bottom-left.
            const float ScreenW = 402f, ScreenH = 874f, Bottom = 156f, RowStep = 125f, HeaderClear = 150f, PebbleScale = 0.86f;
            const int RowsPerScreen = 5;
            static readonly float[][] RowX = { new[] { 104f, 298f }, new[] { 201f } }; // pebble centres, even and odd rows
            static readonly Vector2[] Native = { new Vector2(140f, 79f), new Vector2(150f, 85f) };
            static readonly List<Vector3Int> Order = new List<Vector3Int>();
            static int shells;

            readonly int[][] designs;
            readonly int[][] hide;

            sealed class State
            {
                public ScrollView Scroll;
                public GardenGround Ground;
                public Label Hint;
                public string HintText, Sig;
                public bool Dragged;
            }

            public GardenDecorator(int[][] designs, params int[][] hide)
            {
                this.designs = designs;
                this.hide = hide;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    foreach (var d in designs) yield return d;
                    foreach (var h in hide) yield return h;
                }
            }

            /// <summary>
            /// Slot <paramref name="index"/> of the pattern: (screen column, row, place in row). Slots come in square
            /// "shells" of screens: the first screen, then the screens to its right and above, and so on, each filled
            /// bottom row first.
            /// </summary>
            public static Vector3Int Slot(int index)
            {
                while (Order.Count <= index)
                {
                    var s = shells++;
                    for (var r = 0; r < RowsPerScreen * (s + 1); r++)
                    for (var k = 0; k <= s; k++)
                    {
                        if (Mathf.Max(k, r / RowsPerScreen) != s) continue;
                        for (var i = 0; i < RowX[r % 2].Length; i++) Order.Add(new Vector3Int(k, r, i));
                    }
                }
                return Order[index];
            }

            /// <summary>A slot's pebble centre, from the garden's bottom-left.</summary>
            static Vector2 Centre(Vector3Int s) => new Vector2(s.x * ScreenW + RowX[s.y % 2][s.z], Bottom + RowStep * s.y);

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || v.Source == null || !(v.Get(hide[1]) is VisualElement backdrop) || backdrop.hierarchy.parent == null) return;
                foreach (var p in designs)
                    if (v.Get(p) is VisualElement e) e.style.display = DisplayStyle.None;
                foreach (var p in hide)
                    if (v.Get(p) is VisualElement e) e.style.display = DisplayStyle.None;
                var st = new State();
                st.Scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal)
                {
                    name = "garden",
                    touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped,
                    verticalScrollerVisibility = ScrollerVisibility.Hidden,
                    horizontalScrollerVisibility = ScrollerVisibility.Hidden
                };
                var s = st.Scroll.style;
                s.position = Position.Absolute;
                s.left = 0f;
                s.top = 0f;
                s.right = 0f;
                s.bottom = 0f;
                st.Ground = new GardenGround();
                st.Scroll.Add(st.Ground);
                // In place of Figma's backdrop: behind the header fade, title and buttons.
                var parent = backdrop.hierarchy.parent;
                parent.hierarchy.Insert(parent.hierarchy.IndexOf(backdrop) + 1, st.Scroll);
                foreach (var part in v.Board.PhoneParts)
                    v.Get(part)?.Query<Label>().ForEach(l =>
                    {
                        if (st.Hint == null && l.text.StartsWith("tap a pebble", StringComparison.Ordinal)) st.Hint = l;
                    });
                st.HintText = st.Hint?.text;
                MousePan(st);
                // Open at the bottom-left once the garden is laid out.
                EventCallback<GeometryChangedEvent> settle = null;
                settle = _ =>
                {
                    st.Scroll.UnregisterCallback(settle);
                    ToBottomLeft(st);
                };
                st.Scroll.RegisterCallback(settle);
                v.Data[this] = st;
                Refresh(v);
            }

            static void ToBottomLeft(State st) =>
                st.Scroll.schedule.Execute(() => st.Scroll.scrollOffset = new Vector2(0f, Mathf.Max(0f, st.Scroll.contentContainer.layout.height - st.Scroll.contentViewport.layout.height)));

            /// <summary>The Editor has no touch: a mouse drag pans the garden too (a drag that ends on a pebble doesn't open it).</summary>
            static void MousePan(State st)
            {
                var down = false;
                Vector2 start = default, from = default;
                var scroll = st.Scroll;
                scroll.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.pointerType != UnityEngine.UIElements.PointerType.mouse || e.button != 0) return;
                    down = true;
                    st.Dragged = false;
                    start = e.position;
                    from = scroll.scrollOffset;
                }, TrickleDown.TrickleDown);
                scroll.RegisterCallback<PointerMoveEvent>(e =>
                {
                    if (!down) return;
                    var d = (Vector2)e.position - start;
                    if (!st.Dragged && d.magnitude < 6f) return;
                    if (!st.Dragged)
                    {
                        st.Dragged = true;
                        scroll.CapturePointer(e.pointerId);
                    }
                    scroll.scrollOffset = from - d;
                }, TrickleDown.TrickleDown);
                scroll.RegisterCallback<PointerUpEvent>(e =>
                {
                    if (!down) return;
                    down = false;
                    if (scroll.HasPointerCapture(e.pointerId)) scroll.ReleasePointer(e.pointerId);
                    scroll.schedule.Execute(() => st.Dragged = false);
                }, TrickleDown.TrickleDown);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var garden = v.Node.Garden;
                if (st.Hint != null) st.Hint.text = garden.Count == 0 ? "keep a drawing to plant one" : st.HintText;
                var sig = new StringBuilder();
                foreach (var d in garden) sig.Append(d.id).Append(':').Append(d.slot).Append(',');
                if (sig.ToString() == st.Sig) return;
                var first = st.Sig == null;
                st.Sig = sig.ToString();

                st.Ground.Clear();
                st.Ground.Stones.Clear();
                var maxColumn = 0;
                var top = 0f;
                foreach (var d in garden)
                {
                    var slot = Slot(d.slot);
                    maxColumn = Mathf.Max(maxColumn, slot.x);
                    top = Mathf.Max(top, Centre(slot).y + Native[d.design & 1].y * PebbleScale * 0.5f);
                }
                var width = ScreenW * (maxColumn + 1);
                var height = Mathf.Max(ScreenH, top + HeaderClear);
                st.Ground.style.width = width;
                st.Ground.style.height = height;
                foreach (var d in garden)
                {
                    var pebble = CopyOf(v, designs[d.design & 1]);
                    if (pebble == null) continue;
                    var size = Native[d.design & 1] * PebbleScale;
                    var c = Centre(Slot(d.slot));
                    var r = new Rect(c.x - size.x * 0.5f, height - c.y - size.y * 0.5f, size.x, size.y);
                    var ps = pebble.style;
                    ps.display = DisplayStyle.Flex;
                    ps.position = Position.Absolute;
                    ps.left = r.x;
                    ps.top = r.y;
                    ps.width = r.width;
                    ps.height = r.height;
                    if (d.flip) ps.scale = new Scale(new Vector2(-1f, 1f));
                    pebble.name = "pebble: " + d.id;
                    SetPicking(pebble, true);
                    var id = d.id;
                    pebble.RegisterCallback<ClickEvent>(e =>
                    {
                        e.StopPropagation();
                        if (!st.Dragged) v.Node.OpenDrawing(id);
                    });
                    st.Ground.Add(pebble);
                    st.Ground.Stones.Add(r);
                }
                st.Ground.MarkDirtyRepaint();
                if (!first) ToBottomLeft(st);
            }
        }

        /// <summary>Raked sand: straight rake lines, and rings raked around every pebble.</summary>
        sealed class GardenGround : VisualElement
        {
            static readonly Color Sand = new Color32(228, 209, 139, 255);
            static readonly Color Ripple = new Color32(249, 231, 151, 255);
            /// <summary>Pebble rects in this element's px.</summary>
            public readonly List<Rect> Stones = new List<Rect>();

            public GardenGround()
            {
                style.flexShrink = 0f;
                generateVisualContent += Draw;
            }

            void Draw(MeshGenerationContext mgc)
            {
                var r = contentRect;
                if (r.width < 1f || r.height < 1f) return;
                var p = mgc.painter2D;
                p.fillColor = Sand;
                p.BeginPath();
                p.MoveTo(new Vector2(0f, 0f));
                p.LineTo(new Vector2(r.width, 0f));
                p.LineTo(new Vector2(r.width, r.height));
                p.LineTo(new Vector2(0f, r.height));
                p.ClosePath();
                p.Fill();
                p.strokeColor = Ripple;
                p.lineWidth = 4f;
                p.BeginPath();
                for (var y = 11f; y < r.height; y += 22f)
                {
                    p.MoveTo(new Vector2(0f, y));
                    p.LineTo(new Vector2(r.width, y));
                }
                p.Stroke();
                foreach (var s in Stones)
                {
                    var c = s.center;
                    Ellipse(p, c, new Vector2(s.width * 0.5f + 50f, s.height * 0.5f + 42f));
                    p.Fill();
                    for (var i = 1; i <= 3; i++)
                    {
                        Ellipse(p, c, new Vector2(s.width * 0.5f + 14f * i, s.height * 0.5f + 11f * i));
                        p.Stroke();
                    }
                }
            }

            static void Ellipse(Painter2D p, Vector2 c, Vector2 radius)
            {
                p.BeginPath();
                for (var i = 0; i < 48; i++)
                {
                    var t = i * Mathf.PI * 2f / 48f;
                    var q = c + new Vector2(Mathf.Cos(t) * radius.x, Mathf.Sin(t) * radius.y);
                    if (i == 0) p.MoveTo(q);
                    else p.LineTo(q);
                }
                p.ClosePath();
            }
        }

        /// <summary>
        /// Phone 13c, the pooled view: a card per drawing kept (newest first) with the drawing, the day and the prompt,
        /// in place of Figma's sample cards; it scrolls, and says so when the garden is empty.
        /// </summary>
        sealed class PooledDecorator : IBoardDecorator
        {
            readonly int[] model;

            sealed class State
            {
                public VisualElement Grid;
                public Label Empty, Caption;
                public string Sig;
                public readonly List<VisualElement> Cards = new List<VisualElement>();
            }

            /// <param name="model">A Figma card in the grid.</param>
            public PooledDecorator(int[] model) => this.model = model;

            public IEnumerable<int[]> Paths
            {
                get { yield return model; }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(model) is VisualElement sample) || !(sample.hierarchy.parent is VisualElement grid)) return;
                var parent = grid.hierarchy.parent;
                if (parent == null) return;
                var st = new State { Grid = grid, Caption = sample.Q<Label>() };
                foreach (var c in grid.Children()) c.style.display = DisplayStyle.None;
                var scroll = new ScrollView(ScrollViewMode.Vertical)
                {
                    touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic,
                    verticalScrollerVisibility = ScrollerVisibility.Hidden,
                    horizontalScrollerVisibility = ScrollerVisibility.Hidden
                };
                scroll.style.flexGrow = 1f;
                scroll.style.flexShrink = 1f;
                scroll.style.alignSelf = Align.Stretch;
                var at = parent.hierarchy.IndexOf(grid);
                parent.hierarchy.Insert(at, scroll);
                scroll.Add(grid);
                // Figma's spacer under the grid gives its room to the scroll view.
                if (at + 1 < parent.hierarchy.childCount) parent.hierarchy[at + 1].style.display = DisplayStyle.None;
                st.Empty = new Label("nothing here yet. keep a drawing and it shows up in your garden.");
                if (st.Caption != null) CopyText(st.Caption, st.Empty, false);
                st.Empty.style.whiteSpace = WhiteSpace.Normal;
                st.Empty.style.fontSize = 17f;
                st.Empty.style.color = (Color)new Color32(0x8A, 0x87, 0x84, 0xFF);
                SetPicking(st.Empty, false);
                scroll.Add(st.Empty);
                v.Data[this] = st;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var garden = v.Node.Garden;
                st.Empty.style.display = garden.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                var sig = new StringBuilder();
                foreach (var d in garden) sig.Append(d.id).Append(',');
                if (sig.ToString() == st.Sig) return;
                st.Sig = sig.ToString();
                foreach (var c in st.Cards) c.RemoveFromHierarchy();
                st.Cards.Clear();
                for (var i = garden.Count - 1; i >= 0; i--)
                {
                    var d = garden[i];
                    var card = CopyOf(v, model);
                    if (card == null || card.childCount == 0) continue;
                    card.style.display = DisplayStyle.Flex;
                    var art = card[0];
                    art.style.backgroundImage = new StyleBackground(StyleKeyword.None);
                    art.Add(new DrawingSurface(false) { FitToContent = true, Strokes = () => d.strokes });
                    if (card.Q<Label>() is Label caption)
                    {
                        if (st.Caption != null) CopyText(st.Caption, caption, true);
                        caption.text = $"{DayName(d.When, v.Node.Now)}\n{ShortPrompt(d.prompt)}";
                    }
                    card.name = "card: " + d.id;
                    SetPicking(card, true);
                    var id = d.id;
                    card.RegisterCallback<ClickEvent>(e =>
                    {
                        e.StopPropagation();
                        v.Node.OpenDrawing(id);
                    });
                    st.Grid.Add(card);
                    st.Cards.Add(card);
                }
                foreach (var g in v.Board.Gaps)
                    if (v.Get(g.Path) == st.Grid) ApplyGap(st.Grid, g);
            }
        }
    }
}
