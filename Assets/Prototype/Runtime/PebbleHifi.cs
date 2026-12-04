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
    public static partial class PebbleHifi
    {
        static readonly Color InkColor = new Color32(0x2B, 0x2A, 0x28, 0xFF);
        static readonly Color Accent = new Color32(0x76, 0xB8, 0xE1, 0xFF);
        /// <summary>Pick a prompt's ground (Figma 05's picture).</summary>
        internal static readonly Color PromptBrown = new Color32(0xB0, 0x8D, 0x6B, 0xFF);
        /// <summary>
        /// The front face of the slate's stone button (Art/HD/slate-button.png), as fractions of the picture: its dark
        /// top edge and right side put the face left of and below the picture's middle.
        /// </summary>
        internal static readonly Rect SlateStoneFace = Rect.MinMaxRect(38f / 357f, 55f / 243f, 297f / 357f, 212f / 243f);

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
            Before(boards, PebbleNode.DrawingBoard, "btn: done!", f => f.StopTimer());
            // The phone's drawing screen: the countdown (and prompt) centred, and only "done early" (Figma's "+ 2 min"
            // goes; time is added at time's up).
            int[] phoneTimer = { 0, 0, 0, 7 }, phonePrompt = { 0, 0, 0, 9 }, doneEarly = PathOf(drawing, "btn: done early");
            Unbind(drawing, "chosen1", new[] { 0, 0, 0, 9, 0 });
            drawing.Decorate(new TweakDecorator(true, new[] { phoneTimer, Append(phoneTimer, 0), phonePrompt, Append(phonePrompt, 0), doneEarly, PebbleNodes.DrawPlusTwo }, v =>
            {
                foreach (var box in new[] { phoneTimer, phonePrompt })
                {
                    if (v.Get(box) is VisualElement b) b.style.alignSelf = Align.Stretch;
                    if (v.Get(Append(box, 0)) is TextElement t)
                    {
                        t.style.alignSelf = Align.Stretch;
                        t.style.unityTextAlign = TextAnchor.MiddleCenter;
                    }
                }
                if (v.Get(PebbleNodes.DrawPlusTwo) is VisualElement plus) plus.style.display = DisplayStyle.None;
                if (v.Get(doneEarly) is VisualElement done) done.style.flexGrow = 1f;
            }));

            // A drawing gets one extension (+1 or +2 min at time's up). After that, time's up only offers "done".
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

            boards["10-keep-or-toss"].Decorate(new PreviewDecorator(PebbleNodes.KeepDrawing, false));
            // The question and buttons follow the drawing instead of sitting at the bottom of the screen.
            boards["10-keep-or-toss"].Decorate(new TweakDecorator(true, new[] { new[] { 0, 0, 0, 8 } }, v =>
            {
                if (!(v.Get(new[] { 0, 0, 0, 8 }) is VisualElement gap)) return;
                gap.style.flexGrow = 0f;
                gap.style.height = 32f;
            }));
            boards["14-drawing-detail"].Decorate(new PreviewDecorator(PebbleNodes.DetailDrawing, true));
            boards["14x-toss---today"].Decorate(new PreviewDecorator(PebbleNodes.TossDrawing, true));

            // My garden starts empty. Each drawing kept is a pebble (one of Figma's two, picked at random) in a
            // repeating pattern that grows upwards; the pebbles scroll over Figma's garden picture, which stays put. A pebble opens its drawing
            // (14) with the date and time it was drawn. The pooled view lists the same drawings, newest first.
            Before(boards, "10-keep-or-toss", "btn: keep", f => f.KeepDrawing());
            var garden = boards["13-my-garden"];
            garden.Decorate(new GardenDecorator(new[] { PathOf(garden, "btn: pebble 1"), PathOf(garden, "btn: pebble 2") },
                new[] { 0, 0, 1 }, new[] { 0, 0, 0 }, new[] { 0, 0, 8 }));
            var pooled = boards["13c-my-garden--pooled"];
            pooled.Decorate(new PooledDecorator(PathOf(pooled, "thumb: cat loaf")));

            // Tossing a pebble takes it out of the garden. Its "toss this pebble?" cancels with the red ✕, like keep or toss's.
            Before(boards, "14x-toss---today", "btn: confirm toss", f => f.TossKeptDrawing());
            {
                var cancel = PathOf(boards["14x-toss---today"], "btn: back");
                boards["14x-toss---today"].Decorate(new TweakDecorator(true, new[] { cancel }, v => CrossForArrow(v.Get(cancel) as VisualElement)));
            }

            boards["22-slate---timer"].Decorate(new TimerChoiceDecorator(PebbleNodes.Timer3, PebbleNodes.Timer5, PebbleNodes.Timer10));
            boards["22b-slate-settings--not-connected"].Decorate(new TimerChoiceDecorator(PebbleNodes.Timer3NotConnected, PebbleNodes.Timer5NotConnected, PebbleNodes.Timer10NotConnected));
            // Figma drew 3 min's knob as a child shown by "timer3"; the decorator draws all three knobs on the buttons
            // themselves, so that child (which left a white ring inside the outline) goes.
            Unbind(boards["22-slate---timer"], "timer3", Append(PebbleNodes.Timer3, 0));
            Unbind(boards["22b-slate-settings--not-connected"], "timer3", Append(PebbleNodes.Timer3NotConnected, 0));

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
            // The slate starts the drawing on a tap anywhere, not only on the pebble.
            var onSlate = boards["07-prompt-on-slate"];
            onSlate.OnTap("tap anywhere to start", onSlate.SlateParts[0], onSlate.Taps.Find(t => t.Name == "btn: pebble").Run);
            onSlate.Decorate(new LabelDecorator("tap the pebble to start", (n, _) => "tap anywhere to start drawing", slate: true));
            onSlate.Decorate(new LabelDecorator("your prompt is waiting there", (n, figma) => figma.Replace("tap the pebble on the slate", "tap the slate")));
            // Figma's pebble 2-4 variants on 07 are empty placeholders: the slate draws the picked pebble itself.
            boards["07-prompt-on-slate"].Decorate(new SlatePebbleDecorator(PathOf(boards["07-prompt-on-slate"], "btn: pebble")));
            // Figma showed the slate's prompt only when pebble 1 was picked; it shows for every pebble.
            Unbind(boards["07-prompt-on-slate"], "chosen1", new[] { 0, 0, 1, 1 });
            Unbind(boards[PebbleNode.DrawingBoard], "chosen1", new[] { 0, 1, 0, 0, 0 });
            Unbind(boards[PebbleNode.TimesUpBoard], "chosen1", new[] { 0, 1, 0, 0, 0 });

            // Home: "pick a prompt", the main thing to do, sits above the four tiles.
            foreach (var key in new[] { "04-home", "01-home--not-connected", "01b-connect-first" })
                boards[key].Decorate(new MoveFirstDecorator(new[] { 0, 0, 7 }, 2, "pick a prompt"));
            // Home: a header bar behind the status bar, "pebble." and the slate pill.
            foreach (var key in new[] { "04-home", "01-home--not-connected", "01b-connect-first" })
                boards[key].Decorate(new HeaderBarDecorator(new[] { 0, 0, 0 }, new[] { 0, 0, 3 }, new[] { 0, 0, 4 }));
            // Home: no "a few minutes is plenty." under the header; "pick a prompt" is as tall as the other tiles (Figma had
            // 110 vs 128), and the three rows spread evenly between the header and the footer line: the space above the
            // first row, between the rows and below the last is the same, instead of the rows bunching in the middle.
            {
                int[] tagline = { 0, 0, 5 }, above = { 0, 0, 6 }, tiles = { 0, 0, 7 }, pickTile = { 0, 0, 7, 2, 0 }, below = { 0, 0, 8 };
                foreach (var key in new[] { "04-home", "01-home--not-connected", "01b-connect-first" })
                    boards[key].Decorate(new TweakDecorator(true, new[] { tagline, above, tiles, pickTile, below }, v =>
                    {
                        if (v.Get(tagline) is Label line && line.text.StartsWith("a few minutes", StringComparison.Ordinal))
                            line.style.display = DisplayStyle.None;
                        if (v.Get(pickTile) is VisualElement tile) tile.style.height = 128f;
                        // Figma's 16 px between rows, matched below the last row (the header already leaves 18 px under
                        // its line); the rest is shared out evenly.
                        foreach (var p in new[] { above, below })
                        {
                            if (!(v.Get(p) is VisualElement gap)) continue;
                            var h = p == above ? 0f : 16f;
                            gap.style.minHeight = h;
                            gap.style.height = h;
                            gap.style.flexGrow = 0f;
                        }
                        if (v.Get(tiles) is VisualElement rows)
                        {
                            rows.style.flexGrow = 1f;
                            rows.style.justifyContent = Justify.SpaceEvenly;
                        }
                    }));
            }

            // The phone's real status bar replaces Figma's "3:00 ●●●" row.
            foreach (var b in boards.Values) b.Decorate(StatusBar);

            // Connect: the slates nearby (not the one in use), the selected one in blue. Pairing asks the slate,
            // which shows a confirmation with the phone's name; only one slate is paired at a time.
            var connect = boards["02-connect"];
            Replace(boards, "02-connect", "btn: slate card", f => f.SelectSlate(0));
            // Pairing shows "connected!" (03), whose button goes to settings: "back to settings" when the connect
            // started there ("back" on the connect screen returns there too), "go to settings" after a first connect
            // from home.
            Replace(boards, "02-connect", "btn: pair with this slate", f =>
            {
                if (f.B("slate_selected")) f.PairSelected("03-connected");
            });
            Replace(boards, "03-connected", "btn: take me home", f => f.Go("22-slate---timer", 0.25f));
            boards["03-connected"].Decorate(new LabelDecorator("take me home", (n, _) =>
                n.S("welcome_step").Length > 0 ? "continue" : n.S("connect_return").Length > 0 ? "back to settings" : "go to settings"));
            Replace(boards, "02-connect", "btn: back", f =>
            {
                if (f.S("connect_return").Length > 0) f.Go(f.S("connect_return"), 0.25f);
                else f.Go(f.B("paired") ? "04-home" : "01-home--not-connected", 0.25f);
            });
            Before(boards, "01b-connect-first", "btn: connect slate", f => f.Set("connect_return", string.Empty));
            connect.Decorate(new SlateListDecorator(PathOf(connect, "btn: slate card")));
            // A two-step guide in the space above the slate cards: wake the slate, then pair here and confirm on it.
            connect.Decorate(new ConnectGuideDecorator(new[] { 0, 0, 6 }, new[] { 0, 0, 8 }));
            // Home: the "slate connected / not connected" pill opens settings ("my slates" is at the top).
            foreach (var key in new[] { "01-home--not-connected", "04-home" })
                boards[key].OnTap("btn: slate status", new[] { 0, 0, 3, 1 }, f => f.Go("22-slate---timer", 0.25f));
            foreach (var b in boards.Values) b.Decorate(PairPrompt);
            // Slate settings (Figma 22): "my slates", every slate paired before (like a phone's Bluetooth devices);
            // tap one that is nearby to use it. "Connect a new slate" finds new ones. The timer and toggles work
            // whether or not a slate is paired. Figma's 22b (no slate: everything greyed out) folds into it.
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
                settings.OnTap($"row: slate {i + 1}", slateCard, v => slateRows.RowElement(v, row), f => f.ChooseSlate(row));
            }
            settings.OnTap("btn: disconnect slate", slateCard, slateRows.DisconnectElement, f => f.Disconnect());
            settings.OnTap("btn: connect a new slate", settingsButton, f =>
            {
                f.Set("connect_return", "22-slate---timer");
                f.Go("02-connect", 0.25f);
            });
            // "Slate settings" is just "settings" (its title, and the home tile).
            foreach (var key in new[] { "22-slate---timer", "04-home", "01-home--not-connected", "01b-connect-first" })
                boards[key].Decorate(new LabelDecorator("slate settings", (n, _) => "settings"));
            // Milestones' count box: Figma centres it with a fixed -157 px margin, sized for its own text; it is wider
            // now (MilestoneBubbleDecorator), so centre it on its width.
            foreach (var key in new[] { "15-cairn", "10c-cairn--today", "10d-cairn--1--landed", "12c-cairn--today", "12d-cairn--1--landed" })
            {
                var bubble = new[] { 0, 0, 11 };
                boards[key].Decorate(new TweakDecorator(true, new[] { bubble }, v =>
                {
                    if (!(v.Get(bubble) is VisualElement e)) return;
                    e.style.marginLeft = 0f;
                    e.style.translate = new Translate(Length.Percent(-50f), 0f);
                }));
            }
            // Invite: one "copy link" (Figma's separate PEB-4821 code box is gone), Sam's "pick" reads "invite", and the
            // "link copied" note no longer mentions the inbox.
            foreach (var key in new[] { "17-invite", "17s-link-copied" })
            {
                int[] code = { 0, 0, 7 }, codeGap = { 0, 0, 8 };
                boards[key].Decorate(new TweakDecorator(true, new[] { code, codeGap }, v =>
                {
                    foreach (var path in new[] { code, codeGap })
                        if (v.Get(path) is VisualElement e) e.style.display = DisplayStyle.None;
                }));
                // Once you share a garden with Sam, Sam's row opens it instead of inviting Sam again.
                boards[key].Decorate(new LabelDecorator("pick", (n, _) => n.B("has_garden") ? "open" : "invite"));
                boards[key].Decorate(new LabelDecorator("on pebble · tap to share", (n, figma) => n.B("has_garden") ? "you share a garden" : figma));
                boards[key].Decorate(new LabelDecorator("or pick someone", (n, _) => "or invite someone already on pebble"));
            }
            boards["17s-link-copied"].Decorate(new LabelDecorator("paste it wherever",
                (n, _) => "paste it wherever you talk to them. when they join, you'll pick which pebbles to share."));
            // Pick a prompt: the four pebbles zig-zag down the screen (left, right, left, right) instead of sitting in a
            // 2x2 block at the top, and the footer reads "there is no wrong pebble."
            boards["05-pick-a-prompt"].Decorate(new TweakDecorator(true, ZigZagPaths, ZigZag));
            boards["05-pick-a-prompt"].Decorate(new LabelDecorator("no wrong pebble", (n, _) => "there is no wrong pebble."));
            // Each pebble hides its own prompt for the day (PebblePrompts); picking one sends it to the slate, and
            // Figma's sample prompt reads the picked one wherever it shows. Kept drawings keep their own prompt (14, 19b, 21).
            for (var i = 1; i <= 4; i++)
            {
                var pebble = i - 1;
                Before(boards, "05-pick-a-prompt", "btn: pebble " + i,
                    f => f.Set(PebbleNode.PromptVar, PebblePrompts.ForPebble(pebble, f is PebbleNode n ? n.Now : DateTime.Now)));
            }
            foreach (var key in new[] { "07-prompt-on-slate", PebbleNode.DrawingBoard, PebbleNode.TimesUpBoard, "10-keep-or-toss" })
                boards[key].Decorate(new PromptDecorator());
            // Pick a prompt: the fade behind the title is the ground's brown instead of white.
            int[] promptFade = { 0, 0, 2 };
            boards["05-pick-a-prompt"].Decorate(new TweakDecorator(true, new[] { promptFade }, v =>
            {
                if (!(v.Get(promptFade) is VisualElement fade)) return;
                fade.name = "prompt fade";
                fade.style.unityBackgroundImageTintColor = PromptBrown;
            }));
            // Shared gardens: no inbox; invites go out as a text with a link or code, outside the app.
            foreach (var key in new[] { "16-shared-gardens", "16b-shared-gardens--list" })
            {
                var inbox = PathOf(boards[key], "btn: inbox");
                boards[key].Decorate(new TweakDecorator(true, new[] { inbox }, v =>
                {
                    if (v.Get(inbox) is VisualElement e) e.style.display = DisplayStyle.None;
                }));
            }
            for (var i = 0; i < toggleRows.Length; i++)
            {
                var key = toggleVars[i];
                // Only the nudge and quiet-hours switches toggle; their rows also hold their times (PebbleHifi.Settings).
                settings.OnTap(toggleNames[i], i < 2 ? Append(toggleRows[i], 1) : toggleRows[i], f => f.Set(key, !f.B(key)));
            }
            foreach (var key in new[] { "01-home--not-connected", "01b-connect-first" })
                Replace(boards, key, "tile: slate & timer", f => f.Go("22-slate---timer", 0.25f));
            boards["22b-slate-settings--not-connected"].After(0f, f => f.Go("22-slate---timer", 0f));

            // A kept drawing's detail: the top bar has just the back arrow. Under the drawing, a white box holds its
            // prompt and then the date, time of day and timer it had; "toss it" sits at the bottom of the screen.
            foreach (var key in new[] { "14-drawing-detail", "14x-toss---today" })
            {
                boards[key].Decorate(new LabelDecorator(PebbleNode.Prompt, (n, figma) =>
                    string.IsNullOrEmpty(n.SelectedDrawing?.prompt) ? figma : n.SelectedDrawing.prompt));
                boards[key].Decorate(new LabelDecorator("3 min · only you", (n, figma) => n.SelectedDrawing == null ? figma : DetailCaption(n.SelectedDrawing)));
                boards[key].Decorate(new DetailBoxDecorator(new[] { 0, 0, 3, 1 }, new[] { 0, 0, 3, 3 }, new[] { 0, 0, 7 },
                    new[] { 0, 0, 8 }, new[] { 0, 0, 9 }, new[] { 0, 0, 12 }));
            }

            // Milestones: one stone per drawing finished (kept or skipped), any number a day. The new stone falls
            // onto the cairn, the count updates as it lands, and a tall cairn scrolls.
            Before(boards, "10-keep-or-toss", "btn: keep", f => f.RecordDrawing());
            Before(boards, "10-keep-or-toss", "btn: toss", f => f.RecordDrawing());
            boards["10c-cairn--today"].After(0.6f, f => f.Go("10d-cairn--1--landed", 0.45f));
            boards["12c-cairn--today"].After(0.6f, f => f.Go("12d-cairn--1--landed", 0.45f));
            boards["15-cairn"].Decorate(new CairnDecorator(PebbleNodes.Cairn15, CairnMode.All));
            boards["10c-cairn--today"].Decorate(new CairnDecorator(PebbleNodes.Cairn10c, CairnMode.BeforeToday));
            boards["10d-cairn--1--landed"].Decorate(new CairnDecorator(PebbleNodes.Cairn10d, CairnMode.Drop));
            boards["12c-cairn--today"].Decorate(new CairnDecorator(PebbleNodes.Cairn12c, CairnMode.BeforeToday));
            boards["12d-cairn--1--landed"].Decorate(new CairnDecorator(PebbleNodes.Cairn12d, CairnMode.Drop));
            foreach (var key in new[] { "15-cairn", "10c-cairn--today", "10d-cairn--1--landed", "12c-cairn--today", "12d-cairn--1--landed" })
                boards[key].Decorate(new HideButtonDecorator("see past milestones"));
            foreach (var key in new[] { "10c-cairn--today", "10d-cairn--1--landed", "12c-cairn--today", "12d-cairn--1--landed" })
                boards[key].Decorate(new LabelDecorator("a stone for today", (n, figma) => figma.Replace("a stone for today", "a stone for this drawing")));

            // Keep or toss: both ask first, in Figma's "toss this pebble?" panel (borrowed from 14x). Its back arrow
            // (or a tap outside) cancels; its check does what the button did. "confirm" says which panel is open, and
            // it is cleared whenever the screen opens.
            {
                var keepToss = boards["10-keep-or-toss"];
                var keepTap = keepToss.Taps.Find(t => t.Name == "btn: keep");
                var tossTap = keepToss.Taps.Find(t => t.Name == "btn: toss");
                var keep = keepTap.Run;
                var toss = tossTap.Run;
                keepTap.Run = f => f.Set("confirm", "keep");
                tossTap.Run = f => f.Set("confirm", "toss");
                keepToss.After(0f, f => f.Set("confirm", string.Empty));
                int[] page = { 0, 0, 0 };
                var confirm = new ConfirmDecorator(page);
                keepToss.Decorate(confirm);
                keepToss.OnTap("btn: confirm back", page, v => confirm.Element(v, 0), f => f.Set("confirm", string.Empty));
                keepToss.OnTap("btn: confirm", page, v => confirm.Element(v, 1), f =>
                {
                    var choice = f.S("confirm");
                    f.Set("confirm", string.Empty);
                    if (choice == "keep") keep(f);
                    else if (choice == "toss") toss(f);
                });
                keepToss.OnTap("btn: confirm outside", page, v => confirm.Element(v, 2), f => f.Set("confirm", string.Empty));
            }

            // "nice pick." gets the back arrow the other screens have; it goes back to pick a prompt.
            {
                var nicePick = boards["06-your-pick"];
                int[] header = { 0, 2, 2 };
                var back = new BackArrowDecorator(header);
                nicePick.Decorate(back);
                nicePick.OnTap("btn: back", header, v => back.Arrow(v), f => f.Go("05-pick-a-prompt", 0.25f));
            }

            // Shared gardens (new mock-up): the pond garden from "garden with Sam" (19) behind the page, black text.
            // With no gardens yet, "no shared gardens" and its line sit just above "invite someone" (no yellow blob).
            // The list (16b) gets the same pond, with "invite someone to create a shared garden" above the button.
            var noGardens = boards["16-shared-gardens"];
            noGardens.Decorate(new PondDecorator(new[] { 0, 2 }, new[] { 0, 2, 0 }, new[] { new[] { 0, 2, 5 }, new[] { 0, 2, 7, 2 } }));
            int[] introGap = { 0, 2, 6 }, blob = { 0, 2, 7, 0 }, emptyTitle = { 0, 2, 7, 1 }, emptyLine = { 0, 2, 7, 2 },
                buttonGap = { 0, 2, 8 }, inboxGap = { 0, 2, 10 };
            noGardens.Decorate(new TweakDecorator(true, new[] { introGap, blob, emptyTitle, emptyLine, buttonGap, inboxGap }, v =>
            {
                if (v.Get(blob) is VisualElement b) b.style.display = DisplayStyle.None;
                if (v.Get(inboxGap) is VisualElement g) g.style.display = DisplayStyle.None;
                if (v.Get(introGap) is VisualElement above) above.style.flexGrow = 1f;
                if (v.Get(buttonGap) is VisualElement below)
                {
                    below.style.flexGrow = 0f;
                    below.style.flexBasis = 20f;
                }
                foreach (var path in new[] { emptyTitle, emptyLine })
                    if (v.Get(path) is Label l) l.style.unityTextAlign = TextAnchor.MiddleCenter;
            }));
            var gardenList = boards["16b-shared-gardens--list"];
            gardenList.Decorate(new PondDecorator(new[] { 0, 0 }, new[] { 0, 0, 0 }, new[] { new[] { 0, 0, 5 } }));
            int[] listInboxGap = { 0, 0, 10 };
            gardenList.Decorate(new TweakDecorator(true, new[] { listInboxGap }, v =>
            {
                if (v.Get(listInboxGap) is VisualElement g) g.style.display = DisplayStyle.None;
            }));
            gardenList.Decorate(new CaptionAboveDecorator(PathOf(gardenList, "btn: invite someone"), "invite someone to create a shared garden"));

            // Figma art the importer lost (blank hidden vectors, zero-height lines, dashed strokes), redrawn.
            PebbleFigmaArt.Apply(boards);
            // Milestones you set yourself; settings' nudge time, quiet hours and greyed-out look without a slate.
            ApplyMilestones(boards);
            ApplySettings(boards);
            // "all done?" before sending, tap to leave the cairn, the new pebble pointed out, the invite pop-up's "done".
            ApplyFlow(boards);
            // The welcome screen's ripple, and the first-time tutorial over home.
            ApplyWelcome(boards);
            // Sharing with Sam: real drawings to pick, Sam's pebble in a white box, and a garden you drag around.
            ApplyShared(boards);

            // Last, so it sees the colours every other decorator set: grey text is black everywhere (and small white
            // text on the phone's sky-blue pills and cards), so nothing is hard to read against its background.
            foreach (var b in boards.Values) b.Decorate(TextInk);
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
            if (label.style.unityTextAlign.keyword == StyleKeyword.Undefined)
            {
                label.style.unityTextAlign = MiddleOf(label.style.unityTextAlign.value);
                return;
            }
            // The importer puts most alignments in USS classes, which only resolve once the label is in a panel.
            // Reading the inline style alone turned every class-centred label left-aligned.
            EventCallback<GeometryChangedEvent> once = null;
            once = _ =>
            {
                label.UnregisterCallback(once);
                if (label.style.unityTextAlign.keyword != StyleKeyword.Undefined)
                    label.style.unityTextAlign = MiddleOf(label.resolvedStyle.unityTextAlign);
            };
            label.RegisterCallback(once);
        }

        static TextAnchor MiddleOf(TextAnchor align)
        {
            switch (align)
            {
                case TextAnchor.UpperCenter:
                case TextAnchor.MiddleCenter:
                case TextAnchor.LowerCenter:
                    return TextAnchor.MiddleCenter;
                case TextAnchor.UpperRight:
                case TextAnchor.MiddleRight:
                case TextAnchor.LowerRight:
                    return TextAnchor.MiddleRight;
                default:
                    return TextAnchor.MiddleLeft;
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
        /// <summary>For the pebble fonts on labels the hi-fi creates.</summary>
        public static PebblePrototypePlayer Player;
        static readonly PairPromptDecorator PairPrompt = new PairPromptDecorator();
        static readonly TextInkDecorator TextInk = new TextInkDecorator();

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
        /// <summary>Figma px of the four pick-a-prompt pebbles (PickArt).</summary>
        static readonly Vector2[] PickArtSize = { new Vector2(150f, 134f), new Vector2(98f, 150f), new Vector2(104f, 150f), new Vector2(150f, 108f) };

        static readonly int[] PickGrid = { 0, 0, 9 }, PickSpacer = { 0, 0, 10 };
        static readonly int[][] PickCells = { new[] { 0, 0, 9, 0, 0 }, new[] { 0, 0, 9, 0, 1 }, new[] { 0, 0, 9, 1, 0 }, new[] { 0, 0, 9, 1, 1 } };
        static readonly int[][] ZigZagPaths = { PickGrid, PickSpacer, new[] { 0, 0, 9, 0 }, new[] { 0, 0, 9, 1 }, PickCells[0], PickCells[1], PickCells[2], PickCells[3] };

        /// <summary>05: the pebble grid fills the space down to the footer and its four cells step down it, alternating
        /// left and right halves. Cells keep Figma's 160 px height; consecutive ones may overlap vertically, never sideways.</summary>
        static void ZigZag(BoardView v)
        {
            if (!(v.Get(PickGrid) is VisualElement grid)) return;
            if (v.Get(PickSpacer) is VisualElement spacer) spacer.style.flexGrow = 0f;
            grid.style.flexGrow = 1f;
            grid.style.marginBottom = 12f;
            for (var r = 0; r < 2; r++)
                if (v.Get(new[] { 0, 0, 9, r }) is VisualElement row)
                {
                    row.style.position = Position.Absolute;
                    row.style.left = 0f;
                    row.style.right = 0f;
                    row.style.top = 0f;
                    row.style.bottom = 0f;
                    row.pickingMode = PickingMode.Ignore;
                }
            var cells = new List<VisualElement>();
            foreach (var path in PickCells)
                if (v.Get(path) is VisualElement cell)
                {
                    cell.style.position = Position.Absolute;
                    cell.style.flexGrow = 0f;
                    cell.style.width = Length.Percent(50f);
                    cell.style.left = Length.Percent(cells.Count % 2 == 0 ? 0f : 50f);
                    cells.Add(cell);
                }
            void Place()
            {
                var height = grid.layout.height;
                if (float.IsNaN(height) || cells.Count == 0) return;
                var cellHeight = cells[0].layout.height > 0f ? cells[0].layout.height : 160f;
                var step = Mathf.Max(0f, (height - cellHeight) / Mathf.Max(1, cells.Count - 1));
                for (var i = 0; i < cells.Count; i++) cells[i].style.top = i * step;
            }
            grid.RegisterCallback<GeometryChangedEvent>(_ => Place());
            Place();
        }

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

        /// <summary>
        /// A kept drawing's details in its text box, one per line: date, time of day, and the timer it had
        /// ("3 min timer + 1 min extra"). Drawings kept before the timer was recorded show their total minutes.
        /// </summary>
        public static string DetailCaption(PebbleNode.KeptDrawing d)
        {
            var timer = d.timer > 0
                ? $"{d.timer} min timer" + (d.minutes > d.timer ? $" + {d.minutes - d.timer} min extra" : string.Empty)
                : $"{d.minutes} min";
            return d.When.ToString("ddd, MMM d", CultureInfo.InvariantCulture).ToLowerInvariant() + "\n"
                   + d.When.ToString("h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant() + "\n" + timer;
        }

        /// <summary>A garden caption's prompt: "draw a muscular butterfly" reads "muscular butterfly", "draw your dream house" "your dream house".</summary>
        internal static string ShortPrompt(string prompt)
        {
            if (string.IsNullOrEmpty(prompt)) return prompt;
            var p = prompt.Trim();
            foreach (var lead in new[] { "draw ", "a ", "an " })
                if (p.StartsWith(lead, StringComparison.OrdinalIgnoreCase)) p = p.Substring(lead.Length);
            return p;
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

        /// <summary>Slate 08: live canvas, Figma color swatches, undo, and a redo next to it.</summary>
        sealed class CanvasDecorator : IBoardDecorator
        {
            readonly object buttons = new object();
            static readonly object tools = new object();
            static readonly string[] ToolNames = { "pencil", "eraser", "fill" };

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
                    Ink = v.Node.Ink,
                    Tool = v.Node.Tool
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
                        // Picking a colour while erasing goes back to the pencil.
                        if (v.Node.Tool == DrawTool.Eraser) v.Node.Tool = surface.Tool = DrawTool.Pencil;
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
                    // Redo: a copy of Figma's undo button beside it, its arrow mirrored.
                    if (undo.parent != null && CopyOf(v, PebbleNodes.DrawUndo) is VisualElement redo)
                    {
                        redo.name = "slate: redo";
                        redo.style.left = 48f + 96f + 16f; // Figma's undo: 96 px wide at left 48
                        if (redo.childCount > 0) redo[0].style.scale = new Scale(new Vector2(-1f, 1f));
                        if (redo.Q<Label>() is Label label)
                        {
                            if (undo.Q<Label>() is Label model) CopyText(model, label, true);
                            label.text = "redo";
                        }
                        SetPicking(redo, true);
                        redo.RegisterCallback<ClickEvent>(e =>
                        {
                            e.StopPropagation();
                            v.Node.Redo();
                        });
                        undo.parent.Insert(undo.parent.IndexOf(undo) + 1, redo);
                        v.Data[buttons] = new KeyValuePair<VisualElement, VisualElement>(undo, redo);
                    }

                    // Tools, in the canvas's top right corner: pencil, eraser, paint bucket. The one in use is blue.
                    var toolButtons = new List<VisualElement>();
                    for (var k = 0; k < ToolNames.Length; k++)
                    {
                        if (undo.parent == null || !(CopyOf(v, PebbleNodes.DrawUndo) is VisualElement button)) break;
                        var tool = k;
                        button.name = "slate: tool " + ToolNames[k];
                        // Top right of the canvas, level with the swatches (their 64 px row centres 60 px down).
                        button.style.left = StyleKeyword.Auto;
                        button.style.right = 48f + (ToolNames.Length - 1 - k) * (96f + 16f);
                        button.style.top = 12f;
                        if (button.childCount > 0)
                        {
                            var icon = button[0];
                            icon.style.backgroundImage = StyleKeyword.None;
                            icon.generateVisualContent += ctx => DrawToolIcon(ctx, tool, icon.contentRect);
                        }
                        if (button.Q<Label>() is Label label)
                        {
                            if (undo.Q<Label>() is Label model) CopyText(model, label, true);
                            label.text = ToolNames[k];
                        }
                        SetPicking(button, true);
                        button.RegisterCallback<ClickEvent>(e =>
                        {
                            e.StopPropagation();
                            v.Node.Tool = tool;
                            surface.Tool = tool;
                            MarkSelected(v);
                        });
                        undo.parent.Add(button);
                        toolButtons.Add(button);
                    }
                    v.Data[tools] = toolButtons;
                }
                MarkSelected(v);
                Refresh(v);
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
                if (!(v.Data.TryGetValue(tools, out var o) && o is List<VisualElement> list)) return;
                for (var k = 0; k < list.Count; k++) list[k].style.backgroundColor = k == v.Node.Tool ? Accent : Color.white;
            }

            /// <summary>The tools' glyphs, drawn in ink in a 36 px box: a pencil, an eraser, a paint bucket.</summary>
            static void DrawToolIcon(MeshGenerationContext ctx, int tool, Rect r)
            {
                if (r.width < 1f) return;
                var k = r.width / 36f;
                Vector2 P(float x, float y) => new Vector2(x * k, y * k);
                var p = ctx.painter2D;
                p.strokeColor = InkColor;
                p.fillColor = InkColor;
                p.lineWidth = 2.6f * k;
                p.lineJoin = LineJoin.Round;
                p.lineCap = LineCap.Round;
                switch (tool)
                {
                    case DrawTool.Pencil:
                        p.BeginPath();
                        p.MoveTo(P(25, 4)); p.LineTo(P(32, 11)); p.LineTo(P(13, 30)); p.LineTo(P(6, 23)); p.ClosePath();
                        p.Stroke();
                        p.BeginPath();
                        p.MoveTo(P(6, 23)); p.LineTo(P(13, 30)); p.LineTo(P(3, 33)); p.ClosePath();
                        p.Fill();
                        p.BeginPath();
                        p.MoveTo(P(21, 8)); p.LineTo(P(28, 15));
                        p.Stroke();
                        break;
                    case DrawTool.Eraser:
                        p.BeginPath();
                        p.MoveTo(P(21, 4)); p.LineTo(P(32, 15)); p.LineTo(P(17, 30)); p.LineTo(P(6, 19)); p.ClosePath();
                        p.Stroke();
                        p.BeginPath();
                        p.MoveTo(P(6, 19)); p.LineTo(P(13, 12)); p.LineTo(P(24, 23)); p.LineTo(P(17, 30)); p.ClosePath();
                        p.Fill();
                        p.BeginPath();
                        p.MoveTo(P(17, 32)); p.LineTo(P(33, 32));
                        p.Stroke();
                        break;
                    default:
                        // A tipped bucket pouring a drop.
                        p.BeginPath();
                        p.MoveTo(P(4, 15)); p.LineTo(P(16, 5)); p.LineTo(P(28, 19)); p.LineTo(P(16, 29)); p.ClosePath();
                        p.Stroke();
                        p.BeginPath();
                        p.MoveTo(P(10, 22)); p.LineTo(P(28, 19)); p.LineTo(P(16, 29)); p.ClosePath();
                        p.Fill();
                        p.BeginPath();
                        for (var i = 0; i < 16; i++)
                        {
                            var t = i / 16f * Mathf.PI * 2f;
                            var pt = P(31f + 3.2f * Mathf.Cos(t), 27f + 3.2f * Mathf.Sin(t));
                            if (i == 0) p.MoveTo(pt);
                            else p.LineTo(pt);
                        }
                        p.ClosePath();
                        p.Fill();
                        break;
                }
            }

            public void Refresh(BoardView v)
            {
                if (v.Data.TryGetValue(this, out var o) && o is VisualElement surface) surface.MarkDirtyRepaint();
                // Undo and redo look available only when there is something to undo or redo.
                if (v.Data.TryGetValue(buttons, out var b) && b is KeyValuePair<VisualElement, VisualElement> pair)
                {
                    pair.Key.style.opacity = v.Node.Strokes.Count > 0 ? 1f : 0.4f;
                    pair.Value.style.opacity = v.Node.CanRedo ? 1f : 0.4f;
                }
            }
        }

        /// <summary>Phone: show the slate drawing in place of the Figma butterfly (which stays as a fallback when nothing was drawn).</summary>
        sealed class PreviewDecorator : IBoardDecorator
        {
            readonly int[] frame;
            readonly bool kept;
            readonly Func<PebbleNode, List<Stroke>> pick;

            /// <param name="kept">Show the drawing kept in my garden rather than the one just drawn.</param>
            public PreviewDecorator(int[] frame, bool kept)
            {
                this.frame = frame;
                this.kept = kept;
            }

            /// <param name="pick">The drawing to show (empty or null: Figma's picture stays).</param>
            public PreviewDecorator(int[] frame, Func<PebbleNode, List<Stroke>> pick)
            {
                this.frame = frame;
                this.pick = pick;
            }

            List<Stroke> Source(BoardView v) => pick != null ? pick(v.Node) ?? Empty : kept ? v.Node.KeptStrokes : v.Node.Strokes;

            static readonly List<Stroke> Empty = new List<Stroke>();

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
        /// <summary>
        /// Every label holding Figma's sample prompt (phone or slate, one per pebble variant) shows the picked pebble's
        /// prompt. A long prompt still fits: the phone's small captions wrap onto more lines (Figma's one-line box is
        /// only the minimum), and the slate's one-line prompts (07's big one, the top bar's) shrink to fit their room.
        /// </summary>
        sealed class PromptDecorator : IBoardDecorator
        {
            sealed class Entry
            {
                public Label Label;
                public string Figma;
                /// <summary>A slate prompt: one line, shrinking to fit.</summary>
                public bool Fits;
                /// <summary>Its Figma font size, read once it has a resolved style.</summary>
                public float Size;
                /// <summary>The text last fitted.</summary>
                public string Fitted;
            }

            public IEnumerable<int[]> Paths
            {
                get { yield break; }
            }

            public void Attach(BoardView v)
            {
                var entries = new List<Entry>();
                foreach (var part in v.IsPhone ? v.Board.PhoneParts : v.Board.SlateParts)
                    v.Get(part)?.Query<Label>().ForEach(l =>
                    {
                        if (!l.text.Contains(PebbleNode.Prompt)) return;
                        // UXML inline styles don't read back through .style, so the device decides: the slate's
                        // prompts are Figma's one-line ones, the phone's are wrapping captions.
                        var e = new Entry { Label = l, Figma = l.text, Fits = !v.IsPhone };
                        if (e.Fits) l.RegisterCallback<GeometryChangedEvent>(_ => Fit(e));
                        else
                        {
                            var h = l.style.height;
                            if (h.keyword == StyleKeyword.Undefined && h.value.value > 0f) l.style.minHeight = h.value.value;
                            l.style.height = StyleKeyword.Auto;
                        }
                        entries.Add(e);
                    });
                v.Data[this] = entries;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!v.Data.TryGetValue(this, out var o) || !(o is List<Entry> entries)) return;
                var prompt = v.Node.CurrentPrompt;
                foreach (var e in entries)
                {
                    e.Label.text = e.Figma.Replace(PebbleNode.Prompt, prompt);
                    if (e.Fits) Fit(e);
                }
            }

            /// <summary>
            /// Figma's size, or smaller if the text is wider than its room: 90% of a column's width (07), or a top bar's
            /// width less the timer beside it (08, 09).
            /// </summary>
            static void Fit(Entry e)
            {
                var l = e.Label;
                var box = l.parent;
                var current = l.resolvedStyle.fontSize;
                if (l.panel == null || box == null || current <= 0f || string.IsNullOrEmpty(l.text)) return;
                if (e.Size <= 0f) e.Size = current;
                float room;
                if (box.resolvedStyle.flexDirection == FlexDirection.Row && box.parent != null)
                {
                    var bar = box.parent;
                    room = bar.contentRect.width;
                    foreach (var c in bar.Children())
                        if (c != box && c.resolvedStyle.display != DisplayStyle.None) room -= c.layout.width + 32f;
                }
                else room = box.contentRect.width * 0.9f;
                if (float.IsNaN(room) || room <= 0f) return;
                var natural = l.MeasureTextSize(l.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x * e.Size / current;
                var target = natural > room ? Mathf.Floor(e.Size * room / natural) : e.Size;
                // The same text only ever shrinks: measured again at its new size it can come out a hair different,
                // and growing back would flip between two sizes on every layout.
                if (e.Fitted == l.text && target > current) return;
                e.Fitted = l.text;
                if (Mathf.Abs(target - current) >= 0.5f) l.style.fontSize = target;
            }
        }

        sealed class LabelDecorator : IBoardDecorator
        {
            readonly string startsWith;
            readonly Func<PebbleNode, string, string> text;
            readonly bool slate;

            /// <param name="slate">A slate label instead of a phone one.</param>
            public LabelDecorator(string startsWith, Func<PebbleNode, string, string> text, bool slate = false)
            {
                this.startsWith = startsWith;
                this.text = text;
                this.slate = slate;
            }

            public IEnumerable<int[]> Paths
            {
                get { yield break; }
            }

            public void Attach(BoardView v)
            {
                if (v.IsPhone == slate) return;
                foreach (var part in slate ? v.Board.SlateParts : v.Board.PhoneParts)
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
        /// Readable text (a heuristic-evaluation fix): Figma's grey text is black wherever it sits, phone or slate, unless
        /// the background behind it is dark. On the phone, small white text on the sky-blue accent (the home screen's
        /// "slate connected" pill, the selected slate card, the small "connect" / "invite" pills) is black too, like
        /// Figma's big accent buttons. Runs after layout and after every refresh (it is the last decorator), so text
        /// other decorators colour is caught too. Dimmed states use opacity, so they stay dimmed.
        /// </summary>
        sealed class TextInkDecorator : IBoardDecorator
        {
            public IEnumerable<int[]> Paths
            {
                get { yield break; }
            }

            public void Attach(BoardView v)
            {
                foreach (var part in v.IsPhone ? v.Board.PhoneParts : v.Board.SlateParts)
                    if (v.Get(part) is VisualElement root)
                    {
                        var phone = v.IsPhone;
                        root.RegisterCallback<GeometryChangedEvent>(_ => Ink(root, phone));
                    }
            }

            public void Refresh(BoardView v)
            {
                foreach (var part in v.IsPhone ? v.Board.PhoneParts : v.Board.SlateParts)
                    if (v.Get(part) is VisualElement root) Ink(root, v.IsPhone);
            }

            static void Ink(VisualElement root, bool phone)
            {
                root.Query<Label>().ForEach(l =>
                {
                    var c = l.style.color.keyword == StyleKeyword.Undefined ? l.style.color.value : l.resolvedStyle.color;
                    var bg = Behind(l, root);
                    var black = Grey(c) ? !(bg.HasValue && Luma(bg.Value) < 0.35f)
                        : phone && White(c) && bg.HasValue && SkyBlue(bg.Value) && l.resolvedStyle.fontSize < 30f;
                    if (black) l.style.color = new Color(InkColor.r, InkColor.g, InkColor.b, c.a);
                });
            }

            static bool Grey(Color c) =>
                c.a > 0.2f && c.r > 0.3f && c.r < 0.82f && Mathf.Abs(c.r - c.g) < 0.06f && Mathf.Abs(c.r - c.b) < 0.08f;

            static bool White(Color c) => c.a > 0.2f && c.r > 0.95f && c.g > 0.95f && c.b > 0.95f;

            /// <summary>The accent blues (#76B8E1 and the darker #58B2DC).</summary>
            static bool SkyBlue(Color c) => c.b > 0.8f && c.r > 0.3f && c.r < 0.55f && c.g > 0.65f && c.g < 0.8f;

            static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

            /// <summary>The first solid background behind the label, if any up to the device root.</summary>
            static Color? Behind(VisualElement l, VisualElement root)
            {
                for (var p = l.hierarchy.parent; p != null; p = p.hierarchy.parent)
                {
                    var bg = p.resolvedStyle.backgroundColor;
                    if (bg.a > 0.3f) return bg;
                    if (p == root) break;
                }
                return null;
            }
        }

        /// <summary>
        /// 10: the keep / toss confirmation, a copy of Figma's "toss this pebble?" panel and its veil (14x), shown
        /// while the "confirm" variable is "keep" or "toss". Element(v, 0/1/2) is its cancel button, check, and veil.
        /// Both cancel with a red ✕ stone beside the check, not Figma's back arrow (<see cref="CrossForArrow"/>).
        /// </summary>
        sealed class ConfirmDecorator : IBoardDecorator
        {
            const string KeepBody = "it goes into your garden. you can still toss it later.";
            readonly int[] page;

            sealed class State
            {
                public VisualElement Veil, Panel, Back, Yes;
                public Label Title, Body;
                public string TossBody;
            }

            public ConfirmDecorator(int[] page) => this.page = page;

            public IEnumerable<int[]> Paths
            {
                get { yield return page; }
            }

            public VisualElement Element(BoardView v, int which)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return null;
                return which == 0 ? st.Back : which == 1 ? st.Yes : st.Veil;
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(page) is VisualElement host)) return;
                if (!MakeConfirmPanel("confirm", out var veil, out var panel, out var title, out var body, out var back, out var yes)) return;
                host.Add(veil);
                host.Add(panel);
                v.Data[this] = new State { Veil = veil, Panel = panel, Back = back, Yes = yes, Title = title, Body = body, TossBody = body.text };
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var choice = v.Node.S("confirm");
                var open = choice == "keep" || choice == "toss";
                st.Veil.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                st.Panel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                if (!open) return;
                st.Title.text = choice == "keep" ? "keep this pebble?" : "toss this pebble?";
                st.Body.text = choice == "keep" ? KeepBody : st.TossBody;
            }
        }

        /// <summary>
        /// A copy of Figma's "toss this pebble?" panel (14x) and its veil, out of their tree, for a yes / no question:
        /// title and body on the left, a red ✕ (<paramref name="no"/>) beside the check (<paramref name="yes"/>). Its
        /// parts are named "<paramref name="name"/> veil / panel / back / yes".
        /// </summary>
        static bool MakeConfirmPanel(string name, out VisualElement veil, out VisualElement panel, out Label title, out Label body,
            out VisualElement no, out VisualElement yes)
        {
            veil = panel = no = yes = null;
            title = body = null;
            var source = Screens != null ? Screens.Get("14x-toss---today") : null;
            if (source == null) return false;
            var tree = source.Instantiate();
            veil = Board.Resolve(tree, new[] { 0, 0, 13 });
            panel = Board.Resolve(tree, new[] { 0, 0, 14 });
            if (veil == null || panel == null) return false;
            veil.RemoveFromHierarchy();
            panel.RemoveFromHierarchy();
            var labels = panel.Query<Label>().ToList();
            no = Board.Resolve(panel, new[] { 3, 0 });
            yes = Board.Resolve(panel, new[] { 3, 1 });
            if (labels.Count < 2 || no == null || yes == null) return false;
            veil.name = name + " veil";
            panel.name = name + " panel";
            no.name = name + " back";
            yes.name = name + " yes";
            CrossForArrow(no);
            title = labels[0];
            body = labels[1];
            Player?.SetHeadingFont(title);
            Player?.SetUiFont(body);
            // Left-aligned, as on the garden's "toss this pebble?" (14x).
            title.style.unityTextAlign = TextAnchor.MiddleLeft;
            body.style.unityTextAlign = TextAnchor.UpperLeft;
            body.style.marginTop = 8f;
            SetPicking(panel, true);
            veil.pickingMode = PickingMode.Position;
            return true;
        }

        /// <summary>
        /// A confirmation panel's cancel button (Figma's back arrow, beside a check) shows a red ✕ stone instead
        /// (Resources/x-button.png), the size of the check's box. The check's tick rises above its box, so the ✕ sits a
        /// little low, and its button is as tall as the check's so the two line up.
        /// </summary>
        static void CrossForArrow(VisualElement back)
        {
            if (back == null || back.Q("confirm cross") != null) return;
            foreach (var c in back.Children()) c.style.display = DisplayStyle.None;
            var cross = new VisualElement { name = "confirm cross", pickingMode = PickingMode.Ignore };
            var art = Resources.Load<Texture2D>("x-button");
            if (art != null) cross.style.backgroundImage = new StyleBackground(art);
            cross.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            cross.style.width = 68f;
            cross.style.height = 66f;
            cross.style.flexShrink = 0f;
            cross.style.marginTop = 11f;
            back.Add(cross);
            back.style.height = 92f;
        }

        /// <summary>A Figma back arrow (from pick a prompt's header) at the start of a header row that has none.</summary>
        sealed class BackArrowDecorator : IBoardDecorator
        {
            readonly int[] header;

            public BackArrowDecorator(int[] header) => this.header = header;

            public IEnumerable<int[]> Paths
            {
                get { yield return header; }
            }

            public VisualElement Arrow(BoardView v) => v.Data.TryGetValue(this, out var o) ? o as VisualElement : null;

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(header) is VisualElement row)) return;
                var source = Screens != null ? Screens.Get("05-pick-a-prompt") : null;
                var arrow = source == null ? null : Board.Resolve(source.Instantiate(), new[] { 0, 0, 5, 0 });
                if (arrow == null) return;
                arrow.RemoveFromHierarchy();
                arrow.name = "back arrow";
                SetPicking(arrow, true);
                if (row.childCount > 0) row[0].style.marginLeft = 12f;
                row.Insert(0, arrow);
                // Other screens have a 24 px gap between the status bar and the header; this one had none.
                row.style.marginTop = 24f;
                v.Data[this] = arrow;
            }

            public void Refresh(BoardView v) { }
        }

        /// <summary>
        /// The pond garden from "garden with Sam" (19: its full-page picture and the light band at the top) behind a
        /// page, on 19's grass green, in place of the page's own top band. The given labels turn black.
        /// </summary>
        sealed class PondDecorator : IBoardDecorator
        {
            static readonly Color Grass = new Color32(0xB5, 0xC8, 0x6A, 0xFF);
            readonly int[] page, ownTop;
            readonly int[][] ink;

            public PondDecorator(int[] page, int[] ownTop, int[][] ink)
            {
                this.page = page;
                this.ownTop = ownTop;
                this.ink = ink;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return page;
                    yield return ownTop;
                    foreach (var p in ink) yield return p;
                }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(page) is VisualElement host)) return;
                var source = Screens != null ? Screens.Get("19-garden-with-Sam") : null;
                if (source == null) return;
                var tree = source.Instantiate();
                var art = Board.Resolve(tree, new[] { 0, 0, 1 });
                var band = Board.Resolve(tree, new[] { 0, 0, 2 });
                if (art == null || band == null) return;
                art.RemoveFromHierarchy();
                band.RemoveFromHierarchy();
                art.name = "pond art";
                band.name = "pond band";
                SetPicking(art, false);
                SetPicking(band, false);
                host.style.backgroundColor = Grass;
                if (v.Get(ownTop) is VisualElement top) top.style.display = DisplayStyle.None;
                host.hierarchy.Insert(0, band);
                host.hierarchy.Insert(0, art);
                foreach (var p in ink)
                    if (v.Get(p) is Label l) l.style.color = InkColor;
            }

            public void Refresh(BoardView v) { }
        }

        /// <summary>A short line of text just above a Figma button.</summary>
        sealed class CaptionAboveDecorator : IBoardDecorator
        {
            readonly int[] button;
            readonly string text;

            public CaptionAboveDecorator(int[] button, string text)
            {
                this.button = button;
                this.text = text;
            }

            public IEnumerable<int[]> Paths
            {
                get { yield return button; }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(button) is VisualElement b) || b.hierarchy.parent == null) return;
                var l = new Label(text) { name = "caption", pickingMode = PickingMode.Ignore };
                Player?.SetUiFont(l);
                var s = l.style;
                s.fontSize = 16f;
                s.color = InkColor;
                s.whiteSpace = WhiteSpace.Normal;
                s.unityTextAlign = TextAnchor.MiddleCenter;
                s.alignSelf = Align.Stretch;
                s.flexShrink = 0f;
                s.marginBottom = 12f;
                var parent = b.hierarchy.parent;
                parent.hierarchy.Insert(parent.hierarchy.IndexOf(b), l);
            }

            public void Refresh(BoardView v) { }
        }

        /// <summary>
        /// 02: a two-step guide in the free space above the slate cards. 1: wake the slate (it then shows up in the
        /// list); 2: pick it, tap "pair with this slate", then "pair" on the slate. The step to do now is blue; the
        /// other is dimmed. The gap under the cards shrinks so they sit with their "pair" button.
        /// </summary>
        sealed class ConnectGuideDecorator : IBoardDecorator
        {
            static readonly Color Muted = new Color32(0x8A, 0x87, 0x84, 0xFF);
            readonly int[] space, gap;

            sealed class Step
            {
                public VisualElement Row, Dot;
                public Label Number;
            }

            sealed class State
            {
                public readonly Step[] Steps = new Step[2];
            }

            public ConnectGuideDecorator(int[] space, int[] gap)
            {
                this.space = space;
                this.gap = gap;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return space;
                    yield return gap;
                }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(space) is VisualElement area)) return;
                if (v.Get(gap) is VisualElement under)
                {
                    // Figma's spacer has flex-basis 0, which wins over a height: set the basis itself.
                    under.style.flexGrow = 0f;
                    under.style.flexBasis = 20f;
                }
                area.style.flexBasis = StyleKeyword.Auto;
                area.style.justifyContent = Justify.Center;
                area.style.overflow = Overflow.Visible;
                var guide = new VisualElement { name = "connect guide", pickingMode = PickingMode.Ignore };
                var g = guide.style;
                g.paddingLeft = 18f;
                g.paddingRight = 18f;
                g.paddingTop = 18f;
                g.paddingBottom = 18f;
                g.marginTop = 16f;
                g.marginBottom = 16f;
                g.backgroundColor = new Color(1f, 1f, 1f, 0.6f);
                SetBorder(g, 0f, Color.clear, 18f);
                area.Add(guide);
                var st = new State();
                st.Steps[0] = AddStep(guide, 1, "wake your slate", "tap its screen. it shows up below when it's ready.");
                st.Steps[1] = AddStep(guide, 2, "pair it", "pick it below and tap “pair with this slate”, then tap “pair” on the slate.");
                st.Steps[1].Row.style.marginTop = 16f;
                v.Data[this] = st;
                Refresh(v);
            }

            static Step AddStep(VisualElement parent, int number, string title, string body)
            {
                var row = new VisualElement { name = "connect step " + number, pickingMode = PickingMode.Ignore };
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.FlexStart;
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                var d = dot.style;
                d.width = 30f;
                d.height = 30f;
                d.flexShrink = 0f;
                d.marginRight = 14f;
                d.alignItems = Align.Center;
                d.justifyContent = Justify.Center;
                var n = new Label(number.ToString(CultureInfo.InvariantCulture)) { pickingMode = PickingMode.Ignore };
                Player?.SetHeadingFont(n);
                n.style.fontSize = 17f;
                n.style.unityTextAlign = TextAnchor.MiddleCenter;
                dot.Add(n);
                row.Add(dot);
                var text = new VisualElement { pickingMode = PickingMode.Ignore };
                text.style.flexGrow = 1f;
                text.style.flexShrink = 1f;
                var t = new Label(title) { pickingMode = PickingMode.Ignore };
                Player?.SetHeadingFont(t);
                t.style.fontSize = 19f;
                t.style.color = InkColor;
                var b = new Label(body) { pickingMode = PickingMode.Ignore };
                Player?.SetUiFont(b);
                b.style.fontSize = 15f;
                b.style.color = InkColor;
                b.style.whiteSpace = WhiteSpace.Normal;
                b.style.marginTop = 3f;
                text.Add(t);
                text.Add(b);
                row.Add(text);
                parent.Add(row);
                return new Step { Row = row, Dot = dot, Number = n };
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var found = v.Node.NewSlates().Count > 0;
                for (var i = 0; i < st.Steps.Length; i++)
                {
                    var active = (i == 1) == found;
                    var step = st.Steps[i];
                    step.Dot.style.backgroundColor = active ? Accent : Color.white;
                    SetBorder(step.Dot.style, 2f, active ? Accent : Muted, 15f);
                    step.Number.style.color = active ? Color.white : Muted;
                    step.Row.style.opacity = active ? 1f : 0.5f;
                }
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
                var slates = v.Node.NewSlates();
                var request = v.Node.S("pair_request");
                var declined = v.Node.S("pair_declined");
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
                        labels[0].text = none ? "no new slate yet" : "slate";
                        labels[1].text = none ? "tap the slate's screen to wake it (same hotspot as this phone)"
                            : $"{slates[i].Device} · {(slates[i].Id == request ? "check the slate" : slates[i].Id == declined ? "said not now" : "ready to pair")}";
                        labels[1].style.height = StyleKeyword.Auto;
                        labels[1].style.whiteSpace = WhiteSpace.Normal;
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
                {
                    var asked = slates.Find(x => x.Id == request);
                    var said = slates.Find(x => x.Id == declined);
                    st.Hint.text = asked != null ? $"tap “pair” on {asked.Device} to confirm."
                        : said != null ? $"{said.Device} said not now. pick a slate to try again."
                        : slates.Count == 0 ? "looking for a new slate…"
                        : slates.Count == 1 ? "1 slate nearby."
                        : $"{slates.Count} slates nearby.";
                }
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
                var size = PickArtSize[chosen - 1];
                var k = Mathf.Min(Box / size.x, Box / size.y);
                st.Art.style.width = size.x * k;
                st.Art.style.height = size.y * k;
                st.Art.style.left = (Box - size.x * k) / 2f;
                st.Art.style.top = (Box - size.y * k) / 2f;
            }
        }

        /// <summary>
        /// 14, a kept drawing: the top bar keeps only the back arrow (the day title is hidden and "toss it" moves to the
        /// bottom of the screen, centred). Under the drawing, the prompt, a small gap and the details caption go into a
        /// white, round-cornered box; Figma's one-line text boxes become auto height so a long prompt and the three
        /// detail lines fit.
        /// </summary>
        sealed class DetailBoxDecorator : IBoardDecorator
        {
            const float Radius = 16f, PadY = 16f, PadX = 18f;
            readonly int[] title, toss, prompt, gap, caption, bottom;

            public DetailBoxDecorator(int[] title, int[] toss, int[] prompt, int[] gap, int[] caption, int[] bottom)
            {
                this.title = title;
                this.toss = toss;
                this.prompt = prompt;
                this.gap = gap;
                this.caption = caption;
                this.bottom = bottom;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return title;
                    yield return toss;
                    yield return prompt;
                    yield return gap;
                    yield return caption;
                    yield return bottom;
                }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(prompt) is Label p) || !(v.Get(caption) is Label c)
                    || !(v.Get(toss) is VisualElement t) || !(v.Get(bottom) is VisualElement end)) return;
                var page = p.parent;
                if (page == null || end.parent != page || t.Q<Label>()?.text != "toss it")
                {
                    Debug.LogWarning($"[pebble] hi-fi: {v.Board.Key} doesn't have the drawing detail layout this expects.");
                    return;
                }

                if (v.Get(title) is VisualElement day) day.style.display = DisplayStyle.None;

                t.RemoveFromHierarchy();
                page.Insert(page.IndexOf(end), t);
                t.style.alignSelf = Align.Center;
                t.style.marginLeft = 0f;

                Wrap(p, v.Get(gap), c);
            }

            public void Refresh(BoardView v) { }

            /// <summary>
            /// Puts a drawing's prompt, the gap under it and its caption into a white, round-cornered box where the prompt
            /// was. Figma's one-line text boxes become auto height, so the box grows with a long prompt (14, and the
            /// shared garden's 19b).
            /// </summary>
            public static VisualElement Wrap(Label prompt, VisualElement gap, Label caption)
            {
                var page = prompt.parent;
                if (page == null || caption.parent != page) return null;
                var box = new VisualElement { name = "detail box", pickingMode = PickingMode.Ignore };
                box.style.alignSelf = Align.Stretch;
                box.style.flexShrink = 0f;
                box.style.backgroundColor = Color.white;
                SetBorder(box.style, 0f, Color.clear, Radius);
                box.style.paddingTop = PadY;
                box.style.paddingBottom = PadY;
                box.style.paddingLeft = PadX;
                box.style.paddingRight = PadX;
                page.Insert(page.IndexOf(prompt), box);
                box.Add(prompt);
                if (gap != null && gap.parent == page) box.Add(gap);
                box.Add(caption);
                prompt.style.height = StyleKeyword.Auto;
                caption.style.height = StyleKeyword.Auto;
                return box;
            }
        }

        /// <summary>
        /// Home's header bar: white from the top of the screen (behind the status bar) to just under "pebble." and the
        /// slate pill, with an ink rule along its bottom like the tiles' outlines. Figma's top fade becomes the bar, so
        /// it stays behind everything; the gap under the title row grows so what follows clears the rule.
        /// </summary>
        sealed class HeaderBarDecorator : IBoardDecorator
        {
            const float Below = 14f, Rule = 3f, Clearance = 18f;
            static readonly Color BarColor = Color.white;
            readonly int[] fade, title, gap;

            public HeaderBarDecorator(int[] fade, int[] title, int[] gap)
            {
                this.fade = fade;
                this.title = title;
                this.gap = gap;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return fade;
                    yield return title;
                    yield return gap;
                }
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(fade) is VisualElement bar) || !(v.Get(title) is VisualElement row)) return;
                if (row.Q<Label>()?.text != "pebble.")
                {
                    Debug.LogWarning($"[pebble] hi-fi: {v.Board.Key} has no 'pebble.' title row at {string.Join(",", title)}.");
                    return;
                }
                bar.style.backgroundImage = StyleKeyword.None;
                bar.style.backgroundColor = BarColor;
                bar.style.borderBottomWidth = Rule;
                bar.style.borderBottomColor = InkColor;
                if (v.Get(gap) is VisualElement g && g.childCount == 0 && !(g is TextElement))
                    g.style.height = Below + Rule + Clearance;
                row.RegisterCallback<GeometryChangedEvent>(_ =>
                {
                    var h = row.layout.yMax + Below + Rule;
                    if (h > 0f && !Mathf.Approximately(bar.resolvedStyle.height, h)) bar.style.height = h;
                });
            }

            public void Refresh(BoardView v) { }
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
        /// Phone 22, slate settings. "My slates" lists every slate this phone has paired before, like a phone's
        /// Bluetooth devices: the one in use first, then the nearby ones, then the rest (dimmed). Tap a nearby slate to
        /// use it; the slate asks to confirm, and only one slate is in use at a time. The slate in use has a
        /// "disconnect" button. "Connect a new slate" finds new ones (the main button when no slate of yours is
        /// nearby). Section titles are black, the timer and toggles stay live without a slate, and the toggles switch.
        /// </summary>
        sealed class SlateSettingsDecorator : IBoardDecorator
        {
            public const int MaxRows = 4;
            static readonly Color SwitchOff = new Color32(0xCC, 0xCC, 0xCC, 0xFF);
            static readonly Color Muted = new Color32(0x8A, 0x87, 0x84, 0xFF);
            readonly int[] card;
            readonly int[] timerTitle;
            readonly int[] button;
            readonly int[][] toggleRows;
            readonly string[] toggleVars;

            sealed class Row
            {
                public VisualElement Root, Icon, Disconnect;
                public Label Title, Status, Action;
            }

            sealed class State
            {
                public readonly List<Row> Rows = new List<Row>();
                public Row Empty;
                public VisualElement Button;
                public Label ButtonLabel;
                /// <summary>Each toggle's description, by toggle.</summary>
                public readonly Dictionary<int, Label> Notes = new Dictionary<int, Label>();
            }

            public SlateSettingsDecorator(int[] card, int[] timerTitle, int[] button, int[][] toggleRows, string[] toggleVars)
            {
                this.card = card;
                this.timerTitle = timerTitle;
                this.button = button;
                this.toggleRows = toggleRows;
                this.toggleVars = toggleVars;
            }

            // Figma 22's note under the timer ("the timer is a hard stop…"), the model for the toggles' descriptions.
            static readonly int[] Note = { 0, 0, 11 };
            static readonly string[] ToggleNotes =
            {
                "a reminder each day to make a little time to draw.",
                "no nudges while you sleep or work.",
                "the prompt shows on this phone too, not only on the slate"
            };
            // Added to the nudge's and quiet hours' descriptions, on a line of their own, while their times show (in a box under them).
            static readonly string[] ToggleEditHints = { "\ntap the time to edit.", "\ntap a time to edit." };

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return card;
                    yield return timerTitle;
                    yield return button;
                    yield return Note;
                    foreach (var r in toggleRows)
                    {
                        yield return r;
                        yield return Append(r, 0);
                        yield return Append(r, 1);
                    }
                }
            }

            /// <summary>Row <paramref name="i"/>'s tap target (rows past the slates you have are hidden).</summary>
            public VisualElement RowElement(BoardView v, int i) =>
                v.Data.TryGetValue(this, out var o) && o is State st && i < st.Rows.Count ? st.Rows[i].Root : null;

            /// <summary>The "disconnect" button on the slate in use (always the first row).</summary>
            public VisualElement DisconnectElement(BoardView v) =>
                v.Data.TryGetValue(this, out var o) && o is State st && st.Rows.Count > 0 ? st.Rows[0].Disconnect : null;

            /// <summary>Variables named "..._off" are on while false (Figma drew them on; new users start with them off).</summary>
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
                        title.text = "my slates";
                        title.style.color = InkColor;
                        title.style.marginTop = 8f;
                        title.style.marginBottom = 4f;
                        SetPicking(title, false);
                        parent.hierarchy.Insert(at++, title);
                    }
                }
                st.Empty = MakeRow(v, models);
                if (st.Empty == null) return;
                parent.hierarchy.Insert(at++, st.Empty.Root);
                for (var i = 0; i < MaxRows; i++)
                {
                    var row = MakeRow(v, models);
                    st.Rows.Add(row);
                    parent.hierarchy.Insert(at++, row.Root);
                }
                st.Button = v.Get(button);
                st.ButtonLabel = st.Button?.Q<Label>();
                // A short description under each toggle.
                var noteModel = v.Get(Note) as Label;
                for (var i = 0; i < toggleRows.Length && i < ToggleNotes.Length; i++)
                {
                    if (!(v.Get(toggleRows[i]) is VisualElement row) || !(v.Get(Append(toggleRows[i], 0)) is Label name)) continue;
                    var column = new VisualElement();
                    column.style.flexDirection = FlexDirection.Column;
                    column.style.flexGrow = 1f;
                    column.style.flexShrink = 1f;
                    // Basis 0: the row wraps (a box of times goes under the nudge and quiet-hours rows), and a long
                    // description mustn't push the switch onto the next line.
                    column.style.flexBasis = 0f;
                    column.style.marginRight = 12f;
                    SetPicking(column, false);
                    row.Insert(row.IndexOf(name), column);
                    column.Add(name);
                    var note = CopyOf(v, Note) as Label ?? new Label();
                    if (noteModel != null) CopyText(noteModel, note, false);
                    note.text = ToggleNotes[i];
                    note.style.height = StyleKeyword.Auto;
                    note.style.whiteSpace = WhiteSpace.Normal;
                    note.style.alignSelf = Align.Stretch;
                    note.style.marginTop = 2f;
                    SetPicking(note, false);
                    column.Add(note);
                    st.Notes[i] = note;
                }
                v.Data[this] = st;
                Refresh(v);
            }

            /// <summary>A list row made from Figma's slate card: icon, name, status line, and a "connect" or "disconnect" at the end.</summary>
            Row MakeRow(BoardView v, List<Label> models)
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
                root.hierarchy[2].style.display = DisplayStyle.None; // Figma's blue check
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

                r.Action = Pill(models[1], Accent, Color.white);
                root.Add(r.Action);
                var off = Pill(models[1], Color.white, InkColor);
                SetBorder(off.style, 2f, InkColor, 16f);
                r.Disconnect = new VisualElement();
                r.Disconnect.style.marginLeft = 10f;
                r.Disconnect.Add(off);
                off.style.marginLeft = 0f;
                root.Add(r.Disconnect);
                off.text = "disconnect";
                SetPicking(root, false);
                return r;
            }

            static Label Pill(Label model, Color background, Color ink)
            {
                var l = new Label();
                CopyText(model, l, false);
                var s = l.style;
                s.flexShrink = 0f;
                s.marginLeft = 10f;
                s.paddingLeft = 12f;
                s.paddingRight = 12f;
                s.paddingTop = 5f;
                s.paddingBottom = 5f;
                s.fontSize = 15f;
                s.unityTextAlign = TextAnchor.MiddleCenter;
                s.backgroundColor = background;
                s.color = ink;
                SetBorder(s, 0f, Color.clear, 16f);
                SetPicking(l, false);
                return l;
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var n = v.Node;
                foreach (var kv in st.Notes)
                    kv.Value.text = ToggleNotes[kv.Key] + (kv.Key < ToggleEditHints.Length && On(n, toggleVars[kv.Key]) ? ToggleEditHints[kv.Key] : string.Empty);
                var mine = n.MySlatesList();
                var request = n.S("pair_request");
                var declined = n.S("pair_declined");
                st.Empty.Root.style.display = mine.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                st.Empty.Title.text = "no slates yet";
                st.Empty.Status.text = "pair one with “connect a new slate” below";
                st.Empty.Icon.style.opacity = 0.45f;
                st.Empty.Action.style.display = DisplayStyle.None;
                st.Empty.Disconnect.style.display = DisplayStyle.None;
                for (var i = 0; i < st.Rows.Count; i++)
                {
                    var r = st.Rows[i];
                    var shown = i < mine.Count;
                    r.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!shown) continue;
                    var slate = mine[i];
                    var inUse = slate.Id == n.PairedSlate;
                    var near = n.IsNearby(slate.Id);
                    var asked = slate.Id == request;
                    var battery = near && slate.Battery >= 0f ? $" · battery {Mathf.RoundToInt(slate.Battery * 100f)}%" : string.Empty;
                    r.Title.text = string.IsNullOrEmpty(slate.Device) ? "slate" : slate.Device;
                    r.Status.text = inUse ? (near ? "connected" + battery : "connected · not nearby right now")
                        : asked ? "tap “pair” on the slate to confirm"
                        : slate.Id == declined ? "said not now on the slate"
                        : near ? "nearby" + battery
                        : "not nearby";
                    r.Status.style.color = inUse ? InkColor : Muted;
                    r.Root.style.opacity = near || inUse ? 1f : 0.45f;
                    r.Action.style.display = !inUse && near ? DisplayStyle.Flex : DisplayStyle.None;
                    r.Action.text = asked ? "waiting…" : "connect";
                    r.Action.style.backgroundColor = asked ? SwitchOff : Accent;
                    r.Disconnect.style.display = inUse ? DisplayStyle.Flex : DisplayStyle.None;
                }
                for (var i = 0; i < toggleRows.Length; i++)
                    SetSwitch(v.Get(Append(toggleRows[i], 1)), On(n, toggleVars[i]));
                var available = mine.Exists(x => x.Id == n.PairedSlate || n.IsNearby(x.Id));
                if (st.ButtonLabel != null) st.ButtonLabel.text = "connect a new slate";
                if (st.Button != null) st.Button.style.backgroundColor = available ? Color.white : Accent;
            }

            /// <summary>Figma's toggle: on is blue with the knob right, off is grey with it left.</summary>
            static void SetSwitch(VisualElement sw, bool on)
            {
                if (sw == null) return;
                sw.style.justifyContent = on ? Justify.FlexEnd : Justify.FlexStart;
                sw.style.backgroundColor = on ? Accent : SwitchOff;
            }
        }

        /// <summary>
        /// Slate: when the phone asks this slate to pair, a confirmation over whatever the slate shows, with the
        /// phone's name: "pair" or "not now". Nothing pairs until the slate says yes.
        /// </summary>
        sealed class PairPromptDecorator : IBoardDecorator
        {
            sealed class State
            {
                public VisualElement Veil;
                public Label Title;
            }

            public IEnumerable<int[]> Paths
            {
                get { yield break; }
            }

            public void Attach(BoardView v)
            {
                if (v.IsPhone) return;
                var st = new State { Veil = new VisualElement { name = "pair prompt" } };
                var s = st.Veil.style;
                s.position = Position.Absolute;
                s.left = Board.SlateOrigin.x;
                s.top = Board.SlateOrigin.y;
                s.width = Board.SlateSize.x;
                s.height = Board.SlateSize.y;
                s.backgroundColor = new Color(0.17f, 0.16f, 0.16f, 0.45f);
                s.alignItems = Align.Center;
                s.justifyContent = Justify.Center;
                st.Veil.RegisterCallback<ClickEvent>(e => e.StopPropagation());

                var card = new VisualElement();
                var c = card.style;
                c.width = 560f;
                c.paddingLeft = 40f;
                c.paddingRight = 40f;
                c.paddingTop = 36f;
                c.paddingBottom = 32f;
                c.backgroundColor = Color.white;
                c.alignItems = Align.Center;
                SetBorder(c, 3f, InkColor, 28f);
                st.Veil.Add(card);

                st.Title = Text(card, "pair?", 36f, InkColor, true);
                var body = Text(card, "this slate will show its prompts and send its drawings to that phone.", 20f, new Color32(0x8A, 0x87, 0x84, 0xFF), false);
                body.style.marginTop = 10f;

                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.marginTop = 28f;
                card.Add(row);
                Button(row, "not now", Color.white, () => v.Node.AnswerPair(false));
                Button(row, "pair", Accent, () => v.Node.AnswerPair(true)).style.marginLeft = 16f;

                v.Layer.Add(st.Veil);
                v.Data[this] = st;
                Refresh(v);
            }

            static Label Text(VisualElement parent, string text, float size, Color color, bool heading)
            {
                var l = new Label(text);
                if (heading) Player?.SetHeadingFont(l);
                else Player?.SetUiFont(l);
                l.style.fontSize = size;
                l.style.color = color;
                l.style.whiteSpace = WhiteSpace.Normal;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                l.style.alignSelf = Align.Stretch;
                l.pickingMode = PickingMode.Ignore;
                parent.Add(l);
                return l;
            }

            static VisualElement Button(VisualElement parent, string text, Color background, Action click)
            {
                var b = new VisualElement { name = "slate: " + text };
                var s = b.style;
                s.width = 200f;
                s.height = 64f;
                s.alignItems = Align.Center;
                s.justifyContent = Justify.Center;
                s.backgroundColor = background;
                SetBorder(s, 3f, InkColor, 32f);
                var l = Text(b, text, 24f, InkColor, true);
                l.style.alignSelf = Align.Auto;
                b.RegisterCallback<ClickEvent>(e =>
                {
                    e.StopPropagation();
                    click();
                });
                parent.Add(b);
                return b;
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var asked = v.Node.PairAsked;
                st.Veil.style.display = asked ? DisplayStyle.Flex : DisplayStyle.None;
                if (!asked) return;
                var from = v.Node.S("pair_from");
                st.Title.text = $"pair with {(string.IsNullOrEmpty(from) ? "your phone" : from)}?";
                st.Veil.BringToFront();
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
        /// Phone milestones: a cairn of one stone per drawing finished, built from Figma's stone artwork (smaller towards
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
            /// <summary>v.Data key: the cairn built (its scroll view) and the drawings and milestones it was built for.</summary>
            readonly object built = new object();
            /// <summary>v.Data key: built again after a change, so it scrolls to the newest milestone line.</summary>
            readonly object rebuilt = new object();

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
                // The count box and the milestone window read these: the new stone counts once it has landed.
                v.Data[CairnShownKey] = falling ? Mathf.Max(0, days - 1) : count;
                v.Data[CairnLandedKey] = !falling;
                v.Data[CairnSettledKey] = !falling;
                var stackTop = stones.Count > 0 ? stones[stones.Count - 1].Rect.y : Base;
                var view = Bottom - Top;
                // Room above the top stone, enough to scroll it (and a milestone line on it) below the header.
                var height = Mathf.Max(view, Bottom - stackTop + 260f);
                float InContent(float y) => height - (Bottom - y);

                var scroll = new ScrollView(ScrollViewMode.Vertical)
                {
                    touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic,
                    verticalScrollerVisibility = ScrollerVisibility.Hidden,
                    horizontalScrollerVisibility = ScrollerVisibility.Hidden
                };
                scroll.name = "cairn";
                v.Data[built] = (Built(v.Node), (VisualElement)scroll);
                scroll.style.position = Position.Absolute;
                scroll.style.left = 0f;
                scroll.style.top = Top;
                scroll.style.width = Width;
                scroll.style.height = view;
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

                // Each milestone reached: a dashed line at the stone that reached it, labelled on the left. The one the
                // falling stone reaches shows as it lands.
                VisualElement landingMark = null;
                float? newestMark = null;
                var milestones = Milestones(v.Node);
                for (var i = 0; i < milestones.Count; i++)
                {
                    var reachedAt = milestones[i].End - 1;
                    if (milestones[i].End > days || reachedAt < 0 || reachedAt >= stones.Count) continue;
                    var mark = MilestoneMark(i + 1, milestones[i].Size, InContent(stones[reachedAt].Rect.y) + 6f, Width);
                    content.Add(mark);
                    newestMark = InContent(stones[reachedAt].Rect.y);
                    if (!falling || reachedAt != stones.Count - 1) continue;
                    mark.style.opacity = 0f;
                    landingMark = mark;
                }

                // Start at the bottom of the cairn, or where today's stone lands when the cairn is taller than the view.
                var landing = stones.Count > 0 ? InContent(stones[stones.Count - 1].Rect.y) : height;
                var offset = Mathf.Max(0f, height - view);
                // A stone that reaches a milestone lands lower, so its line and label clear the header.
                if (falling) offset = Mathf.Clamp(landing - (landingMark != null ? 260f : 140f), 0f, height - view);
                // Built again after a change (the wizard, a milestone reached): the newest line in view.
                if (v.Data.Remove(rebuilt) && newestMark.HasValue) offset = Mathf.Clamp(newestMark.Value - 320f, 0f, height - view);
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
                void Land()
                {
                    v.Data[CairnShownKey] = days;
                    v.Data[CairnLandedKey] = true;
                    MilestoneBubbleDecorator.Update(v);
                    if (landingMark != null)
                    {
                        landingMark.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
                        landingMark.style.transitionDuration = new List<TimeValue> { new TimeValue(0.4f, TimeUnit.Second) };
                        landingMark.style.opacity = 1f;
                    }
                    MilestoneWindowDecorator.Update(v);
                    // The drawing that reaches a milestone: the window for the next one comes up once it has sunk in.
                    stone.schedule.Execute(() =>
                    {
                        v.Data[CairnSettledKey] = true;
                        MilestoneWindowDecorator.Update(v);
                    }).ExecuteLater(1100);
                }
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
                        Land();
                    }
                }
                Tick();
                stone.schedule.Execute(Tick).Every(16).Until(() => Time.realtimeSinceStartup - start > Fall + Squash + 0.05f);
                Refresh(v);
            }

            static string Built(PebbleNode n) => n.S("days") + "|" + n.S(MilestonesVar);

            // The count box (MilestoneBubbleDecorator) shows the count, leaving out the new stone until it lands. On
            // milestones, a change of drawings or milestones (the wizard, setting one) builds the cairn again.
            public void Refresh(BoardView v)
            {
                if (!v.IsPhone || mode != CairnMode.All || !v.Data.TryGetValue(built, out var o) || !(o is ValueTuple<string, VisualElement> was)
                    || was.Item1 == Built(v.Node)) return;
                was.Item2.RemoveFromHierarchy();
                v.Data[rebuilt] = true;
                Attach(v);
            }
        }

        /// <summary>Settings' drawing-timer knob (the self-test).</summary>
        internal static VisualElement TimerChoiceKnob(VisualElement screen) => screen?.Q("timer knob");

        /// <summary>
        /// Phone 22/22b, the drawing timer (3, 5 or 10 min): a white knob sits on the length chosen (Figma only drew it
        /// on "3 min"). Tap a length, or drag the knob along: it follows the finger and, let go, settles on the length it
        /// is nearest. A sideways drag holds the page still; an up-and-down one scrolls it as usual.
        /// </summary>
        sealed class TimerChoiceDecorator : IBoardDecorator
        {
            static readonly string[] TapNames = { "btn: 3 min", "btn: 5 min", "btn: 10 min" };
            const float Slide = 0.18f, Slop = 6f;
            readonly int[][] options;

            sealed class State
            {
                public VisualElement Row, Knob;
                public VisualElement[] Buttons;
                public int Pointer = -1;
                public Vector2 Down;
                public bool Decided, Dragging, Placed;
                // The page, held where it was while the knob is dragged.
                public ScrollView Page;
                public Vector2 PageAt;
                public IVisualElementScheduledItem Hold;
            }

            public TimerChoiceDecorator(int[] three, int[] five, int[] ten) => options = new[] { three, five, ten };

            public IEnumerable<int[]> Paths => options;

            public void Attach(BoardView v)
            {
                if (!v.IsPhone) return;
                var buttons = new VisualElement[options.Length];
                for (var i = 0; i < options.Length; i++)
                    if (!((buttons[i] = v.Get(options[i]) as VisualElement) is VisualElement found) || found.parent != buttons[0].parent) return;
                var st = new State { Row = buttons[0].parent, Buttons = buttons };
                foreach (var b in buttons)
                {
                    // Figma's own knob inside "3 min" goes; the buttons are just their words over the knob.
                    if (b.childCount > 0 && !(b[0] is TextElement)) b[0].style.display = DisplayStyle.None;
                    b.style.backgroundColor = Color.clear;
                    SetBorder(b.style, 0f, Color.clear, 26f);
                }
                var knob = new VisualElement { name = "timer knob", pickingMode = PickingMode.Ignore };
                knob.style.position = Position.Absolute;
                knob.style.left = 0f;
                knob.style.top = 0f;
                knob.style.backgroundColor = Color.white;
                SetBorder(knob.style, 3f, Accent, 26f);
                knob.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate") };
                knob.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOut) };
                Animate(knob, 0f);
                st.Row.Insert(0, knob);
                st.Knob = knob;
                st.Row.RegisterCallback<GeometryChangedEvent>(_ => Place(v, st));
                st.Row.RegisterCallback<PointerDownEvent>(e => Down(st, e), TrickleDown.TrickleDown);
                st.Row.RegisterCallback<PointerMoveEvent>(e => Move(st, e), TrickleDown.TrickleDown);
                st.Row.RegisterCallback<PointerUpEvent>(e => Up(v, st, e.pointerId, e.position), TrickleDown.TrickleDown);
                st.Row.RegisterCallback<PointerCaptureOutEvent>(_ =>
                {
                    if (st.Dragging) Up(v, st, st.Pointer, st.Row.LocalToWorld(new Vector2(Center(st.Knob), 0f)));
                });
                v.Data[this] = st;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (v.IsPhone && v.Data.TryGetValue(this, out var o) && o is State st) Place(v, st);
            }

            static int Chosen(PebbleNode n) => n.B("timer10") ? 2 : n.B("timer5") ? 1 : 0;

            static float Center(VisualElement knob) => knob.parent.resolvedStyle.borderLeftWidth + knob.resolvedStyle.translate.x + knob.layout.width * 0.5f;

            static void Animate(VisualElement knob, float seconds) =>
                knob.style.transitionDuration = new List<TimeValue> { new TimeValue(seconds, TimeUnit.Second) };

            /// <summary>The knob on the chosen length (sliding there, once it has been placed).</summary>
            static void Place(BoardView v, State st)
            {
                if (st.Dragging) return;
                var b = st.Buttons[Chosen(v.Node)];
                if (float.IsNaN(b.layout.width) || b.layout.width <= 0f) return;
                if (st.Placed) Animate(st.Knob, Slide);
                st.Knob.style.width = b.layout.width;
                st.Knob.style.height = b.layout.height;
                // Layout counts from the row's outer edge, an absolute child from inside its border.
                st.Knob.style.top = b.layout.y - st.Row.resolvedStyle.borderTopWidth;
                st.Knob.style.translate = new Translate(b.layout.x - st.Row.resolvedStyle.borderLeftWidth, 0f);
                st.Placed = true;
            }

            static void Down(State st, PointerDownEvent e)
            {
                if (st.Pointer >= 0) return;
                st.Pointer = e.pointerId;
                st.Down = st.Row.WorldToLocal(e.position);
                st.Decided = false;
                st.Dragging = false;
            }

            static void Move(State st, PointerMoveEvent e)
            {
                if (e.pointerId != st.Pointer) return;
                var p = st.Row.WorldToLocal(e.position);
                if (!st.Decided)
                {
                    var d = p - st.Down;
                    if (d.magnitude < Slop) return;
                    st.Decided = true;
                    if (Mathf.Abs(d.x) < Mathf.Abs(d.y))
                    {
                        // Up and down: the page scrolls.
                        st.Pointer = -1;
                        return;
                    }
                    st.Dragging = true;
                    Animate(st.Knob, 0f);
                    st.Row.CapturePointer(e.pointerId);
                    // A touch ScrollView keeps following a finger whose pointer a child has captured, so the page is
                    // held where it was (every move and every frame) until the knob is let go.
                    st.Page = st.Row.GetFirstAncestorOfType<ScrollView>();
                    if (st.Page != null)
                    {
                        st.PageAt = st.Page.scrollOffset;
                        st.Hold?.Pause();
                        st.Hold = st.Page.schedule.Execute(() => HoldPage(st)).Every(0).Until(() => !st.Dragging);
                    }
                }
                if (!st.Dragging) return;
                e.StopPropagation();
                HoldPage(st);
                // The knob's middle follows the finger, between the first and last lengths' middles.
                var first = st.Buttons[0].layout;
                var last = st.Buttons[st.Buttons.Length - 1].layout;
                var x = Mathf.Clamp(p.x, first.center.x, last.center.x);
                var near = st.Buttons[Nearest(st, x)].layout;
                st.Knob.style.width = near.width;
                st.Knob.style.translate = new Translate(x - near.width * 0.5f - st.Row.resolvedStyle.borderLeftWidth, 0f);
            }

            static void Up(BoardView v, State st, int pointer, Vector2 at)
            {
                if (pointer != st.Pointer || pointer < 0) return;
                st.Pointer = -1;
                if (!st.Dragging) return;
                HoldPage(st);
                st.Dragging = false;
                if (st.Row.HasPointerCapture(pointer)) st.Row.ReleasePointer(pointer);
                var i = Nearest(st, st.Row.WorldToLocal(at).x);
                var tap = v.Board.Taps.FindIndex(t => t.Name == TapNames[i]);
                if (tap >= 0) v.Node.Tap(v.Board.Key, tap);
                Place(v, st);
            }

            static void HoldPage(State st)
            {
                if (st.Page != null && st.Page.scrollOffset != st.PageAt) st.Page.scrollOffset = st.PageAt;
            }

            static int Nearest(State st, float x)
            {
                var best = 0;
                for (var i = 1; i < st.Buttons.Length; i++)
                    if (Mathf.Abs(st.Buttons[i].layout.center.x - x) < Mathf.Abs(st.Buttons[best].layout.center.x - x)) best = i;
                return best;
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
                        if (i < 0) return;
                        found.Add(new KeyValuePair<Label, int>(l, i));
                        // Figma centres the slate's "no" with fixed margins (for its 54 px width), so "done" hung off to
                        // the right, and both sat right of the stone's front face. The label fills the face instead, with
                        // its text centred.
                        if (figma[i] == "no")
                        {
                            var f = SlateStoneFace;
                            l.style.left = Length.Percent(f.xMin * 100f);
                            l.style.right = Length.Percent((1f - f.xMax) * 100f);
                            l.style.top = Length.Percent(f.yMin * 100f);
                            l.style.bottom = Length.Percent((1f - f.yMax) * 100f);
                            l.style.width = StyleKeyword.Auto;
                            l.style.height = StyleKeyword.Auto;
                            l.style.marginLeft = 0f;
                            l.style.marginTop = 0f;
                            l.style.translate = new Translate(0f, 0f);
                            l.style.unityTextAlign = TextAnchor.MiddleCenter;
                        }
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
        /// Phone 13, my garden: a sand garden bigger than the screen (Resources/garden-world.png, drawn at 2 px per point;
        /// Figma's one-screen picture if it's missing) that you drag around in both directions, the pebbles moving with it.
        /// Each drawing kept is a pebble (one of Figma's two, picked at random per drawing). Pebbles take spots on a
        /// staggered grid over clear sand (never on the picture's rocks or their shadows), filled from the middle of the
        /// garden outwards. It opens with its pebbles centred on the screen (the middle while it's empty). A pebble opens its drawing.
        /// </summary>
        sealed class GardenDecorator : IBoardDecorator
        {
            const float PebbleScale = 0.86f, PxPerPoint = 2f;
            // Spot grid (points): spacing, side margins, and room for the header above and the hint and buttons below.
            const float StepX = 160f, StepY = 130f, Side = 80f, Top = 150f, Bottom = 130f, Sample = 4f;
            static readonly Vector2 OneScreen = new Vector2(402f, 874f);
            static readonly Vector2[] Native = { new Vector2(140f, 79f), new Vector2(150f, 85f) };

            readonly int[][] designs;
            readonly int[] backdrop;
            readonly int[][] hide;

            static bool loaded;
            static Texture2D worldArt;
            static List<Vector2> spots;

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            static void ResetStatics()
            {
                loaded = false;
                worldArt = null;
                spots = null;
            }

            sealed class State
            {
                public ScrollView Scroll;
                public VisualElement Ground, Backdrop;
                public Label Hint;
                public string HintText, Sig;
                public bool Dragged;
                /// <summary>Where the garden opens (the middle of its pebbles, the one pointed out, or the middle), in garden points.</summary>
                public Vector2 Focus;
            }

            /// <param name="backdrop">Figma's one-screen garden picture: hidden, the big garden picture replaces it.</param>
            public GardenDecorator(int[][] designs, int[] backdrop, params int[][] hide)
            {
                this.designs = designs;
                this.backdrop = backdrop;
                this.hide = hide;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    foreach (var d in designs) yield return d;
                    yield return backdrop;
                    foreach (var h in hide) yield return h;
                }
            }

            static Texture2D WorldArt()
            {
                if (!loaded)
                {
                    loaded = true;
                    worldArt = Resources.Load<Texture2D>("garden-world");
                }
                return worldArt;
            }

            static Vector2 WorldSize(Texture2D art) => art != null ? new Vector2(art.width, art.height) / PxPerPoint : OneScreen;

            /// <summary>Slot <paramref name="slot"/>'s pebble centre, in garden points.</summary>
            static Vector2 Spot(int slot)
            {
                var list = Spots();
                if (list.Count == 0) return OneScreen * 0.5f;
                var ring = slot / list.Count;
                return list[slot % list.Count] + new Vector2(40f, 30f) * ring;
            }

            /// <summary>
            /// The pebble spots: a staggered grid over the garden, centred on its middle, minus spots on the picture's rocks or shadows (anything
            /// clearly darker than the sand, from a small copy of the picture), nearest the middle first.
            /// </summary>
            static List<Vector2> Spots()
            {
                if (spots != null) return spots;
                var art = WorldArt();
                var world = WorldSize(art);
                bool[] dark = null;
                int sw = 0, sh = 0;
                if (art != null)
                {
                    sw = Mathf.Max(1, Mathf.RoundToInt(world.x / Sample));
                    sh = Mathf.Max(1, Mathf.RoundToInt(world.y / Sample));
                    var rt = RenderTexture.GetTemporary(sw, sh, 0, RenderTextureFormat.ARGB32);
                    Graphics.Blit(art, rt);
                    var previous = RenderTexture.active;
                    RenderTexture.active = rt;
                    var small = new Texture2D(sw, sh, TextureFormat.RGBA32, false);
                    small.ReadPixels(new Rect(0, 0, sw, sh), 0, 0);
                    small.Apply();
                    RenderTexture.active = previous;
                    RenderTexture.ReleaseTemporary(rt);
                    var px = small.GetPixels32();
                    UnityEngine.Object.Destroy(small);
                    var lum = new float[px.Length];
                    for (var i = 0; i < px.Length; i++) lum[i] = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f;
                    var sorted = (float[])lum.Clone();
                    Array.Sort(sorted);
                    var sand = sorted[sorted.Length / 2];
                    dark = new bool[px.Length];
                    for (var i = 0; i < px.Length; i++) dark[i] = lum[i] < sand - 0.12f;
                }
                var list = new List<Vector2>();
                // The grid is laid out from the middle of the garden, so the pebbles fill it evenly to both sides.
                var mid = world * 0.5f;
                var rowsUp = Mathf.FloorToInt((mid.y - Top) / StepY);
                var cols = Mathf.CeilToInt(mid.x / StepX) + 1;
                for (var row = -rowsUp; mid.y + row * StepY <= world.y - Bottom; row++)
                {
                    var y = mid.y + row * StepY;
                    var shift = (row & 1) != 0 ? StepX * 0.5f : 0f;
                    for (var k = -cols; k <= cols; k++)
                    {
                        var x = mid.x + shift + k * StepX;
                        if (x < Side || x > world.x - Side) continue;
                        var c = new Vector2(x, y);
                        if (dark == null || !Busy(dark, sw, sh, c)) list.Add(c);
                    }
                }
                list.Sort((a, b) =>
                {
                    var byDistance = (a - mid).sqrMagnitude.CompareTo((b - mid).sqrMagnitude);
                    return byDistance != 0 ? byDistance : Mathf.Atan2(a.y - mid.y, a.x - mid.x).CompareTo(Mathf.Atan2(b.y - mid.y, b.x - mid.x));
                });
                spots = list;
                return spots;
            }

            /// <summary>Whether a pebble (with a little room around it) at <paramref name="c"/> would sit on rock or shadow.</summary>
            static bool Busy(bool[] dark, int sw, int sh, Vector2 c)
            {
                int x0 = Mathf.FloorToInt((c.x - 75f) / Sample), x1 = Mathf.CeilToInt((c.x + 75f) / Sample);
                int y0 = Mathf.FloorToInt((c.y - 50f) / Sample), y1 = Mathf.CeilToInt((c.y + 50f) / Sample);
                int n = 0, hit = 0;
                for (var y = y0; y <= y1; y++)
                    for (var x = x0; x <= x1; x++)
                    {
                        n++;
                        if (x < 0 || y < 0 || x >= sw || y >= sh) continue;
                        // ReadPixels rows start at the bottom.
                        if (dark[(sh - 1 - y) * sw + x]) hit++;
                    }
                return hit > n * 0.03f;
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || v.Source == null || !(v.Get(backdrop) is VisualElement picture) || picture.hierarchy.parent == null) return;
                foreach (var p in designs)
                    if (v.Get(p) is VisualElement e) e.style.display = DisplayStyle.None;
                foreach (var p in hide)
                    if (v.Get(p) is VisualElement e) e.style.display = DisplayStyle.None;
                var art = WorldArt();
                var world = WorldSize(art);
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
                st.Ground = new VisualElement { name = "garden ground" };
                st.Ground.style.flexShrink = 0f;
                st.Ground.style.width = world.x;
                st.Ground.style.height = world.y;
                // The picture moves with the pebbles.
                st.Backdrop = new VisualElement { name = "garden backdrop", pickingMode = PickingMode.Ignore };
                var b = st.Backdrop.style;
                b.position = Position.Absolute;
                b.left = 0f;
                b.top = 0f;
                b.width = world.x;
                b.height = world.y;
                if (art != null) b.backgroundImage = new StyleBackground(art);
                else if (CopyOf(v, backdrop) is VisualElement copy)
                {
                    copy.style.position = Position.Absolute;
                    copy.style.left = 0f;
                    copy.style.top = 0f;
                    copy.style.width = world.x;
                    copy.style.height = world.y;
                    st.Backdrop.Add(copy);
                }
                st.Ground.Add(st.Backdrop);
                st.Scroll.Add(st.Ground);
                // In place of Figma's picture, behind the header fade, title, hint and buttons.
                var parent = picture.hierarchy.parent;
                parent.hierarchy.Insert(parent.hierarchy.IndexOf(picture) + 1, st.Scroll);
                picture.style.display = DisplayStyle.None;
                foreach (var part in v.Board.PhoneParts)
                    v.Get(part)?.Query<Label>().ForEach(l =>
                    {
                        if (st.Hint == null && l.text.StartsWith("tap a pebble", StringComparison.Ordinal)) st.Hint = l;
                    });
                st.HintText = st.Hint?.text;
                MousePan(st);
                EventCallback<GeometryChangedEvent> settle = null;
                settle = _ =>
                {
                    st.Scroll.UnregisterCallback(settle);
                    ScrollTo(st, st.Focus);
                };
                st.Scroll.RegisterCallback(settle);
                v.Data[this] = st;
                Refresh(v);
            }

            /// <summary>Scroll so that garden point <paramref name="p"/> is in the middle of the screen (or as near as the edges allow).</summary>
            /// <remarks>Waits for the garden's layout, and tries again while the scroll view hasn't taken the offset yet
            /// (it clamps to its scrollers' range, which can lag a frame behind the layout).</remarks>
            static void ScrollTo(State st, Vector2 p)
            {
                var tries = 0;
                void Go()
                {
                    var view = st.Scroll.contentViewport.layout.size;
                    var content = st.Scroll.contentContainer.layout.size;
                    if (view.x > 1f && view.y > 1f && content.x > 1f && content.y > 1f)
                    {
                        var max = Vector2.Max(Vector2.zero, content - view);
                        var want = new Vector2(Mathf.Clamp(p.x - view.x * 0.5f, 0f, max.x), Mathf.Clamp(p.y - view.y * 0.5f, 0f, max.y));
                        st.Scroll.scrollOffset = want;
                        if ((st.Scroll.scrollOffset - want).sqrMagnitude < 1f) return;
                    }
                    if (++tries < 60) st.Scroll.schedule.Execute(Go).ExecuteLater(16);
                }
                st.Scroll.schedule.Execute(Go);
            }

            /// <summary>A soft, pulsing halo behind the pebble just added, and a "just added" tag above it.</summary>
            static void PointOut(VisualElement ground, Rect r)
            {
                var halo = new VisualElement { name = "garden new", pickingMode = PickingMode.Ignore };
                var hs = halo.style;
                var w = r.width * 1.45f;
                var h = r.height * 1.7f;
                hs.position = Position.Absolute;
                hs.left = r.center.x - w * 0.5f;
                hs.top = r.center.y - h * 0.5f;
                hs.width = w;
                hs.height = h;
                hs.backgroundColor = new Color(Accent.r, Accent.g, Accent.b, 0.5f);
                SetBorder(hs, 3f, new Color(1f, 1f, 1f, 0.95f), Mathf.Max(w, h) * 0.5f);
                hs.transitionProperty = new List<StylePropertyName> { new StylePropertyName("scale") };
                hs.transitionDuration = new List<TimeValue> { new TimeValue(0.9f, TimeUnit.Second) };
                hs.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseInOutSine) };
                var big = false;
                halo.schedule.Execute(() =>
                {
                    big = !big;
                    halo.style.scale = new Scale(Vector2.one * (big ? 1.12f : 1f));
                }).Every(900);
                ground.Add(halo);

                var tag = new Label("just added") { name = "garden new tag", pickingMode = PickingMode.Ignore };
                var ts = tag.style;
                ts.position = Position.Absolute;
                ts.width = 110f;
                ts.left = r.center.x - 55f;
                ts.top = r.center.y - h * 0.5f - 34f;
                ts.fontSize = 14f;
                ts.color = InkColor;
                ts.unityTextAlign = TextAnchor.MiddleCenter;
                ts.paddingTop = 5f;
                ts.paddingBottom = 5f;
                ts.backgroundColor = Color.white;
                SetBorder(ts, 0f, Color.white, 14f);
                Player?.SetUiFont(tag);
                ground.Add(tag);
            }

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
                var pointOut = v.Node.B("garden_highlight") ? v.Node.S("garden_new") : string.Empty;
                sig.Append('|').Append(pointOut);
                if (sig.ToString() == st.Sig) return;
                var first = st.Sig == null;
                st.Sig = sig.ToString();

                st.Ground.Clear();
                st.Ground.Add(st.Backdrop);
                st.Focus = WorldSize(WorldArt()) * 0.5f;
                var pointed = false;
                var bounds = Rect.zero;
                var any = false;
                for (var i = 0; i < garden.Count; i++)
                {
                    var d = garden[i];
                    var pebble = CopyOf(v, designs[d.design & 1]);
                    if (pebble == null) continue;
                    var size = Native[d.design & 1] * PebbleScale;
                    var c = Spot(d.slot);
                    var r = new Rect(c.x - size.x * 0.5f, c.y - size.y * 0.5f, size.x, size.y);
                    var ps = pebble.style;
                    ps.display = DisplayStyle.Flex;
                    ps.position = Position.Absolute;
                    ps.left = r.x;
                    ps.top = r.y;
                    ps.width = r.width;
                    ps.height = r.height;
                    if (d.flip) ps.scale = new Scale(new Vector2(-1f, 1f));
                    // Opens with the pebbles centred on the screen, or on the one pointed out as just added.
                    bounds = !any ? r : Rect.MinMaxRect(Mathf.Min(bounds.xMin, r.xMin), Mathf.Min(bounds.yMin, r.yMin),
                        Mathf.Max(bounds.xMax, r.xMax), Mathf.Max(bounds.yMax, r.yMax));
                    any = true;
                    if (d.id == pointOut)
                    {
                        PointOut(st.Ground, r);
                        st.Focus = c;
                        pointed = true;
                    }
                    pebble.name = "pebble: " + d.id;
                    SetPicking(pebble, true);
                    var id = d.id;
                    pebble.RegisterCallback<ClickEvent>(e =>
                    {
                        e.StopPropagation();
                        if (!st.Dragged) v.Node.OpenDrawing(id);
                    });
                    st.Ground.Add(pebble);
                }
                if (!pointed && any) st.Focus = bounds.center;
                if (!first && pointed) ScrollTo(st, st.Focus);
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
                // A card taller than the rest (a long prompt) makes the others in its row as tall.
                grid.style.alignItems = Align.Stretch;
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
                    FitCard(card, card.Q<Label>());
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

        /// <summary>
        /// A garden card copied from Figma's fixed 166 px one: at least that tall, but taller when a long prompt wraps, so
        /// the caption never runs out of the bottom of the card.
        /// </summary>
        static void FitCard(VisualElement card, Label caption)
        {
            var h = card.style.height;
            if (h.keyword == StyleKeyword.Undefined) card.style.minHeight = h.value;
            card.style.height = StyleKeyword.Auto;
            if (caption != null) caption.style.height = StyleKeyword.Auto;
        }

        /// <summary>A one-off layout change on one device's side of a board.</summary>
        sealed class TweakDecorator : IBoardDecorator
        {
            readonly bool phone;
            readonly int[][] paths;
            readonly Action<BoardView> attach;

            public TweakDecorator(bool phone, int[][] paths, Action<BoardView> attach)
            {
                this.phone = phone;
                this.paths = paths;
                this.attach = attach;
            }

            public IEnumerable<int[]> Paths => paths;

            public void Attach(BoardView v)
            {
                if (v.IsPhone == phone) attach(v);
            }

            public void Refresh(BoardView v) { }
        }

        /// <summary>Phone: hides a Figma button found by its label.</summary>
        sealed class HideButtonDecorator : IBoardDecorator
        {
            readonly string label;

            public HideButtonDecorator(string label) => this.label = label;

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
                        if (l.text == label && l.parent != null) l.parent.style.display = DisplayStyle.None;
                    });
            }

            public void Refresh(BoardView v) { }
        }
    }
}
