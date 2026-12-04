#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Linq;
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
        /// <summary>A stand-in prompt bank, so the test can tell the four pebbles' prompts apart.</summary>
        /// <summary>The bank's longest prompt, to see that a long prompt fits wherever it shows.</summary>
        const string LongPrompt = "draw your favorite animal celebrating its birthday";
        static readonly string[] TestPrompts = { "draw a test prompt 1", "draw a test prompt 2", "draw a test prompt 3", "draw a test prompt 4",
            "draw a test prompt 5", "draw a test prompt 6", "draw a test prompt 7", "draw a test prompt 8" };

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
            int WelcomeStep() => int.TryParse(phone.S("welcome_step"), out var step) ? step : 0;

            for (var t = 0f; t < 6f && !slate.Connected; t += Time.unscaledDeltaTime) yield return null;
            Check(slate.Connected && phone.Connected, "slate connects to the phone over TCP");
            Check(phone.S("days") == PebbleNode.Stones().Count.ToString(), $"milestones are the stones kept on this device, not reset at launch ({phone.S("days")})");
            Check(PebbleNudge.FireTime(10 * 60, true, (22 * 60, 8 * 60), (9 * 60, 17 * 60)) == 17 * 60
                  && PebbleNudge.FireTime(23 * 60, true, (22 * 60, 8 * 60), (8 * 60, 17 * 60)) == 17 * 60
                  && PebbleNudge.FireTime(19 * 60, true, (22 * 60, 8 * 60), (9 * 60, 17 * 60)) == 19 * 60
                  && PebbleNudge.FireTime(10 * 60, false, (22 * 60, 8 * 60), (9 * 60, 17 * 60)) == 10 * 60,
                "a nudge in work hours waits for work to end; one that leaves sleep straight into work waits for both");
            Check(PebbleNudge.FireHour(19, true, 22, 8) == 19 && PebbleNudge.FireHour(23, true, 22, 8) == 8 && PebbleNudge.FireHour(2, true, 22, 8) == 8
                  && PebbleNudge.FireHour(23, false, 22, 8) == 23 && PebbleNudge.FireHour(13, true, 12, 14) == 14 && PebbleNudge.FireHour(22, true, 22, 22) == 22
                  && PebbleNudge.Clock(0) == "12am" && PebbleNudge.Clock(12) == "12pm" && PebbleNudge.Clock(19) == "7pm"
                  && PebbleNudge.Clock(19, 5) == "7:05 pm" && PebbleNudge.Clock(0, 0) == "12:00 am" && PebbleNudge.Clock(12, 30) == "12:30 pm",
                "the nudge moves to the end of quiet hours when it falls inside them (across midnight too)");
            // The slate starts asleep: dark, "tap to wake", and not yet introduced to the phone.
            yield return Wait(1f);
            var sleepScreen = slate.Views.Count > 0 ? slate.Views[0].Screen.Q("pebble-sleep") : null;
            Check(!slate.SlateAwake && sleepScreen != null && sleepScreen.style.display.value == DisplayStyle.Flex && phone.Slates.Count == 0,
                $"the slate starts asleep and the phone doesn't list it yet ({phone.Slates.Count} listed)");
            Click(sleepScreen);
            Check(slate.SlateAwake, "tapping the sleeping slate wakes it");
            yield return Until(() => phone.Slates.Count == 1, 3f);
            yield return Wait(0.6f);
            Check(sleepScreen != null && sleepScreen.style.display.value == DisplayStyle.None, "the sleep screen fades away");
            Check(phone.Slates.Count == 1 && phone.Slates[0].Device == SystemInfo.deviceName,
                $"phone lists the slate by its device name ({(phone.Slates.Count > 0 ? phone.Slates[0].Device : "none")})");

            // A second iPad: listed too, and left on "not connected" once the phone pairs with the first.
            var others = new Dictionary<string, Board>();
            foreach (var b in phone.AllBoards) others[b.Key] = b;
            var second = new PebbleNode(others, PebbleNode.Kind.Client, "slate-b", "127.0.0.1") { IdOverride = "test-second-ipad", DeviceOverride = "second iPad" };
            second.WakeSlate();
            var ticking = true;
            player.StartCoroutine(TickWhile(second, () => ticking));
            yield return Until(() => phone.Slates.Count == 2, 4f);
            Check(phone.Slates.Count == 2 && phone.Slates[1].Device == "second iPad", $"a second iPad shows up as a second slate ({phone.Slates.Count})");

            var savedStones = PlayerPrefs.HasKey(PebbleNode.StonesKey) ? PlayerPrefs.GetString(PebbleNode.StonesKey) : null;
            var savedOldDays = PlayerPrefs.HasKey(PebbleNode.OldDaysKey) ? PlayerPrefs.GetString(PebbleNode.OldDaysKey) : null;
            var savedGarden = System.IO.File.Exists(PebbleNode.GardenPath) ? System.IO.File.ReadAllText(PebbleNode.GardenPath) : null;
            var savedSlates = PlayerPrefs.HasKey(PebbleNode.MySlatesKey) ? PlayerPrefs.GetString(PebbleNode.MySlatesKey) : null;
            var savedWelcomed = PlayerPrefs.HasKey(PebbleHifi.WelcomedKey) ? PlayerPrefs.GetInt(PebbleHifi.WelcomedKey) : (int?)null;
            var savedNudgePrefs = new Dictionary<string, string>();
            foreach (var k in PebbleNudge.SavedKeys)
                savedNudgePrefs[k] = PlayerPrefs.HasKey("pebble.settings." + k) ? PlayerPrefs.GetString("pebble.settings." + k) : null;
            var savedKept = new Dictionary<string, string>();
            foreach (var k in PebbleNode.KeptVars)
                savedKept[k] = PlayerPrefs.HasKey(PebbleNode.KeptPrefix + k) ? PlayerPrefs.GetString(PebbleNode.KeptPrefix + k) : null;
            // First time: the tutorial shows over home after the welcome screen. The test starts from the defaults (its own
            // taps set the timer, the shared garden and the rest; this machine's are put back after).
            PlayerPrefs.DeleteKey(PebbleHifi.WelcomedKey);
            PebbleNode.ForgetKept();
            phone.Command("restart");
            phone.Command("day clear");
            phone.Command("slates forget");
            Check(phone.Garden.Count == 0 && phone.S("days") == "0", "start over: an empty garden and no stones");
            phone.Command("set short_timers true");
            yield return Wait(0.6f);
            Check(slate.Board == "00-loading" && slate.B("short_timers"), "restart and variables reach the slate");

            // The welcome screen: a tap on the phone ripples across it, then goes on (after the ripple) with a fade.
            {
                var welcomeScreen = phone.Views[0].Current?.Layer;
                var phonePart = welcomeScreen?.Q("welcome ripple")?.parent;
                Check(phonePart != null, "the welcome screen has its ripple layer");
                if (phonePart != null)
                {
                    var c = phonePart.worldBound.center;
                    Pointer(phonePart, EventType.MouseDown, c);
                    Pointer(phonePart, EventType.MouseUp, c);
                    using (var click = ClickEvent.GetPooled())
                    {
                        click.target = phonePart;
                        phonePart.SendEvent(click);
                    }
                    yield return Wait(0.3f);
                    Check(phone.Board == "00-loading", "a tap on the welcome screen ripples first, staying put for a moment");
                    yield return Shot("welcome-ripple");
                    yield return Until(() => phone.Board != "00-loading", 2f);
                    Check(phone.Board == "01-home--not-connected" && WelcomeStep() == 1,
                        $"then it goes on, to home with the first-time tutorial ({phone.Board}, step {WelcomeStep()})");
                }
            }

            // The first-time tutorial: welcome, slate, daily nudge and quiet hours, a first milestone, done.
            {
                yield return Wait(0.5f);
                var tour = FindNamed(phone, "welcome");
                Check(tour != null && tour.resolvedStyle.display == DisplayStyle.Flex && FindLabel(phone, l => l.text == "welcome to pebble.") != null
                      && Pickable(phone, Element(phone, "welcome: next")), "the first time, a tutorial opens over home: 'welcome to pebble.'");
                yield return Shot("welcome-1");
                Tap(phone, "welcome: next", Check);
                yield return Wait(0.3f);
                Check(WelcomeStep() == 2 && FindLabel(phone, l => l.text == "set up your slate") != null && FindLabel(phone, l => l.text == "connect my slate") != null,
                    "step 2 sets up the slate");
                yield return Shot("welcome-2");
                Tap(phone, "welcome: later", Check);
                yield return Wait(0.3f);
                Check(WelcomeStep() == 3 && FindLabel(phone, l => l.text == "a daily nudge") != null, "'later' skips to the daily nudge");
                if (phone.B("nudge_off")) Tap(phone, "welcome: nudge switch", Check);
                yield return Wait(0.2f);
                // The nudge's time: the same wheels as settings.
                Tap(phone, "welcome: time nudge", Check);
                yield return Wait(0.3f);
                var welcomeSheet = FindNamed(phone, "welcome time sheet");
                var wheelHours = welcomeSheet?.Q<PebbleHifi.TimeWheel>("wheel: hour");
                var wheelMinutes = welcomeSheet?.Q<PebbleHifi.TimeWheel>("wheel: minute");
                var wheelHalves = welcomeSheet?.Q<PebbleHifi.TimeWheel>("wheel: am pm");
                Check(welcomeSheet != null && wheelHours != null && wheelMinutes != null && wheelHalves != null && FindLabel(phone, l => l.text == "daily nudge") != null,
                    "step 3: the nudge's time opens hour, minute and am/pm wheels, as in settings");
                yield return Shot("welcome-3-wheels");
                if (wheelHours != null && wheelMinutes != null && wheelHalves != null)
                {
                    wheelHours.Pick(7);
                    wheelMinutes.Pick(45);
                    wheelHalves.Pick(1);
                }
                yield return Wait(0.3f);
                Tap(phone, "welcome: time done", Check);
                yield return Wait(0.3f);
                Check(!phone.B("nudge_off") && PebbleNudge.NudgeHour(phone) == 20 && PebbleNudge.MinuteOf(phone, "nudge_minute") == 45
                      && PlayerPrefs.GetString("pebble.settings.nudge_hour") == "20" && FindLabel(phone, l => l.text == "8:45 pm") != null
                      && FindNamed(phone, "welcome time sheet") == null,
                    $"the wheels set the nudge to 8:45 pm, shown and saved ({PebbleNudge.Clock(PebbleNudge.NudgeHour(phone), PebbleNudge.MinuteOf(phone, "nudge_minute"))})");
                if (phone.B("quiet_hours_off")) Tap(phone, "welcome: quiet switch", Check);
                yield return Wait(0.3f);
                Tap(phone, "welcome: time work to", Check);
                yield return Wait(0.3f);
                if (wheelHours != null && wheelMinutes != null && wheelHalves != null)
                {
                    wheelHours.Pick(5);
                    wheelMinutes.Pick(30);
                    wheelHalves.Pick(1);
                }
                yield return Wait(0.3f);
                Tap(phone, "welcome: time backdrop", Check);
                yield return Wait(0.3f);
                Check(!phone.B("quiet_hours_off") && PebbleNudge.WorkTo(phone) == 18 && PebbleNudge.MinuteOf(phone, "work_to_minute") == 30
                      && FindLabel(phone, l => l.text == "sleep") != null && FindLabel(phone, l => l.text == "work") != null && FindLabel(phone, l => l.text == "6:30 pm") != null,
                    "quiet hours on: sleep and work times, each set with the wheels (work now ends 6:30 pm)");
                yield return Shot("welcome-3");
                Tap(phone, "welcome: next", Check);
                yield return Wait(0.3f);
                {
                    // Step 4: a first milestone, typed in, then "set this milestone?" with ✕ and ✓.
                    var field = FindNamed(phone, "milestone number") as TextField;
                    Check(WelcomeStep() == 4 && field != null && field.focusController?.focusedElement != field
                          && FindLabel(phone, l => l.text == "your first milestone") != null && FindLabel(phone, l => l.text.Contains("can't be changed")) != null
                          && FindLabel(phone, l => l.text.Contains("how many more drawings you'll do from now")) != null && FindLabel(phone, l => l.text == "set milestone") != null,
                        "step 4: a number box for the first milestone (not focused, so no keyboard yet), and that it counts from now and can't be changed");
                    Tap(phone, "welcome: next", Check);
                    yield return Wait(0.2f);
                    Check(WelcomeStep() == 4 && !phone.B("goal_confirm") && phone.S("goal_error").Length > 0 && FindLabel(phone, l => l.text == phone.S("goal_error")) != null,
                        $"'set milestone' with nothing typed says what to type ({phone.S("goal_error")})");
                    if (field != null) field.value = "45";
                    yield return Wait(0.1f);
                    Check(phone.S("goal_draft") == "30" && field?.value == "30" && phone.S("goal_error").StartsWith("30 is the most"),
                        $"typing 45 stops at 30 ({field?.value}: {phone.S("goal_error")})");
                    if (field != null) field.value = "10";
                    yield return Wait(0.1f);
                    Tap(phone, "welcome: next", Check);
                    yield return Wait(0.4f);
                    Check(phone.B("goal_confirm") && FindLabel(phone, l => l.text == "set this milestone?") != null
                          && FindLabel(phone, l => l.text.StartsWith("10 more drawings, counted from now")) != null && FindNamed(phone, "welcome milestone yes") != null
                          && FindNamed(phone, "welcome milestone back")?.Q("confirm cross") != null,
                        "'set milestone' asks 'set this milestone?' first, with ✕ and ✓");
                    yield return Shot("welcome-4");
                    Tap(phone, "welcome: milestone no", Check);
                    yield return Wait(0.2f);
                    Check(!phone.B("goal_confirm") && WelcomeStep() == 4 && phone.S("milestones") == string.Empty, "✕ goes back to the number without setting it");
                    Tap(phone, "welcome: next", Check);
                    yield return Wait(0.2f);
                    Tap(phone, "welcome: milestone yes", Check);
                    yield return Wait(0.3f);
                    Check(WelcomeStep() == 5 && phone.S("milestones") == phone.S("days") + ":10", $"✓ sets it, 10 more from now ({phone.S("milestones")}), and goes on");
                }
                Check(WelcomeStep() == 5 && FindLabel(phone, l => l.text == "you're all set") != null, "step 5: all set");
                yield return Shot("welcome-5");
                Tap(phone, "welcome: next", Check);
                yield return Wait(0.4f);
                Check(WelcomeStep() == 0 && PlayerPrefs.GetInt(PebbleHifi.WelcomedKey, 0) == 1 && FindNamed(phone, "welcome") == null
                      && phone.Board == "01-home--not-connected", "'done' closes it for good (no slate yet, so it stays home)");
                phone.Set("milestones", string.Empty);
            }
            phone.Command("jump 00-loading");
            yield return Until(() => phone.Board == "00-loading" && slate.Board == "00-loading", 3f);

            // The slate's taps go to the phone, which owns the flow.
            Tap(slate, "tap anywhere", Check);
            yield return Until(() => phone.Board == "01-home--not-connected" && slate.Board == phone.Board, 3f);
            Check(phone.Board == "01-home--not-connected" && slate.Board == phone.Board && WelcomeStep() == 0,
                "slate tap navigates both devices (00 -> 01); the tutorial doesn't come back");
            yield return Wait(0.3f);
            var pick = Element(phone, "tile: pick a prompt");
            var garden = Element(phone, "tile: my garden");
            Check(pick != null && garden != null && pick.worldBound.yMax <= garden.worldBound.yMin,
                "home puts 'pick a prompt' above the four tiles");
            {
                // The rows spread evenly: the same space above the first (from the header's line), between them and below
                // the last (to the footer).
                var box = pick?.parent;
                var page = box?.parent;
                var at = page?.IndexOf(box) ?? -1;
                if (box != null && box.childCount >= 3 && at >= 1 && at + 2 < page.childCount)
                {
                    var rows = box.Children().Select(r => r.worldBound).ToList();
                    var gaps = new List<float> { rows[0].yMin - page[0].worldBound.yMax };
                    for (var i = 1; i < rows.Count; i++) gaps.Add(rows[i].yMin - rows[i - 1].yMax);
                    gaps.Add(page[at + 2].worldBound.yMin - rows[rows.Count - 1].yMax);
                    var unit = pick[0].worldBound.height;
                    Check(gaps.Min() > unit * 0.3f && gaps.Max() - gaps.Min() < unit * 0.05f,
                        $"home's rows spread evenly between the header and the footer ({string.Join(", ", gaps.Select(g => (g / unit * 128f).ToString("0")))} pt)");
                }
                else Check(false, "home's rows spread evenly (layout not found)");
            }
            Tap(phone, "btn: slate status", Check);
            yield return Until(() => phone.Board == "22-slate---timer", 3f);
            Check(phone.Board == "22-slate---timer", "the home screen's 'slate not connected' pill opens settings");
            phone.Command("jump 01-home--not-connected");
            yield return Until(() => phone.Board == "01-home--not-connected", 3f);
            yield return Wait(0.3f);

            Tap(phone, "tile: pick a prompt", Check);
            yield return Wait(0.5f);
            Tap(phone, "btn: connect slate", Check);
            yield return Wait(0.5f);
            yield return Wait(0.3f);
            Check(FindLabel(phone, l => l.text.StartsWith("second iPad ·")) != null && FindLabel(phone, l => l.text.StartsWith("2 slates nearby")) != null,
                "the connect screen shows a card per slate");
            {
                var guide = FindNamed(phone, "connect guide");
                var wake = FindNamed(phone, "connect step 1");
                var pairStep = FindNamed(phone, "connect step 2");
                var firstCard = Element(phone, "btn: slate card");
                Check(guide != null && wake != null && pairStep != null && FindLabel(phone, l => l.text == "wake your slate") != null
                      && firstCard != null && guide.worldBound.yMax <= firstCard.worldBound.yMin
                      && pairStep.resolvedStyle.opacity > 0.9f && wake.resolvedStyle.opacity < 0.9f,
                    "the connect screen has the two-step guide above the slates, with 'pair it' as the step to do");
            }
            Check(FindLabel(phone, l => l.text == DateTime.Now.ToString("h:mm") || l.text == DateTime.Now.AddMinutes(-1).ToString("h:mm")) != null,
                "the phone's status bar shows the real time, not Figma's 3:00");
            Tap(phone, "btn: slate card", Check);
            yield return Wait(0.4f);
            var card = FindLabel(phone, l => l.text.StartsWith(SystemInfo.deviceName + " ·"))?.parent?.parent;
            var blue = card != null && card.resolvedStyle.backgroundColor.b > 0.8f && card.resolvedStyle.backgroundColor.r < 0.6f;
            Check(phone.SelectedSlate == phone.Slates[0].Id && blue, "tapping a slate selects it and turns its card blue");
            {
                var other = FindLabel(phone, l => l.text.StartsWith("second iPad ·"));
                var mine = FindLabel(phone, l => l.text.StartsWith(SystemInfo.deviceName + " ·"));
                Check(other != null && mine != null && other.resolvedStyle.color.r < 0.25f && mine.resolvedStyle.color.r < 0.25f,
                    "slate cards' text is black, on the white card and the blue (selected) one");
            }
            yield return Shot("connect-selected");
            // Pairing asks the slate first: a confirmation with the phone's name. "Not now" leaves things as they were.
            Tap(phone, "btn: pair with this slate", Check);
            yield return Wait(0.6f);
            Check(phone.Board == "02-connect" && !phone.B("paired") && slate.PairAsked && !second.PairAsked
                && FindLabel(slate, l => l.text == $"pair with {SystemInfo.deviceName}?") != null,
                "pairing asks the slate to confirm, showing the phone's name");
            yield return Shot("pair-prompt");
            Click(FindNamed(slate, "slate: not now"));
            yield return Wait(0.6f);
            Check(!phone.B("paired") && phone.Board == "02-connect" && !slate.PairAsked && FindLabel(phone, l => l.text.Contains("said not now")) != null,
                "'not now' on the slate leaves the phone unpaired");
            Tap(phone, "btn: pair with this slate", Check);
            yield return Until(() => slate.PairAsked, 2f);
            Click(FindNamed(slate, "slate: pair"));
            yield return Until(() => slate.Board == "03-connected" && second.Board == "01-home--not-connected", 3f);
            Check(slate.Board == "03-connected" && slate.B("paired"), "pairing sets 'paired' on the slate");
            Check(second.Board == "01-home--not-connected" && !second.B("paired") && phone.PairedSlate == phone.Slates[0].Id,
                $"only the selected slate pairs; the other stays on 'not connected' ({second.Board})");
            ticking = false;
            second.Dispose();
            yield return Until(() => phone.Slates.Count == 1, 3f);
            yield return Wait(0.5f);
            yield return Shot("connected");
            Check(FindLabel(phone, l => l.text == "go to settings") != null, "after a first connect from home, 'connected!' says 'go to settings'");

            Tap(phone, "btn: take me home", Check);
            yield return Until(() => phone.Board == "22-slate---timer", 3f);
            Check(phone.Board == "22-slate---timer", "and it goes to settings");
            phone.Command("jump 04-home");
            yield return Until(() => phone.Board == "04-home", 3f);
            yield return Wait(0.3f);
            {
                var pill = FindLabel(phone, l => l.text == "slate connected");
                var tagline = FindLabel(phone, l => l.text == "a few minutes is plenty.");
                Check(pill != null && pill.resolvedStyle.color.r < 0.25f && (tagline == null || tagline.resolvedStyle.display == DisplayStyle.None),
                    "the home screen has no 'a few minutes is plenty.', and its 'slate connected' pill is black text");
            }
            Tap(phone, "btn: slate status", Check);
            yield return Until(() => phone.Board == "22-slate---timer", 3f);
            Check(phone.Board == "22-slate---timer", "the home screen's 'slate connected' pill opens settings");
            phone.Command("jump 04-home");
            yield return Until(() => phone.Board == "04-home", 3f);
            yield return Wait(0.3f);
            Tap(phone, "tile: pick a prompt", Check);
            yield return null;
            yield return null;
            var pushIn = phone.Views[0].Current?.Layer.resolvedStyle.translate.x ?? 0f;
            Check(pushIn > 1f, $"a tap pushes the phone's next screen in from the right ({pushIn:0} px in)");
            yield return Shot("push-mid");
            yield return Until(() => slate.Board == "05-pick-a-prompt", 2f);
            yield return null;
            var slateShift = slate.Views[0].Current?.Layer.resolvedStyle.translate.x ?? 1f;
            Check(Mathf.Abs(slateShift) < 0.5f, $"the slate's unchanged 'connected!' screen doesn't slide ({slateShift:0} px)");
            yield return Wait(0.5f);
            Check(Mathf.Abs(phone.Views[0].Current?.Layer.resolvedStyle.translate.x ?? 1f) < 0.5f, "the push lands the new screen in place");
            {
                var pickCells = new[] { 1, 2, 3, 4 }.Select(i => Element(phone, "btn: pebble " + i)).ToArray();
                var pickScreen = phone.Views[0].Screen.worldBound;
                var zigZag = pickCells.All(c => c != null);
                for (var i = 0; zigZag && i < pickCells.Length; i++)
                {
                    var c = pickCells[i].worldBound;
                    zigZag &= (i % 2 == 0 ? c.center.x < pickScreen.center.x : c.center.x > pickScreen.center.x)
                              && (i == 0 || c.center.y > pickCells[i - 1].worldBound.center.y + 40f)
                              && Pickable(phone, pickCells[i]);
                }
                Check(zigZag && pickCells[3].worldBound.yMax > pickScreen.yMin + pickScreen.height * 0.8f,
                    "pick a prompt's pebbles zig-zag down the screen, each still tappable");
                Check(FindLabel(phone, l => l.text == "there is no wrong pebble.") != null, "pick a prompt says 'there is no wrong pebble.'");
                var promptFade = FindNamed(phone, "prompt fade");
                var tint = promptFade?.resolvedStyle.unityBackgroundImageTintColor ?? Color.white;
                Check(promptFade != null && Mathf.Abs(tint.r - PebbleHifi.PromptBrown.r) < 0.02f && Mathf.Abs(tint.b - PebbleHifi.PromptBrown.b) < 0.02f,
                    $"pick a prompt's top fade is brown, not white ({tint})");
                yield return Shot("pick-a-prompt");
            }
            // The prompt bank: a published Google Sheet's CSV, then four different prompts a day, one per pebble.
            {
                var parsed = PebblePrompts.Parse("\uFEFFid,prompt,notes\r\n1,draw a cat,\r\n2,\"draw a dog, but tiny\",x\r\n3,,\r\n4,Draw a cat,again\n5,\"draw a \"\"brave\"\" snail\",\n");
                Check(parsed.Count == 3 && parsed[0] == "draw a cat" && parsed[1] == "draw a dog, but tiny" && parsed[2] == "draw a \"brave\" snail",
                    $"the prompt sheet's CSV reads its 'prompt' column: quoted commas and quotes kept, blanks and repeats dropped ({string.Join(" | ", parsed)})");
                var plain = PebblePrompts.Parse("Draw a moon\ndraw a sun");
                Check(plain.Count == 2 && plain[0] == "draw a moon" && plain[1] == "draw a sun", "a sheet with no 'prompt' header uses its first column, lowercased like the app");
                Check(PebbleHifi.ShortPrompt("draw a muscular butterfly") == "muscular butterfly" && PebbleHifi.ShortPrompt("draw an alien doing a handstand") == "alien doing a handstand"
                      && PebbleHifi.ShortPrompt("draw your dream house") == "your dream house", "garden captions drop 'draw' and 'a'/'an' from the prompt");
                Check(PebblePrompts.Parse("<!DOCTYPE html><html>sign in</html>").Count == 0, "Google's sign-in page (sheet not published) gives no prompts");
                var builtIn = PebblePrompts.Bank.Count;
                Check(builtIn > 0, $"the app has a prompt bank before any download ({PebblePrompts.Status})");
                PebblePrompts.Use(TestPrompts, "test");
                var today = Enumerable.Range(0, 4).Select(i => PebblePrompts.ForPebble(i, phone.Now)).ToList();
                var tomorrow = Enumerable.Range(0, 4).Select(i => PebblePrompts.ForPebble(i, phone.Now.AddDays(1))).ToList();
                var later = Enumerable.Range(0, 4).Select(i => PebblePrompts.ForPebble(i, phone.Now.Date.AddHours(23))).ToList();
                Check(today.Distinct().Count() == 4 && today.SequenceEqual(later) && today.Concat(tomorrow).Distinct().Count() == 8,
                    $"each pebble hides its own prompt all day, and tomorrow's four are new until the bank runs out ({string.Join(", ", today)})");
            }
            Tap(phone, "btn: pebble 3", Check);
            yield return Wait(0.8f);
            {
                var arrow = Element(phone, "btn: back");
                var title = FindLabel(phone, l => l.text == "nice pick.");
                Check(arrow != null && title != null && Pickable(phone, arrow) && arrow.worldBound.xMax <= title.worldBound.xMin + 1f,
                    "'nice pick.' has a back arrow before its title");
            }
            yield return Shot("nice-pick");
            Tap(phone, "btn: back", Check);
            yield return Until(() => phone.Board == "05-pick-a-prompt", 3f);
            Check(phone.Board == "05-pick-a-prompt", "the back arrow on 'nice pick.' returns to pick a prompt");
            yield return null;
            yield return null;
            {
                var screen = phone.Views[0].Screen;
                var back = phone.Views[0].Current?.Layer;
                var leaving = screen.Children().FirstOrDefault(c => c != back && c.ClassListContains("pebble-board"));
                var under = back == null ? 1f : Mathf.Abs(back.resolvedStyle.translate.x);
                var outX = leaving?.resolvedStyle.translate.x ?? 0f;
                Check(back != null && leaving != null && under < 0.5f && outX > 1f && screen.IndexOf(leaving) > screen.IndexOf(back),
                    $"going back slides the screen out to the right over the one underneath (out {outX:0} px, underneath {under:0} px)");
            }
            yield return Wait(0.4f);
            Tap(phone, "btn: pebble 3", Check);
            yield return Wait(0.8f);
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
            var pickedPrompt = PebblePrompts.ForPebble(2, phone.Now);
            Check(phone.S(PebbleNode.PromptVar) == pickedPrompt && slate.S(PebbleNode.PromptVar) == pickedPrompt,
                $"picking pebble 3 picks its prompt, and the slate gets it ('{slate.S(PebbleNode.PromptVar)}')");
            yield return Wait(0.5f);
            var holder = Element(slate, "btn: pebble");
            VisualElement art = null;
            var showing = 0;
            if (holder != null)
                foreach (var c in holder.Children())
                    if (c.resolvedStyle.display == DisplayStyle.Flex)
                    {
                        showing++;
                        art = c;
                    }
            // Layout snaps to physical pixels, so a scaled-down Game view can be a few units off (179.9x261.5 and
            // 182.1x261.2 have both been seen); 3% still tells pebble 3 (180x260) from 1, 2 and 4.
            Check(showing == 1 && art != null && Mathf.Abs(art.layout.width - 180f) < 6f && Mathf.Abs(art.layout.height - 260f) < 6f,
                $"the slate's pebble button shows the picked pebble 3 at 180x260 ({showing} shown, {(art == null ? "none" : art.layout.size.ToString())})");
            Check(FindLabel(slate, l => l.text == pickedPrompt) != null && FindLabel(slate, l => l.text.Contains(PebbleNode.Prompt)) == null,
                "the slate shows pebble 3's prompt, not Figma's sample");
            Check(FindLabel(slate, l => l.text == "tap anywhere to start drawing") != null, "the slate says to tap anywhere to start");
            yield return Shot("prompt-pebble");
            yield return LongPromptShot(phone, slate, "long-prompt-slate", Check);

            Tap(slate, "tap anywhere to start", Check);
            yield return Until(() => phone.Board == PebbleNode.DrawingBoard && slate.TimerOn, 3f);
            Check(phone.Board == PebbleNode.DrawingBoard && slate.Board == PebbleNode.DrawingBoard, "a tap anywhere on the slate starts drawing (08)");
            yield return Wait(0.4f);
            var timerLabel = FindLabel(phone, l => l.text.Length > 0 && char.IsDigit(l.text[0]) && l.text.Contains(":") && l.resolvedStyle.fontSize > 60f);
            var phoneScreen = phone.Views[0].Screen.worldBound;
            Check(timerLabel != null && Mathf.Abs(timerLabel.worldBound.center.x - phoneScreen.center.x) < 4f && timerLabel.resolvedStyle.unityTextAlign == TextAnchor.MiddleCenter,
                "the phone's countdown is centred");
            Check(FindLabel(phone, l => l.text == "done early") != null && FindLabel(phone, l => l.text == "+ 2 min") == null,
                "while drawing, the phone only has 'done early'");
            Check(phone.TimerOn && Mathf.Abs(phone.TimerTotal - 30f) < 0.5f, $"short 3-min timer runs for 30 s (total {phone.TimerTotal:0.0})");
            Check(slate.TimerOn && Mathf.Abs(slate.TimerLeft - phone.TimerLeft) < 1.5f, "slate shows the phone's countdown");

            foreach (var s in Smiley()) slate.AddStroke(s);
            yield return Wait(0.5f);
            Check(phone.Strokes.Count == 4, $"4 slate strokes reach the phone (phone has {phone.Strokes.Count})");
            slate.Undo();
            yield return Wait(0.5f);
            Check(phone.Strokes.Count == 3 && slate.Strokes.Count == 3, "undo on the slate removes the stroke on both");
            Check(slate.CanRedo && FindNamed(slate, "slate: redo") != null, "the slate has a redo next to undo");
            slate.Redo();
            yield return Wait(0.5f);
            Check(phone.Strokes.Count == 4 && slate.Strokes.Count == 4 && !slate.CanRedo, "redo puts the stroke back on both");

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
            // Tools beside undo and redo: pencil, eraser and paint bucket.
            {
                var pencilTool = FindNamed(slate, "slate: tool pencil");
                var eraserTool = FindNamed(slate, "slate: tool eraser");
                var fillTool = FindNamed(slate, "slate: tool fill");
                Check(pencilTool != null && eraserTool != null && fillTool != null && slate.Tool == DrawTool.Pencil && Pickable(slate, fillTool),
                    "the slate has pencil, eraser and fill tools; the pencil is in use");
                Check(canvas != null && pencilTool != null && fillTool != null && fillTool.worldBound.xMax > canvas.worldBound.xMax - 80f
                      && pencilTool.worldBound.yMin < canvas.worldBound.yMin + 40f && pencilTool.worldBound.xMax < fillTool.worldBound.xMin,
                    "the tools sit in the canvas's top right corner: pencil, eraser, fill");
                if (canvas != null && pencilTool != null && eraserTool != null && fillTool != null)
                {
                    var r = canvas.worldBound;
                    Vector2 At(float x, float y) => new Vector2(r.xMin + x * r.width, r.yMin + y * r.width);
                    Click(fillTool);
                    Click(slate.Views[0].Current?.Get(PebbleNodes.SwatchYellow));
                    Pointer(canvas, EventType.MouseDown, At(0.5f, 0.2f));
                    Pointer(canvas, EventType.MouseUp, At(0.5f, 0.2f));
                    yield return Wait(0.6f);
                    var onPhone = phone.Strokes.Count == 6 ? Fills.For(phone.Strokes, 5) : null;
                    var onSlate = slate.Strokes.Count == 6 ? Fills.For(slate.Strokes, 5) : null;
                    Check(slate.Tool == DrawTool.Fill && onPhone != null && onSlate != null && onPhone.Area.width > 0.15f && onPhone.Area.xMin > 0.35f
                          && onPhone.Area.xMax < 0.65f && onPhone.Area.yMin > 0.15f && onPhone.Area.yMax < 0.45f && onPhone.Area == onSlate.Area,
                        $"the paint bucket fills inside the face only, the same on both devices ({(onPhone == null ? "none" : onPhone.Area.ToString())})");
                    yield return Shot("drawing-fill");
                    Click(eraserTool);
                    Pointer(canvas, EventType.MouseDown, At(0.2f, 0.47f));
                    for (var i = 1; i <= 8; i++) Pointer(canvas, EventType.MouseDrag, At(0.2f + 0.02f * i, 0.47f));
                    Pointer(canvas, EventType.MouseUp, At(0.36f, 0.47f));
                    yield return Wait(0.5f);
                    Check(slate.Tool == DrawTool.Eraser && phone.Strokes.Count == 7 && phone.Strokes[6].tool == DrawTool.Eraser
                          && phone.Strokes[6].color == DrawingSurface.Paper && phone.Strokes[6].width > 0.02f,
                        "the eraser rubs out with the paper's colour (a wider line), and the phone gets it too");
                    yield return Shot("drawing-eraser");
                    Click(pencilTool);
                    Click(slate.Views[0].Current?.Get(PebbleNodes.SwatchInk));
                    slate.Undo();
                    yield return Wait(0.3f);
                    slate.Undo();
                    yield return Wait(0.5f);
                    Check(slate.Tool == DrawTool.Pencil && phone.Strokes.Count == 5, $"back to the pencil; undo takes the eraser and the fill back ({phone.Strokes.Count} strokes)");
                }
            }
            Check(FindLabel(slate, l => l.text == pickedPrompt) != null, "the slate's drawing screen shows pebble 3's prompt");
            yield return Shot("drawing");
            yield return LongPromptShot(phone, slate, "long-prompt-drawing", Check);

            slate.Command("timer end");
            yield return Until(() => phone.Board == PebbleNode.TimesUpBoard && slate.Board == phone.Board, 3f);
            Check(slate.Board == PebbleNode.TimesUpBoard, "timer running out moves both to 09 time's up");

            yield return Wait(0.3f);
            {
                var (off, centred) = OnStoneFace(FindLabel(slate, l => l.text == "no"));
                Check(centred, $"'no' sits in the middle of its stone's front face ({off.x:0.0}, {off.y:0.0} px off)");
            }
            Tap(slate, "btn: +1 min", Check);
            yield return Until(() => phone.Board == PebbleNode.DrawingBoard && slate.Board == phone.Board, 3f);
            Check(slate.Board == PebbleNode.DrawingBoard && phone.TimerOn && phone.TimerLeft > 8f && phone.TimerLeft <= 10.5f,
                $"+1 min (short = 10 s) returns to drawing with time added ({phone.TimerLeft:0.0} s left)");
            Check(phone.Strokes.Count == 5, "drawing survives the time extension");
            // One extension per drawing: the next time's up only offers "done".
            slate.Command("timer end");
            yield return Until(() => phone.Board == PebbleNode.TimesUpBoard && slate.Board == phone.Board, 3f);
            yield return Wait(0.4f);
            Check(FindLabel(slate, l => l.text == "+1 min") == null && FindLabel(slate, l => l.text == "done") != null
                && FindLabel(phone, l => l.text == "+ 1 min") == null && FindLabel(phone, l => l.text == "I'm done") != null,
                "the second time's up only offers 'done', on both devices");
            {
                var (off, centred) = OnStoneFace(FindLabel(slate, l => l.text == "done"));
                Check(centred, $"'done' sits in the middle of its stone's front face ({off.x:0.0}, {off.y:0.0} px off)");
            }
            Tap(slate, "btn: +2 min", Check);
            yield return Wait(0.4f);
            Check(phone.Board == PebbleNode.TimesUpBoard && !phone.TimerOn, "a second extension is refused");
            yield return Shot("times-up-extended");
            yield return LongPromptShot(phone, slate, "long-prompt-times-up", Check);

            Tap(slate, "btn: no, I'm done", Check);
            yield return Until(() => phone.Board == "10-keep-or-toss" && slate.Board == phone.Board, 10f);
            Check(phone.Board == "10-keep-or-toss" && !phone.TimerOn, "done -> send-back chain -> keep or toss, timer stopped");
            yield return Wait(0.6f);
            yield return Shot("keep-or-toss");
            yield return LongPromptShot(phone, slate, "long-prompt-keep", Check);

            Tap(phone, "btn: keep", Check);
            yield return Wait(0.3f);
            Check(phone.Board == "10-keep-or-toss" && FindLabel(phone, l => l.text == "keep this pebble?") != null
                  && Pickable(phone, FindNamed(phone, "confirm yes")) && phone.Garden.Count == 0,
                "'keep' asks first: 'keep this pebble?', nothing kept yet");
            {
                var cross = FindNamed(phone, "confirm cross");
                var tick = FindNamed(phone, "confirm yes");
                var back = FindNamed(phone, "confirm back");
                var arrowShown = back != null && back.childCount > 0 && back[0] != cross && back[0].resolvedStyle.display != DisplayStyle.None;
                Check(cross != null && tick != null && !arrowShown && cross.resolvedStyle.backgroundImage.texture != null
                      && Mathf.Abs(cross.worldBound.height - tick.worldBound.height * 66f / 92f) < tick.worldBound.height * 0.1f,
                    "'keep this pebble?' cancels with the red ✕ (no back arrow), about the size of the check's box");
            }
            yield return Shot("keep-confirm");
            Tap(phone, "btn: confirm", Check);
            // Milestones: the first drawing's stone falls onto an empty cairn and the count becomes 1 as it lands.
            yield return Until(() => phone.Board == "10d-cairn--1--landed", 4f);
            yield return Wait(0.45f);
            yield return Shot("cairn-drop");
            yield return Wait(0.9f);
            Check(CairnStones(phone) == 1 && FindLabel(phone, l => l.text == "milestone not set") != null,
                $"the drawing's stone lands on the cairn, and the count box says the milestone's not set ({CairnStones(phone)} stones)");
            yield return Wait(2.2f);
            Check(phone.Board == "10d-cairn--1--landed" && FindNamed(phone, "continue hint") is VisualElement hint && hint.resolvedStyle.opacity > 0.9f,
                "the cairn waits for a tap ('tap to continue') instead of moving on by itself");
            Check(FindNamed(phone, "milestones picture") != null, "the cairn animation has milestones' own picture (its ledge lines)");
            yield return Shot("cairn-continue");
            // Anywhere on the screen, the cairn itself included.
            Click(FindNamed(phone, "cairn"));
            yield return Until(() => phone.Board == "11-kept" && slate.Board == phone.Board, 3f);
            Check(phone.Board == "11-kept" && slate.S("days") == "1", $"keep -> cairn -> tap -> kept, with the real count on the slate too ({slate.S("days")})");
            yield return Wait(0.4f);
            {
                var kept = FindNamed(phone, "kept pebble");
                var blob = kept?.hierarchy.parent;
                Check(kept != null && kept.userData is int keptChosen && keptChosen == 3 && kept.worldBound.height > 90f
                      && blob != null && blob.resolvedStyle.unityBackgroundImageTintColor.a == 0f,
                    $"'added to your garden' shows the pebble picked for the drawing (pebble {kept?.userData}), not the green blob");
                yield return Shot("kept");
            }

            // My garden: the kept drawing is a pebble (no drawing on it) that takes a real, hit-tested tap and opens the
            // drawing, captioned with when it was drawn.
            Tap(phone, "btn: see my garden", Check);
            yield return Until(() => phone.Board == "13-my-garden", 3f);
            yield return Wait(0.5f);
            Check(phone.Garden.Count == 1 && phone.KeptStrokes.Count == 5, $"keep puts the drawing in my garden ({phone.Garden.Count} pebbles, {phone.KeptStrokes.Count} strokes)");
            var firstId = phone.Garden.Count > 0 ? phone.Garden[0].id : "none";
            var pebble = FindNamed(phone, "pebble: " + firstId);
            {
                var halo = FindNamed(phone, "garden new");
                Check(halo != null && pebble != null && halo.worldBound.Contains(pebble.worldBound.center) && FindLabel(phone, l => l.text == "just added") != null,
                    "'see my garden' right after keeping points out the new pebble");
            }
            Check(pebble != null && Pickable(phone, pebble) && pebble.Q<DrawingSurface>() == null, "its pebble is in the garden, takes a tap, and has no drawing on it");
            yield return Shot("garden");
            Click(pebble);
            yield return Until(() => phone.Board == "14-drawing-detail", 3f);
            yield return Wait(0.4f);
            var caption = phone.Garden.Count > 0 ? PebbleHifi.DetailCaption(phone.Garden[0]) : "none";
            {
                // 30 s (3 min short) + 10 s added: a 3-minute timer and a minute extra.
                var details = FindLabel(phone, l => l.text == caption);
                var promptLabel = FindLabel(phone, l => l.text == pickedPrompt);
                Check(phone.Garden.Count > 0 && phone.Garden[0].prompt == pickedPrompt, "the kept pebble keeps the prompt it was drawn to");
                var tossIt = Element(phone, "btn: toss it");
                Check(details != null && caption.EndsWith("3 min timer + 1 min extra") && FindLabel(phone, l => l.text == "today") == null
                      && promptLabel != null && promptLabel.parent == details.parent && promptLabel.worldBound.yMax <= details.worldBound.yMin
                      && tossIt != null && tossIt.worldBound.yMin > details.parent.worldBound.yMax,
                    $"the pebble opens its drawing: just the back arrow on top, its prompt then date, time and timer in a box, 'toss it' below ({caption.Replace('\n', '/')})");
            }
            yield return Shot("detail");

            // Another drawing the same day: nothing blocks it, and it adds its own stone and pebble.
            phone.Command("jump 04-home");
            yield return Until(() => phone.Board == "04-home", 3f);
            yield return Wait(0.4f);
            Tap(phone, "tile: pick a prompt", Check);
            yield return Until(() => phone.Board == "05-pick-a-prompt", 3f);
            Check(phone.Board == "05-pick-a-prompt", "after a drawing, 'pick a prompt' starts another the same day");
            Tap(phone, "btn: pebble 1", Check);
            Check(phone.S(PebbleNode.PromptVar) == PebblePrompts.ForPebble(0, phone.Now), "the next pick, pebble 1, brings pebble 1's prompt");
            yield return Wait(0.6f);
            Tap(phone, "btn: send to slate", Check);
            yield return Until(() => phone.Board == "07-prompt-on-slate" && slate.Board == phone.Board, 10f);
            Tap(slate, "tap anywhere to start", Check);
            yield return Until(() => phone.Board == PebbleNode.DrawingBoard && slate.TimerOn, 3f);
            Check(!phone.B("extended"), "the new drawing gets its own time extension");
            foreach (var st in Smiley()) slate.AddStroke(st);
            yield return Wait(0.3f);
            // Finishing early asks first ("all done?") with the countdown paused, on both devices.
            Tap(slate, "btn: done!", Check);
            yield return Wait(0.6f);
            var leftAtAsk = phone.TimerLeft;
            Check(phone.Board == PebbleNode.DrawingBoard && phone.B("done_ask") && !phone.TimerOn
                  && FindLabel(slate, l => l.text == "all done?") != null && FindLabel(phone, l => l.text == "all done?") != null,
                $"'done!' asks 'all done?' on both devices first, with the timer paused ({phone.Board}, ask {phone.B("done_ask")}, timer {phone.TimerOn}, "
                + $"slate {FindLabel(slate, l => l.text == "all done?") != null}, phone {FindLabel(phone, l => l.text == "all done?") != null})");
            yield return Shot("done-ask");
            Tap(slate, "slate: keep drawing", Check);
            yield return Wait(0.4f);
            Check(phone.Board == PebbleNode.DrawingBoard && !phone.B("done_ask") && phone.TimerOn && phone.TimerLeft <= leftAtAsk + 0.01f && phone.TimerLeft > leftAtAsk - 1f,
                "'keep drawing' closes it and the timer carries on where it was");
            Tap(slate, "btn: done!", Check);
            yield return Wait(0.3f);
            Tap(slate, "slate: send it", Check);
            yield return Until(() => phone.Board == "10-keep-or-toss", 10f);
            yield return Wait(0.3f);
            Check(FindNamed(phone, "confirm panel") == null, "keep or toss opens with no confirmation showing");
            Tap(phone, "btn: toss", Check);
            yield return Wait(0.3f);
            Check(phone.Board == "10-keep-or-toss" && FindLabel(phone, l => l.text == "toss this pebble?") != null,
                "'toss' asks first: 'toss this pebble?'");
            {
                var back = FindNamed(phone, "confirm back");
                Check(FindNamed(phone, "confirm cross") != null && back != null && back.childCount > 1 && back[0].resolvedStyle.display == DisplayStyle.None,
                    "'toss this pebble?' cancels with the red ✕ too (no back arrow)");
            }
            yield return Shot("toss-confirm");
            Tap(phone, "btn: confirm back", Check);
            yield return Wait(0.3f);
            Check(phone.Board == "10-keep-or-toss" && FindNamed(phone, "confirm panel") == null && phone.Garden.Count == 1,
                "the panel's ✕ cancels, staying on keep or toss");
            Tap(phone, "btn: keep", Check);
            yield return Wait(0.2f);
            Tap(phone, "btn: confirm back", Check);
            yield return Wait(0.3f);
            Check(phone.Board == "10-keep-or-toss" && FindNamed(phone, "confirm panel") == null && phone.Garden.Count == 1,
                "the ✕ cancels 'keep this pebble?' too, staying on keep or toss");
            Tap(phone, "btn: keep", Check);
            yield return Wait(0.2f);
            Tap(phone, "btn: confirm", Check);
            yield return Until(() => phone.Board == "10d-cairn--1--landed", 4f);
            yield return Wait(1.4f);
            Check(CairnStones(phone) == 2 && phone.S("days") == "2"
                && phone.Garden.Count == 2 && phone.Garden[0].When.Date == phone.Garden[1].When.Date,
                $"a second drawing the same day adds a second stone and a second pebble ({CairnStones(phone)} stones, {phone.Garden.Count} pebbles)");
            yield return Shot("cairn-second");

            // Twenty drawings kept: my garden is a sand garden bigger than the screen, dragged around in both directions
            // with its pebbles, which take clear-sand spots from the middle outwards.
            for (var d = 0; d < 18; d++)
            {
                phone.Command("day next");
                phone.KeepDrawing();
            }
            phone.Command("jump 13-my-garden");
            yield return Until(() => phone.Board == "13-my-garden", 3f);
            yield return Wait(0.8f);
            var ground = FindNamed(phone, "garden") as ScrollView;
            var pebbleEls = new Dictionary<string, VisualElement>();
            ground?.Query<VisualElement>().ForEach(e =>
            {
                if (e.name != null && e.name.StartsWith("pebble: ")) pebbleEls[e.name.Substring(8)] = e;
            });
            var designs = new HashSet<int>();
            foreach (var g in phone.Garden) designs.Add(g.design);
            Check(ground != null && pebbleEls.Count == 20 && designs.Count == 2, $"20 drawings make 20 pebbles, in both designs ({pebbleEls.Count})");
            Check(ground != null && ground.contentContainer.layout.width > ground.contentViewport.layout.width + 100f
                && ground.contentContainer.layout.height > ground.contentViewport.layout.height + 100f,
                $"the garden is bigger than the screen both ways ({(ground == null ? "none" : ground.contentContainer.layout.size.ToString())})");
            if (ground != null)
            {
                var mid = ground.contentContainer.layout.size * 0.5f;
                var bySlot = phone.Garden.OrderBy(g => g.slot)
                    .Select(g => pebbleEls.TryGetValue(g.id, out var e) ? e.layout.center : new Vector2(-1e4f, -1e4f)).ToList();
                var outward = true;
                var apart = true;
                for (var i = 0; i < bySlot.Count; i++)
                {
                    // Spots the same distance out tie; layout snaps to device pixels, so allow a few points.
                    if (i > 0 && (bySlot[i] - mid).magnitude + 3f < (bySlot[i - 1] - mid).magnitude) outward = false;
                    for (var j = i + 1; j < bySlot.Count; j++)
                        if ((bySlot[i] - bySlot[j]).magnitude < 120f) apart = false;
                }
                Check(outward && apart, $"pebbles take spots from the middle of the garden outwards, never on top of each other (outward {outward}, apart {apart})");
            }
            VisualElement newest = null;
            if (phone.Garden.Count > 0) pebbleEls.TryGetValue(phone.Garden[phone.Garden.Count - 1].id, out newest);
            {
                var all = pebbleEls.Values.ToList();
                var box = all.Count == 0 ? Rect.zero : Rect.MinMaxRect(all.Min(e => e.worldBound.xMin), all.Min(e => e.worldBound.yMin),
                    all.Max(e => e.worldBound.xMax), all.Max(e => e.worldBound.yMax));
                var off = ground != null ? box.center - ground.contentViewport.worldBound.center : Vector2.one * 999f;
                Check(ground != null && all.Count > 0 && Mathf.Abs(off.x) < 6f && Mathf.Abs(off.y) < 6f,
                    $"the garden opens with its pebbles centred on the screen ({off.x:0}, {off.y:0} px off)");
                // The two pebble drawings differ in size, so the middle column can sit a few pixels off the box's centre.
                var slack = all.Count == 0 ? 1f : all.Average(e => e.worldBound.width) * 0.25f;
                var left = all.Count(e => e.worldBound.center.x < box.center.x - slack);
                var right = all.Count(e => e.worldBound.center.x > box.center.x + slack);
                Check(Mathf.Abs(left - right) <= 3, $"the pebbles spread evenly to both sides ({left} left, {right} right)");
            }
            yield return Shot("garden-grown");
            var backdrop = FindNamed(phone, "garden backdrop");
            if (ground != null && backdrop != null && newest != null)
            {
                var b0 = backdrop.worldBound.position;
                var p0 = newest.worldBound.position;
                var off0 = ground.scrollOffset;
                ground.scrollOffset = off0 + new Vector2(off0.x > 150f ? -120f : 120f, off0.y > 150f ? -100f : 100f);
                yield return Wait(0.3f);
                var db = backdrop.worldBound.position - b0;
                var dp = newest.worldBound.position - p0;
                Check(Mathf.Abs(db.x) > 50f && Mathf.Abs(db.y) > 50f && (db - dp).magnitude < 0.5f,
                    $"dragging moves the garden picture and its pebbles together, sideways and up and down ({db})");
            }
            else Check(false, "the garden has its picture inside the scrolling area");
            yield return Shot("garden-scrolled");

            phone.Command("jump 13c-my-garden--pooled");
            yield return Until(() => phone.Board == "13c-my-garden--pooled", 3f);
            yield return Wait(0.5f);
            var cards = new List<VisualElement>();
            foreach (var v in phone.Views)
                v.Current?.Layer.Query<VisualElement>().ForEach(e =>
                {
                    if (e.name != null && e.name.StartsWith("card: ")) cards.Add(e);
                });
            Check(cards.Count == 20, $"the pooled view has a card per drawing ({cards.Count})");
            yield return Shot("pooled");
            var tossed = phone.Garden[phone.Garden.Count - 1].id;
            if (cards.Count > 0) Click(cards[0]);
            yield return Until(() => phone.Board == "14-drawing-detail", 3f);
            Tap(phone, "btn: toss it", Check);
            yield return Until(() => phone.Board == "14x-toss---today", 3f);
            yield return Wait(0.3f);
            Check(FindNamed(phone, "confirm cross") != null && Pickable(phone, Element(phone, "btn: back")),
                "the garden's 'toss this pebble?' cancels with the red ✕ too");
            Tap(phone, "btn: confirm toss", Check);
            yield return Wait(0.5f);
            Check(phone.Garden.Count == 19 && phone.Garden.Find(g => g.id == tossed) == null, "tossing a drawing takes its pebble out of the garden");

            // Tossing: one smooth throw on 12s-1 instead of eleven flipbook boards; the slate's screen stays put; then the cairn.
            yield return Until(() => phone.Board == "12s-tap-to-skip", 3f);
            Tap(phone, "tap to skip", Check);
            yield return Until(() => phone.Board == "12s-1" && slate.Board == "12s-1", 2f);
            yield return null;
            {
                var slateLayer = slate.Views[0].Current?.Layer;
                var stone = FindNamed(phone, "toss stone");
                var stoneAt = stone?.worldBound.center ?? Vector2.zero;
                yield return Wait(0.9f);
                var moved = stone != null ? (stone.worldBound.center - stoneAt).magnitude : 0f;
                Check(stone != null && moved > 40f && phone.Board == "12s-1" && slate.Views[0].Current?.Layer == slateLayer,
                    $"the stone skips across the lake in one throw on one board, the slate untouched ({moved:0} px in 0.9 s)");
                var ring = FindNamed(phone, "toss ring") != null;
                yield return Shot("toss-mid");
                yield return Until(() => phone.Board == "12c-cairn--today", 4f);
                Check(phone.Board == "12c-cairn--today" && ring, "a ring spreads where it touches the water; then the cairn");
            }

            // Slate settings: "my slates" lists the slates paired before. A new iPad shows up under "connect a new
            // slate" (the slate in use doesn't); pairing it asks that iPad and unpairs the first, since only one slate
            // is in use at a time. A nearby slate in "my slates" pairs again with a tap (after it confirms);
            // "disconnect" unpairs; and the timer and toggles work without a slate.
            var third = new PebbleNode(others, PebbleNode.Kind.Client, "slate-c", "127.0.0.1") { IdOverride = "test-third-ipad", DeviceOverride = "third iPad" };
            third.WakeSlate();
            var tickingThird = true;
            player.StartCoroutine(TickWhile(third, () => tickingThird));
            yield return Until(() => phone.Slates.Count == 2, 4f);
            var mainSlate = phone.PairedSlate;
            phone.Command("jump 22-slate---timer");
            yield return Until(() => phone.Board == "22-slate---timer", 3f);
            yield return Wait(0.5f);
            Check(FindLabel(phone, l => l.text == "my slates") != null && FindLabel(phone, l => l.text.StartsWith("connected")) != null
                && FindLabel(phone, l => l.text == "third iPad") == null,
                "'my slates' lists the slate paired before, not a new iPad nearby");
            {
                var three = FindLabel(phone, l => l.text == "3 min")?.parent;
                Check(three != null && three.childCount > 1 && three[0].resolvedStyle.display == DisplayStyle.None,
                    "3 min's knob is drawn like 5 and 10 min's (no second ring inside it)");
            }
            var timerTitle = FindLabel(phone, l => l.text == "drawing timer");
            Check(timerTitle != null && timerTitle.resolvedStyle.color.r < 0.3f, "settings' section titles are black");
            Check(FindLabel(phone, l => l.text == "settings") != null && FindLabel(phone, l => l.text == "slate settings") == null
                && FindLabel(phone, l => l.text.StartsWith("no nudges while you sleep or work")) != null,
                "it's called 'settings', and the toggles have short descriptions");
            Check(FindLabel(phone, l => l.text == "disconnect") != null && FindLabel(phone, l => l.text == "connect a new slate") != null,
                "the slate in use has 'disconnect', and the bottom button connects a new slate");
            yield return Shot("slate-settings");
            Tap(phone, "btn: connect a new slate", Check);
            yield return Until(() => phone.Board == "02-connect", 3f);
            yield return Wait(0.4f);
            Check(FindLabel(phone, l => l.text.StartsWith("third iPad ·")) != null && FindLabel(phone, l => l.text.StartsWith(SystemInfo.deviceName + " ·")) == null,
                "'connect a new slate' shows the new iPad, not the slate in use");
            Tap(phone, "btn: slate card", Check);
            yield return Wait(0.3f);
            Tap(phone, "btn: pair with this slate", Check);
            yield return Until(() => third.PairAsked, 2f);
            Check(third.PairAsked && !slate.PairAsked, "the new iPad is asked to confirm");
            third.AnswerPair(true); // the test's extra iPad has no screen; its answer goes over the network the same way
            yield return Until(() => phone.PairedSlate == "test-third-ipad" && slate.Board == "01-home--not-connected", 3f);
            Check(phone.PairedSlate == "test-third-ipad" && phone.B("paired") && slate.Board == "01-home--not-connected" && !slate.B("paired"),
                "only one slate at a time: pairing the new iPad unpairs the first");
            yield return Until(() => phone.Board == "03-connected", 3f);
            yield return Wait(0.4f);
            Check(phone.Board == "03-connected" && FindLabel(phone, l => l.text == "back to settings") != null,
                "connecting from settings shows 'connected!' with 'back to settings'");
            Tap(phone, "btn: take me home", Check);
            yield return Until(() => phone.Board == "22-slate---timer", 3f);
            Check(phone.Board == "22-slate---timer", "'back to settings' goes back to settings");
            yield return Wait(0.4f);
            Check(FindLabel(phone, l => l.text == "third iPad") != null && FindLabel(phone, l => l.text.StartsWith("nearby")) != null,
                "'my slates' now has both, the first one nearby");
            yield return Shot("slate-settings-two");
            Tap(phone, "row: slate 2", Check);
            yield return Until(() => slate.PairAsked, 2f);
            Check(slate.PairAsked && phone.PairedSlate == "test-third-ipad", "tapping a nearby slate in 'my slates' asks it to confirm (the third iPad stays in use until then)");
            Click(FindNamed(slate, "slate: pair"));
            yield return Until(() => phone.PairedSlate == mainSlate, 3f);
            Check(phone.PairedSlate == mainSlate && phone.B("paired"), "once it confirms, it is the slate in use");
            Tap(phone, "btn: disconnect slate", Check);
            yield return Wait(0.4f);
            Check(phone.PairedSlate == null && !phone.B("paired"), "'disconnect' unpairs the slate in use");
            // Settings work without a slate: notifications, the timer and the rest stay usable and nothing is greyed out.
            var unpairedPrefs = new Dictionary<string, string>();
            foreach (var k in PebbleNudge.SavedKeys)
                unpairedPrefs[k] = PlayerPrefs.HasKey("pebble.settings." + k) ? PlayerPrefs.GetString("pebble.settings." + k) : null;
            var nudgeBefore = phone.B("nudge_off");
            Tap(phone, "btn: 5 min", Check);
            Tap(phone, "switch: daily nudge", Check);
            yield return Wait(0.4f);
            Check(Mathf.Abs(phone.TimerDuration() - 50f) < 0.5f && slate.B("timer5") && phone.B("nudge_off") != nudgeBefore,
                $"with no slate paired, settings still work: 5 min (short: {phone.TimerDuration():0} s), the daily nudge switch");
            {
                // The timer's knob drags: it follows the finger and settles on the nearest length when let go.
                var three = Element(phone, "btn: 3 min");
                var five = Element(phone, "btn: 5 min");
                var ten = Element(phone, "btn: 10 min");
                var knob = PebbleHifi.TimerChoiceKnob(phone.Views[0].Screen);
                Check(knob != null && five != null && Mathf.Abs(knob.worldBound.center.x - five.worldBound.center.x) < 2f,
                    "the drawing timer's white knob sits on the length chosen (5 min)");
                if (three != null && five != null && ten != null)
                {
                    var y = five.worldBound.center.y;
                    Pointer(five, EventType.MouseDown, new Vector2(five.worldBound.center.x, y));
                    for (var i = 1; i <= 6; i++)
                        Pointer(five, EventType.MouseDrag, new Vector2(Mathf.Lerp(five.worldBound.center.x, ten.worldBound.center.x, i / 6f), y));
                    yield return null;
                    var mid = knob != null ? knob.worldBound.center.x : 0f;
                    // Let go a bit past halfway back towards 3 min: it settles on 5 min's neighbour nearest the finger.
                    var letGo = Mathf.Lerp(five.worldBound.center.x, ten.worldBound.center.x, 0.7f);
                    Pointer(five, EventType.MouseDrag, new Vector2(letGo, y));
                    Pointer(five, EventType.MouseUp, new Vector2(letGo, y));
                    yield return Wait(0.4f);
                    Check(phone.B("timer10") && !phone.B("timer5") && Mathf.Abs(mid - ten.worldBound.center.x) < 3f
                          && knob != null && Mathf.Abs(knob.worldBound.center.x - ten.worldBound.center.x) < 2f,
                        "dragging the knob carries it with the finger; let go nearer 10 min, it settles on 10 min");
                    Pointer(ten, EventType.MouseDown, new Vector2(ten.worldBound.center.x, y));
                    var nearThree = Mathf.Lerp(three.worldBound.center.x, five.worldBound.center.x, 0.4f);
                    for (var i = 1; i <= 6; i++)
                        Pointer(ten, EventType.MouseDrag, new Vector2(Mathf.Lerp(ten.worldBound.center.x, nearThree, i / 6f), y));
                    Pointer(ten, EventType.MouseUp, new Vector2(nearThree, y));
                    yield return Wait(0.4f);
                    Check(phone.B("timer3") && !phone.B("timer10") && Mathf.Abs(phone.TimerDuration() - 30f) < 0.5f,
                        "dragged back and let go between 3 and 5 min (nearer 3), it settles on 3 min");
                    Tap(phone, "btn: 5 min", Check);
                    yield return Wait(0.4f);
                    Check(phone.B("timer5") && knob != null && Mathf.Abs(knob.worldBound.center.x - five.worldBound.center.x) < 2f,
                        "a tap still picks a length, and the knob slides to it");
                }
            }
            if (phone.B("nudge_off"))
            {
                Tap(phone, "switch: daily nudge", Check);
                yield return Wait(0.3f);
            }
            Tap(phone, "btn: nudge time", Check);
            yield return Wait(0.4f);
            Check(phone.S("time_edit") == "nudge", "and the nudge time opens its wheel without a slate");
            Tap(phone, "btn: time done", Check);
            yield return Wait(0.3f);
            var timerRow = FindLabel(phone, l => l.text == "drawing timer");
            Check(timerRow != null && !DimmedAbove(timerRow), "with no slate paired, nothing in settings is greyed out");
            yield return Shot("slate-settings-unpaired");
            if (phone.B("nudge_off") != nudgeBefore) Tap(phone, "switch: daily nudge", Check);
            yield return Wait(0.2f);
            foreach (var kv in unpairedPrefs)
            {
                if (kv.Value == null) PlayerPrefs.DeleteKey("pebble.settings." + kv.Key);
                else PlayerPrefs.SetString("pebble.settings." + kv.Key, kv.Value);
            }
            PlayerPrefs.Save();
            Tap(phone, "row: slate 1", Check);
            yield return Until(() => slate.PairAsked, 2f);
            Click(FindNamed(slate, "slate: pair"));
            yield return Until(() => phone.PairedSlate == mainSlate, 3f);
            Check(phone.PairedSlate == mainSlate && phone.B("paired"), "and it pairs again from 'my slates'");
            yield return Wait(0.4f);

            // The daily nudge and quiet hours: off for a new user; switched on, a box under each shows its time(s), and tapping
            // a time opens hour, minute and am/pm wheels to change it (saved, and it moves the notification).
            var nudgeKeys = PebbleNudge.SavedKeys;
            var savedNudge = new Dictionary<string, string>();
            var varsBefore = new Dictionary<string, string>();
            foreach (var k in nudgeKeys)
            {
                savedNudge[k] = PlayerPrefs.HasKey("pebble.settings." + k) ? PlayerPrefs.GetString("pebble.settings." + k) : null;
                varsBefore[k] = phone.S(k);
            }
            phone.Set("nudge_off", true);
            phone.Set("quiet_hours_off", true);
            yield return Wait(0.3f);
            var nudgeTime = Element(phone, "btn: nudge time");
            Check(FindLabel(phone, l => l.text == "daily nudge") != null && FindLabel(phone, l => l.text == "quiet hours") != null
                  && nudgeTime != null && !Shown(nudgeTime) && !Shown(Element(phone, "btn: quiet hours from")),
                "switched off, 'daily nudge' and 'quiet hours' are just their names, with no times under them");
            Tap(phone, "switch: daily nudge", Check);
            yield return Wait(0.3f);
            var shownNudge = PebbleNudge.Clock(PebbleNudge.NudgeHour(phone), PebbleNudge.MinuteOf(phone, "nudge_minute"));
            Check(!phone.B("nudge_off") && PlayerPrefs.GetString("pebble.settings.nudge_off") == "0" && Shown(nudgeTime)
                  && FindLabel(phone, l => l.text == shownNudge) != null
                  && FindLabel(phone, l => l.text == "a reminder each day to make a little time to draw.\ntap the time to edit.") != null
                  && FindLabel(phone, l => l.text == "tap the time to edit") == null,
                $"switching the daily nudge on (saved) shows its time in a box under it, and 'tap the time to edit.' on its own line in its description ({shownNudge})");
            Tap(phone, "btn: nudge time", Check);
            yield return Wait(0.3f);
            var hours = FindWheel(phone, "wheel: hour");
            var minutes = FindWheel(phone, "wheel: minute");
            var halves = FindWheel(phone, "wheel: am pm");
            Check(phone.S("time_edit") == "nudge" && Shown(hours) && Shown(minutes) && Shown(halves)
                  && hours.Index == (PebbleNudge.NudgeHour(phone) + 11) % 12 && minutes.Index == PebbleNudge.MinuteOf(phone, "nudge_minute"),
                "tapping the time opens hour, minute and am/pm wheels at that time");
            yield return Shot("settings-nudge-time");
            if (hours != null && minutes != null && halves != null)
            {
                hours.Pick(7);
                minutes.Pick(30);
                halves.Pick(0);
            }
            yield return Wait(0.3f);
            Check(PebbleNudge.NudgeHour(phone) == 8 && PebbleNudge.MinuteOf(phone, "nudge_minute") == 30 && FindLabel(phone, l => l.text == "8:30 am") != null
                  && PlayerPrefs.GetString("pebble.settings.nudge_hour") == "8" && PlayerPrefs.GetString("pebble.settings.nudge_minute") == "30",
                "turning the wheels sets the nudge to 8:30 am, shown and saved");
            Tap(phone, "btn: time done", Check);
            yield return Wait(0.3f);
            Check(phone.S("time_edit") == string.Empty && !Shown(hours), "'done' closes the wheels");
            Tap(phone, "switch: quiet hours", Check);
            yield return Wait(0.3f);
            Check(FindLabel(phone, l => l.text == "no nudges while you sleep or work.\ntap a time to edit.") != null
                  && FindLabel(phone, l => l.text == "tap a time to edit") == null,
                "quiet hours, switched on, says 'tap a time to edit.' on its own line in its description, not under its times");
            Tap(phone, "btn: quiet hours from", Check);
            yield return Wait(0.3f);
            Check(phone.S("time_edit") == "quiet_from" && Shown(hours), "quiet hours, switched on, has a start time that opens the wheels");
            yield return Shot("settings-quiet-hours");
            if (hours != null && minutes != null && halves != null)
            {
                hours.Pick(10);
                minutes.Pick(15);
                halves.Pick(1);
            }
            Tap(phone, "btn: time sheet backdrop", Check);
            yield return Wait(0.3f);
            Tap(phone, "btn: quiet hours to", Check);
            yield return Wait(0.3f);
            if (hours != null && minutes != null && halves != null)
            {
                hours.Pick(6);
                minutes.Pick(0);
                halves.Pick(0);
            }
            Tap(phone, "btn: time done", Check);
            yield return Wait(0.3f);
            Check(PebbleNudge.QuietFrom(phone) == 23 && PebbleNudge.MinuteOf(phone, "quiet_from_minute") == 15 && PebbleNudge.QuietTo(phone) == 7
                  && PebbleNudge.MinuteOf(phone, "quiet_to_minute") == 0 && FindLabel(phone, l => l.text == "11:15 pm") != null
                  && FindLabel(phone, l => l.text == "7:00 am") != null && phone.S("time_edit") == string.Empty,
                "quiet hours can be set, 11:15 pm to 7:00 am (tapping outside the sheet closes it too)");
            Check(PebbleNudge.FireTime(phone) == 8 * 60 + 30, "a nudge at 8:30 am is outside those quiet hours");
            phone.Set("nudge_hour", "6");
            Check(PebbleNudge.FireTime(phone) == 7 * 60, "a nudge at 6:30 am waits until they end at 7:00 am");
            Tap(phone, "btn: work hours from", Check);
            yield return Wait(0.3f);
            Check(phone.S("time_edit") == "work_from" && Shown(hours) && FindLabel(phone, l => l.text == "sleep") != null && FindLabel(phone, l => l.text == "work") != null,
                "quiet hours has a sleep range and a work range; work's start opens the wheels");
            Tap(phone, "btn: time done", Check);
            yield return Wait(0.3f);
            phone.Set("nudge_hour", "10");
            var workEnd = PebbleNudge.WorkTo(phone) * 60 + PebbleNudge.MinuteOf(phone, "work_to_minute");
            Check(PebbleNudge.FireTime(phone) == workEnd, $"a nudge at 10:30 am, during work hours, waits until work ends ({PebbleNudge.FireTime(phone)} min)");
            if (FindNamed(phone, "settings scroll") is ScrollView settingsScroll)
            {
                settingsScroll.scrollOffset = new Vector2(0f, 10000f);
                yield return Wait(0.3f);
            }
            yield return Shot("settings-sleep-work");
            Tap(phone, "switch: daily nudge", Check);
            yield return Wait(0.3f);
            Check(phone.B("nudge_off") && !Shown(nudgeTime), "switching the nudge off hides its time again");
            foreach (var kv in savedNudge)
            {
                if (kv.Value == null) PlayerPrefs.DeleteKey("pebble.settings." + kv.Key);
                else PlayerPrefs.SetString("pebble.settings." + kv.Key, kv.Value);
            }
            foreach (var kv in varsBefore)
            {
                if (kv.Key.EndsWith("_off", StringComparison.Ordinal)) phone.Set(kv.Key, kv.Value == "True");
                else phone.Set(kv.Key, kv.Value);
            }
            PlayerPrefs.Save();
            tickingThird = false;
            third.Dispose();
            yield return Until(() => phone.Slates.Count == 1, 3f);
            phone.Command("jump 22-slate---timer");
            yield return Until(() => phone.Board == "22-slate---timer", 3f);
            Tap(phone, "btn: 3 min", Check);
            yield return Wait(0.2f);

            // Fourteen earlier drawings, then one more. The cairn grows taller than the screen and scrolls.
            var streak = new List<string>();
            for (var d = 14; d >= 1; d--) streak.Add(DateTime.Now.AddHours(-d).ToString("s", System.Globalization.CultureInfo.InvariantCulture));
            PlayerPrefs.SetString(PebbleNode.StonesKey, string.Join(",", streak));
            phone.RecordDrawing();
            phone.Command("jump 10d-cairn--1--landed");
            yield return Until(() => phone.Board == "10d-cairn--1--landed", 3f);
            yield return Wait(0.5f);
            yield return Shot("cairn-tall-drop");
            yield return Wait(1f);
            var scroll = FindCairn(phone);
            Check(CairnStones(phone) == 15 && scroll != null && scroll.contentContainer.layout.height > scroll.layout.height + 200f && scroll.scrollOffset.y > 0f,
                $"15 drawings make a cairn taller than the screen, scrolled to where the new stone lands ({CairnStones(phone)} stones)");
            Check(FindLabel(phone, l => l.text == "milestone not set") != null && FindNamed(phone, "milestone window") == null
                  && FindNamed(phone, "set up milestone") != null,
                "with no milestone set, the box says 'milestone not set', no window comes up, and 'set up milestone' is at the top right");
            phone.Command("jump 15-cairn");
            yield return Until(() => phone.Board == "15-cairn", 3f);
            yield return Wait(0.6f);
            scroll = FindCairn(phone);
            Check(scroll != null && Mathf.Abs(scroll.scrollOffset.y - (scroll.contentContainer.layout.height - scroll.layout.height)) < 2f,
                "milestones opens at the bottom of the cairn and scrolls up");
            Check(FindLabel(phone, l => l.text == "see past milestones") == null, "milestones has no 'see past milestones' button");
            {
                var box = FindNamed(phone, "milestone count");
                var screen = phone.Views[0].Screen.worldBound;
                Check(box != null && Mathf.Abs(box.worldBound.center.x - screen.center.x) < 2f && box.worldBound.yMax <= screen.yMax,
                    $"milestones' count box is centred ({(box == null ? float.NaN : box.worldBound.center.x - screen.center.x):0.0} px off) and on screen");
            }

            // A milestone is "N more drawings" from when it's set (1 to 30), and can't be changed. With none to work
            // towards, milestones opens the window that sets one; nothing in the header.
            {
                Check(FindNamed(phone, "milestone window") == null && FindNamed(phone, "set up milestone") != null,
                    "with no milestone, milestones shows 'set up milestone' at the top right; no window until it's tapped");
                Tap(phone, "btn: set up milestone", Check);
                yield return Wait(0.3f);
                var window = FindNamed(phone, "milestone window");
                var field = window?.Q<TextField>("milestone number");
                Check(window != null && FindLabel(phone, l => l.text == "set your first milestone") != null
                      && FindLabel(phone, l => l.text.Contains("counts from now, not from zero")) != null && FindLabel(phone, l => l.text.Contains("can't be changed")) != null
                      && field != null && field.focusController?.focusedElement != field && FindNamed(phone, "set up milestone") == null,
                    "'set up milestone' opens the window: a number box (no keyboard until it's tapped), counted from now, can't be changed");
                yield return Shot("milestone-window");
                if (field != null) field.value = "5";
                yield return Wait(0.1f);
                Tap(phone, "btn: set milestone", Check);
                yield return Wait(0.4f);
                Check(phone.B("goal_confirm") && FindLabel(phone, l => l.text == "set this milestone?") != null
                      && FindLabel(phone, l => l.text.StartsWith("5 more drawings, counted from now. you can't change it")) != null
                      && FindNamed(phone, "milestone confirm back")?.Q("confirm cross") != null,
                    "'set milestone' asks 'set this milestone?' (5 more, can't be changed) with ✕ and ✓");
                yield return Shot("milestone-confirm");
                Tap(phone, "btn: milestone no", Check);
                yield return Wait(0.2f);
                Check(!phone.B("goal_confirm") && phone.S("milestones") == string.Empty && window.resolvedStyle.display == DisplayStyle.Flex, "✕ goes back to the window");
                Tap(phone, "btn: set milestone", Check);
                yield return Wait(0.2f);
                Tap(phone, "btn: milestone yes", Check);
                yield return Wait(0.4f);
                Check(phone.S("milestones") == "15:5" && window.resolvedStyle.display == DisplayStyle.None
                      && FindLabel(phone, l => l.text == "5") != null && FindLabel(phone, l => l.text == "more to go") != null
                      && FindLabel(phone, l => l.text == "to hit your goal of 5!") != null,
                    $"✓ sets 5 more from the 15 done ({phone.S("milestones")}): the box says '5 more to go / to hit your goal of 5!'");
                yield return Shot("milestone-set");
            }

            // The count box swipes between its two texts, with two dots for which.
            {
                var box = FindNamed(phone, "milestone count");
                var dots = box?.Q("milestone count dots");
                void Swipe(float dx)
                {
                    if (box == null) return;
                    var c = box.worldBound.center;
                    Pointer(box, EventType.MouseDown, c);
                    Pointer(box, EventType.MouseDrag, c + new Vector2(dx * 0.5f, 0f));
                    Pointer(box, EventType.MouseDrag, c + new Vector2(dx, 0f));
                    Pointer(box, EventType.MouseUp, c + new Vector2(dx, 0f));
                }
                Swipe(80f);
                yield return Wait(0.6f);
                Check(dots != null && dots.childCount == 2 && FindLabel(phone, l => l.text == "15") != null && FindLabel(phone, l => l.text == "drawings") != null
                      && FindLabel(phone, l => l.text.StartsWith("in all")) != null && phone.Board == "15-cairn",
                    "swiping the box right shows its second text, the drawings in all (15), with two dots under it");
                yield return Shot("milestone-all");
                Swipe(-80f);
                yield return Wait(0.6f);
                Check(FindLabel(phone, l => l.text == "more to go") != null, "swiping left goes back to how many more to go");
            }

            // The drawing that reaches it: a dashed line at its stone, "1st milestone: 5 drawings", and the window for
            // the next one once it has landed. "not now" puts it away; milestones still asks.
            for (var i = 0; i < 5; i++) phone.RecordDrawing();
            phone.Command("jump 10d-cairn--1--landed");
            yield return Until(() => phone.Board == "10d-cairn--1--landed", 3f);
            yield return Wait(1.6f);
            yield return Shot("milestone-line");
            yield return Wait(1.3f);
            {
                var mark = FindLabel(phone, l => l.text == "1st milestone: 5 drawings");
                var window = FindNamed(phone, "milestone window");
                Check(mark != null && mark.parent != null && mark.parent.resolvedStyle.opacity > 0.9f && window != null && window.resolvedStyle.display == DisplayStyle.Flex
                      && FindLabel(phone, l => l.text.StartsWith("that's all 5 drawings you set")) != null,
                    "the drawing that reaches it marks the cairn ('1st milestone: 5 drawings' over a dashed line) and the window for the next comes up");
                yield return Shot("milestone-reached");
            }
            Tap(phone, "btn: set up later", Check);
            yield return Wait(0.3f);
            Check(FindNamed(phone, "milestone window") == null && FindNamed(phone, "set up milestone") != null && FindLabel(phone, l => l.text == "milestone reached!") != null,
                "'set up later' puts it away; 'set up milestone' shows at the top right");
            phone.Command("jump 15-cairn");
            yield return Until(() => phone.Board == "15-cairn", 3f);
            yield return Wait(0.6f);
            Check(FindLabel(phone, l => l.text == "1st milestone: 5 drawings") != null && FindNamed(phone, "milestone window") == null
                  && FindNamed(phone, "set up milestone") != null,
                "milestones keeps the line, doesn't ask by itself, and shows 'set up milestone'");

            // Not set up: drawing goes on (stones and the count), the box says "milestone not set", and the next
            // milestone counts from when it's set, not from the one before.
            for (var i = 0; i < 3; i++) phone.RecordDrawing();
            phone.Command("jump 10d-cairn--1--landed");
            yield return Until(() => phone.Board == "10d-cairn--1--landed", 3f);
            yield return Wait(2.6f);
            Check(CairnStones(phone) == 23 && FindLabel(phone, l => l.text == "milestone not set") != null && FindNamed(phone, "milestone window") == null
                  && FindNamed(phone, "set up milestone") != null,
                $"drawing with no milestone set: the stone lands ({CairnStones(phone)}), the box says 'milestone not set', no window");
            {
                var box = FindNamed(phone, "milestone count");
                if (box != null)
                {
                    var c = box.worldBound.center;
                    Pointer(box, EventType.MouseDown, c);
                    Pointer(box, EventType.MouseDrag, c + new Vector2(80f, 0f));
                    Pointer(box, EventType.MouseUp, c + new Vector2(80f, 0f));
                }
                yield return Wait(0.6f);
                Check(FindLabel(phone, l => l.text == "23") != null && FindLabel(phone, l => l.text.StartsWith("in all")) != null,
                    "and its second text still counts every drawing (23)");
            }
            yield return Shot("milestone-not-set");
            phone.Command("jump 15-cairn");
            yield return Until(() => phone.Board == "15-cairn", 3f);
            yield return Wait(0.6f);
            Tap(phone, "btn: set up milestone", Check);
            yield return Wait(0.3f);
            {
                var field = FindNamed(phone, "milestone number") as TextField;
                Check(field != null && FindLabel(phone, l => l.text == "set your next milestone") != null, "'set up milestone' opens the window for the next one");
                if (field != null) field.value = "4";
                yield return Wait(0.1f);
            }
            Tap(phone, "btn: set milestone", Check);
            yield return Wait(0.3f);
            Tap(phone, "btn: milestone yes", Check);
            yield return Wait(0.5f);
            Check(phone.S("milestones") == "15:5,23:4" && FindLabel(phone, l => l.text == "4") != null && FindLabel(phone, l => l.text == "to hit your goal of 4!") != null
                  && FindNamed(phone, "set up milestone") == null,
                $"the next milestone counts from when it's set, not from the last one: 4 more from 23 ({phone.S("milestones")})");

            // Wizard: change the drawings on the cairn to see the lines.
            phone.Command("drawings add 4");
            yield return Wait(0.6f);
            Check(phone.S("days") == "27" && FindLabel(phone, l => l.text == "1st milestone: 5 drawings") != null && FindLabel(phone, l => l.text == "2nd milestone: 4 drawings") != null
                  && CairnStones(phone) == 27,
                $"wizard 'drawings add 4' reaches the 2nd milestone: two dashed lines ({CairnStones(phone)} stones)");
            {
                var title = FindLabel(phone, l => l.text == "milestones");
                var pill = FindNamed(phone, "set up milestone");
                var line = FindLabel(phone, l => l.text == "2nd milestone: 4 drawings");
                var view = FindCairn(phone)?.worldBound;
                var sub = FindLabel(phone, l => l.text.StartsWith("a stone for every drawing"));
                Check(title != null && pill != null && pill.worldBound.xMin >= title.worldBound.xMax + 2f
                      && line != null && view.HasValue && sub != null && line.worldBound.yMin >= sub.worldBound.yMax && line.worldBound.yMax <= view.Value.yMax,
                    "'set up milestone' clears the title, and the cairn scrolls to the newest line, below the header");
            }
            yield return Shot("milestone-lines");
            phone.Command("drawings remove 10");
            yield return Wait(0.6f);
            Check(phone.S("days") == "17" && phone.S("milestones") == "15:5" && FindLabel(phone, l => l.text == "1st milestone: 5 drawings") == null
                  && FindLabel(phone, l => l.text == "3") != null && FindLabel(phone, l => l.text == "more to go") != null,
                $"taking 10 away (17) drops the milestone set at 23 and the 1st is 3 to go again ({phone.S("milestones")})");
            phone.Command("milestone reach");
            yield return Wait(0.6f);
            Check(phone.S("days") == "20" && FindLabel(phone, l => l.text == "1st milestone: 5 drawings") != null, "wizard 'reach a milestone' draws the rest of it");
            phone.Command("milestones clear");
            yield return Wait(0.3f);
            Check(phone.S("milestones") == string.Empty && FindLabel(phone, l => l.text == "1st milestone: 5 drawings") == null, "wizard 'forget milestones'");
            Tap(phone, "btn: back", Check);
            yield return Wait(0.3f);
            phone.Set("milestones", string.Empty);
            // Screens stack: each tap pushes one on; going back takes them off again, last in first out.
            phone.Command("jump 04-home");
            yield return Until(() => phone.Board == "04-home", 3f);
            yield return Wait(0.3f);
            {
                Tap(phone, "tile: shared gallery", Check);
                yield return Wait(0.5f);
                var sharedKey = phone.Board;
                var t1 = phone.LastTransition;
                Tap(phone, "btn: invite someone", Check);
                yield return Wait(0.5f);
                var t2 = phone.LastTransition;
                var deep = string.Join(" > ", phone.History);
                Tap(phone, "btn: back", Check);
                yield return Wait(0.5f);
                var t3 = phone.LastTransition;
                var back1 = phone.Board;
                Tap(phone, "btn: back", Check);
                yield return Wait(0.5f);
                Check(t1 == ScreenTransition.Push && t2 == ScreenTransition.Push && deep.EndsWith("home > " + sharedKey + " > 17-invite")
                      && t3 == ScreenTransition.Back && back1 == sharedKey && phone.LastTransition == ScreenTransition.Back
                      && phone.History.Count > 0 && phone.History[phone.History.Count - 1] == "home" && phone.Board == "04-home",
                    $"screens stack: home, shared gardens, invite push in; back takes them off in order, each sliding out to the right ({deep})");
            }
            phone.Command("jump 16-shared-gardens");
            yield return Until(() => phone.Board == "16-shared-gardens", 3f);
            yield return Wait(0.3f);
            Check(FindLabel(phone, l => l.text == "inbox") == null && FindLabel(phone, l => l.text == "invite someone") != null, "shared gardens has no inbox");
            {
                var none = FindLabel(phone, l => l.text == "no shared gardens");
                var line = FindLabel(phone, l => l.text.StartsWith("invite someone to start one"));
                var invite = Element(phone, "btn: invite someone");
                var intro = FindLabel(phone, l => l.text.StartsWith("a garden is shared by two people"));
                Check(FindNamed(phone, "pond art") != null && none != null && line != null && invite != null && intro != null
                      && line.worldBound.yMax <= invite.worldBound.yMin && invite.worldBound.yMin - line.worldBound.yMax < 40f
                      && intro.resolvedStyle.color.r < 0.25f && line.resolvedStyle.color.r < 0.25f,
                    "shared gardens sits on the pond garden, black text, 'no shared gardens' just above 'invite someone'");
                Check(invite != null && invite.style.borderTopWidth.value >= 3f && IsWhite(invite.resolvedStyle.borderTopColor),
                    $"'invite someone' has a white outline on the green ({invite?.resolvedStyle.borderTopWidth}, {invite?.resolvedStyle.borderTopColor})");
                yield return Shot("shared-gardens");
            }

            Check(FindNamed(phone, "btn: enter invite code") == null && FindLabel(phone, l => l.text == "enter an invite code") == null,
                "shared gardens has just 'invite someone', no 'enter an invite code'");
            Tap(phone, "btn: invite someone", Check);
            yield return Until(() => phone.Board == "17-invite", 3f);
            yield return Wait(0.4f);
            Check(FindLabel(phone, l => l.text.StartsWith("PEB-")) == null && FindLabel(phone, l => l.text == "copy link") != null,
                "inviting is one 'copy link', no separate code");
            Check(FindLabel(phone, l => l.text == "invite") != null && FindLabel(phone, l => l.text == "pick") == null
                  && FindLabel(phone, l => l.text == "or invite someone already on pebble") != null, "Sam's button says 'invite', not 'pick'");
            yield return Shot("invite");
            // "copy link" really copies (this machine's clipboard is put back after).
            var clipboard = GUIUtility.systemCopyBuffer;
            GUIUtility.systemCopyBuffer = string.Empty;
            Tap(phone, "btn: copy link", Check);
            yield return Until(() => phone.Board == "17s-link-copied", 3f);
            yield return Wait(0.4f);
            Check(GUIUtility.systemCopyBuffer == PebbleHifi.InviteLink, $"'copy link' puts the invite link on the phone's clipboard ({GUIUtility.systemCopyBuffer})");
            Check(FindLabel(phone, l => l.text.Contains("inbox")) == null && FindLabel(phone, l => l.text.StartsWith("PEB-")) == null,
                "'link copied!' doesn't mention the inbox or show a code");
            yield return Shot("link-copied");
            GUIUtility.systemCopyBuffer = string.Empty;
            Tap(phone, "btn: copy again", Check);
            yield return Wait(0.4f);
            Check(phone.Board == "17s-link-copied" && GUIUtility.systemCopyBuffer == PebbleHifi.InviteLink, "'copy again' copies it again and the pop-up stays");
            GUIUtility.systemCopyBuffer = clipboard;
            Tap(phone, "btn: done", Check);
            yield return Until(() => phone.Board == "17-invite", 3f);
            Check(phone.Board == "17-invite", "'done' on 'link copied!' just closes the pop-up");

            // Sharing with Sam: the picker lists the drawings actually kept, none ticked; a tap ticks one; "share these"
            // plants it in the garden with Sam, which drags around like my garden.
            Tap(phone, "btn: Sam", Check);
            yield return Until(() => phone.Board == "20-pick-pebbles-for-Sam--pooled", 3f);
            yield return Wait(0.5f);
            {
                var shareCards = new List<VisualElement>();
                phone.Views[0].Current?.Layer.Query<VisualElement>().ForEach(e =>
                {
                    if (e.name != null && e.name.StartsWith("share: ")) shareCards.Add(e);
                });
                var ticked = shareCards.Count(c => c.childCount > 4 && c[4].resolvedStyle.display != DisplayStyle.None);
                Check(shareCards.Count == phone.Garden.Count && ticked == 0 && FindLabel(phone, l => l.text.Contains("cat that is also a loaf")) == null
                      && FindLabel(phone, l => l.text.Contains("mountains, badly")) == null,
                    $"'share with Sam' lists the drawings kept, none ticked ({shareCards.Count} of {phone.Garden.Count}, {ticked} ticked)");
                var sharedId = phone.Garden[phone.Garden.Count - 1].id;
                if (shareCards.Count > 0) Click(shareCards[0]);
                yield return Wait(0.3f);
                Check(phone.S("share_pick") == sharedId && shareCards.Count > 0 && shareCards[0][4].resolvedStyle.display == DisplayStyle.Flex,
                    "tapping a drawing ticks it");
                yield return Shot("share-pick");
                Tap(phone, "btn: share these", Check);
                yield return Until(() => phone.Board == "19-garden-with-Sam", 3f);
                yield return Wait(0.8f);
                var shared = FindNamed(phone, "shared garden") as ScrollView;
                var mine = FindNamed(phone, "pebble: " + sharedId);
                var sams = FindNamed(phone, "Sam's pebble 1");
                Check(phone.S("shared_ids") == sharedId && shared != null && mine != null && sams != null && FindNamed(phone, "Sam's pebble 3") != null
                      && shared.contentContainer.layout.width > shared.contentViewport.layout.width + 100f
                      && shared.contentContainer.layout.height > shared.contentViewport.layout.height + 100f
                      && shared.contentViewport.worldBound.Contains(mine.worldBound.center),
                    "the garden with Sam is bigger than the screen, with your shared drawing's pebble in view and Sam's three");
                Check(FindLabel(phone, l => l.text.StartsWith("tap a pebble")) == null, "the garden with Sam has no 'tap a pebble to pick it up' hint");
                {
                    var all = new List<VisualElement>();
                    shared?.Query<VisualElement>().ForEach(e =>
                    {
                        if (e.name != null && (e.name.StartsWith("pebble: ") || e.name.StartsWith("Sam's pebble"))) all.Add(e);
                    });
                    var around = all.Count == 0 ? Rect.zero : Rect.MinMaxRect(all.Min(e => e.worldBound.xMin), all.Min(e => e.worldBound.yMin),
                        all.Max(e => e.worldBound.xMax), all.Max(e => e.worldBound.yMax));
                    var off = shared != null ? around.center - shared.contentViewport.worldBound.center : Vector2.one * 999f;
                    Check(all.Count == 4 && Mathf.Abs(off.x) < 6f && Mathf.Abs(off.y) < 6f,
                        $"the garden with Sam opens with its pebbles centred on the screen ({all.Count} pebbles, {off.x:0}, {off.y:0} px off)");
                }
                yield return Shot("shared-garden");
                if (shared != null && mine != null)
                {
                    var p0 = mine.worldBound.position;
                    var off0 = shared.scrollOffset;
                    shared.scrollOffset = off0 + new Vector2(120f, 100f);
                    yield return Wait(0.3f);
                    var dp = mine.worldBound.position - p0;
                    Check(Mathf.Abs(dp.x) > 50f && Mathf.Abs(dp.y) > 50f, $"the garden with Sam drags both ways, its pebbles with it ({dp})");
                    shared.scrollOffset = off0;
                    yield return Wait(0.2f);
                }
                Click(sams);
                yield return Until(() => phone.Board == "21-Sam-s-pebble", 3f);
                yield return Wait(0.5f);
                var box = FindNamed(phone, "sam drawing window")?.parent;
                Check(box != null && IsWhite(box.resolvedStyle.backgroundColor) && box.style.borderTopWidth.value >= 2f
                      && HasPicture(FindNamed(phone, "sam drawing"))
                      && FindLabel(phone, l => l.text.StartsWith("only the two of you")) == null && FindLabel(phone, l => l.text == "S") != null,
                    $"Sam's pebble: the drawing in a white box, Sam's 'S', no 'only the two of you…' ({box != null}, {box?.resolvedStyle.backgroundColor}, {box?.resolvedStyle.borderTopWidth}, {HasPicture(FindNamed(phone, "sam drawing"))}, {FindLabel(phone, l => l.text.StartsWith("only the two of you")) == null}, {FindLabel(phone, l => l.text == "S") != null})");
                yield return Shot("sam-pebble");
                Tap(phone, "btn: back", Check);
                yield return Until(() => phone.Board == "19-garden-with-Sam", 3f);
                yield return Wait(0.6f);
                Click(FindNamed(phone, "pebble: " + sharedId));
                yield return Until(() => phone.Board == "19b-your-pebble-in-garden", 3f);
                yield return Wait(0.4f);
                Check(phone.Board == "19b-your-pebble-in-garden" && phone.Views[0].Current?.Layer.Q<DrawingSurface>() != null
                      && FindLabel(phone, l => l.text.EndsWith("shared with Sam")) != null,
                    "your pebble in the shared garden shows that drawing");
                Tap(phone, "btn: back", Check);
                yield return Until(() => phone.Board == "19-garden-with-Sam", 3f);
                yield return Wait(0.4f);
                Tap(phone, "btn: choose what you share", Check);
                yield return Until(() => phone.Board == "20b-pick-pebbles--from-garden", 3f);
                Check(phone.S("share_pick") == sharedId, "choosing again starts from what you already share");
                phone.Command("jump 17-invite");
                yield return Until(() => phone.Board == "17-invite", 3f);
                yield return Wait(0.4f);
                Check(FindLabel(phone, l => l.text == "open") != null && FindLabel(phone, l => l.text == "you share a garden") != null
                      && FindLabel(phone, l => l.text == "invite") == null,
                    "once you share a garden with Sam, the invite page offers to open it instead of inviting Sam again");
                Tap(phone, "btn: Sam", Check);
                yield return Until(() => phone.Board == "19-garden-with-Sam", 3f);
                Check(phone.Board == "19-garden-with-Sam", "and Sam's row opens the garden");
            }
            phone.Command("jump 04-home");
            yield return Until(() => phone.Board == "04-home" && slate.Board == "04-home", 3f);
            yield return Wait(0.4f);
            float top = float.MaxValue, bottom = float.MinValue;
            foreach (var t in new[] { "pebble.", "slate", "connected!" })
            {
                var l = FindLabel(slate, x => x.text == t);
                if (l == null) continue;
                top = Mathf.Min(top, l.worldBound.yMin);
                bottom = Mathf.Max(bottom, l.worldBound.yMax);
            }
            var slateScreen = slate.Views[0].Screen.worldBound;
            // Figma's link glyph (phone — ✓ — slate) sits under "connected!"; its vectors imported blank, so it is drawn.
            var connected = FindLabel(slate, x => x.text == "connected!");
            var column = connected?.parent;
            var glyphIndex = column != null ? column.IndexOf(connected) + 2 : -1;
            var glyph = column != null && glyphIndex < column.childCount ? column[glyphIndex] : null;
            Check(glyph != null && glyph.resolvedStyle.display != DisplayStyle.None && glyph.worldBound.height > 50f
                  && glyph.ClassListContains(PebbleFigmaArt.ArtClass),
                "the slate's 'connected!' screen shows Figma's phone–slate link glyph");
            if (glyph != null) bottom = Mathf.Max(bottom, glyph.worldBound.yMax);
            // Label line boxes carry font padding, so allow 8% around the centre of the text-and-glyph block.
            Check(top < bottom && Mathf.Abs((top + bottom) * 0.5f - slateScreen.center.y) < slateScreen.height * 0.08f,
                $"the slate's 'connected!' block is centred ({(top + bottom) * 0.5f - slateScreen.center.y:0} px off)");
            yield return Shot("slate-home");

            // Figma art the importer lost: 19's pebbles and legend swatches, centred card text on 12.
            phone.Command("jump 19-garden-with-Sam");
            yield return Until(() => phone.Board == "19-garden-with-Sam", 3f);
            yield return Wait(0.4f);
            {
                // My garden's pebbles, outlined in the legend's colours (red yours, blue Sam's), and the legend to match.
                var sharedIds = (phone.S("shared_ids") ?? string.Empty).Split(',');
                var expected = 3 + phone.Garden.Count(g => sharedIds.Contains(g.id));
                var placed = new List<VisualElement>();
                phone.Views[0].Current?.Layer.Query<VisualElement>().ForEach(e =>
                {
                    if (e.name != null && (e.name.StartsWith("pebble: ") || e.name.StartsWith("Sam's pebble"))) placed.Add(e);
                });
                Color Outline(VisualElement e) => e != null && e.childCount > 2 ? e[2].resolvedStyle.unityBackgroundImageTintColor : Color.clear;
                bool Red(Color c) => c.r > 0.9f && c.g < 0.1f && c.b < 0.1f;
                bool Blue(Color c) => c.b > 0.7f && c.r < 0.3f && c.g < 0.1f;
                var outlined = placed.All(e => e.name.StartsWith("Sam's") ? Blue(Outline(e)) : Red(Outline(e)));
                var legendYours = FindNamed(phone, "legend: yours");
                var legendSams = FindNamed(phone, "legend: Sam's");
                Check(placed.Count == expected && outlined && legendYours != null && legendSams != null
                      && Red(Outline(legendYours.childCount > 0 ? legendYours[0] : null)) && Blue(Outline(legendSams.childCount > 0 ? legendSams[0] : null)),
                    $"19's pebbles are my garden's, outlined red (yours) or blue (Sam's), like the legend ({placed.Count} of {expected})");
            }
            yield return Shot("garden-with-sam");
            phone.Command("jump 12-skipped");
            yield return Until(() => phone.Board == "12-skipped", 3f);
            yield return Wait(0.4f);
            var skipped = FindLabel(phone, l => l.text == "skipped!");
            var skippedBody = FindLabel(phone, l => l.text.StartsWith("four bounces"));
            Check(skipped != null && skippedBody != null && skipped.resolvedStyle.unityTextAlign == TextAnchor.MiddleCenter
                  && skippedBody.resolvedStyle.unityTextAlign == TextAnchor.MiddleCenter,
                "12's card text is centred, as in Figma (alignment from a USS class survives the line box)");
            // Put back this machine's cairn, slates, tutorial and nudge settings from before the test.
            void RestorePrefs()
            {
                if (savedStones != null) PlayerPrefs.SetString(PebbleNode.StonesKey, savedStones);
                else PlayerPrefs.DeleteKey(PebbleNode.StonesKey);
                if (savedOldDays != null) PlayerPrefs.SetString(PebbleNode.OldDaysKey, savedOldDays);
                if (savedSlates != null) PlayerPrefs.SetString(PebbleNode.MySlatesKey, savedSlates);
                else PlayerPrefs.DeleteKey(PebbleNode.MySlatesKey);
                if (savedWelcomed.HasValue) PlayerPrefs.SetInt(PebbleHifi.WelcomedKey, savedWelcomed.Value);
                else PlayerPrefs.DeleteKey(PebbleHifi.WelcomedKey);
                foreach (var kv in savedNudgePrefs)
                {
                    if (kv.Value == null) PlayerPrefs.DeleteKey("pebble.settings." + kv.Key);
                    else PlayerPrefs.SetString("pebble.settings." + kv.Key, kv.Value);
                }
                foreach (var kv in savedKept)
                {
                    if (kv.Value == null) PlayerPrefs.DeleteKey(PebbleNode.KeptPrefix + kv.Key);
                    else PlayerPrefs.SetString(PebbleNode.KeptPrefix + kv.Key, kv.Value);
                }
                PlayerPrefs.Save();
            }
            RestorePrefs();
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
            Check(FindNamed(phone, "pebble: " + tossed) == null && FindNamed(phone, "pebble: " + firstId) != null, "the tossed drawing's pebble is gone from the garden");

            // Closing and opening the app (a restart) keeps the cairn, the milestones and the timer; only "erase
            // everything" forgets them. The garden shared with Sam is forgotten, so a live demo invites Sam each time.
            phone.Set("has_garden", true);
            phone.Set("shared_ids", "kept-a,kept-b");
            phone.Set("milestones", "0:20");
            phone.Set("timer3", false);
            phone.Set("timer5", true);
            phone.Set("timer10", false);
            // A stone for each drawing in the garden and two tossed ones, as finished drawings leave them.
            var stamp = phone.Now.ToString("s", System.Globalization.CultureInfo.InvariantCulture);
            var seeded = new List<string>();
            for (var i = 0; i < phone.Garden.Count + 2; i++) seeded.Add(stamp);
            PlayerPrefs.SetString(PebbleNode.StonesKey, string.Join(",", seeded));
            PlayerPrefs.Save();
            phone.Command("restart");
            yield return Wait(0.4f);
            Check(!phone.B("has_garden") && phone.S("shared_ids") == string.Empty && !PlayerPrefs.HasKey(PebbleNode.KeptPrefix + "has_garden")
                  && phone.S("milestones") == "0:20"
                  && phone.B("timer5") && !phone.B("timer3") && phone.S("days") == seeded.Count.ToString() && PebbleNode.Stones().Count == seeded.Count,
                $"closing and opening the app keeps the stones ({phone.S("days")} of {seeded.Count}), the milestones and the timer, and forgets the garden with Sam");
            // Stones lost while the garden stayed (older builds cleared them at launch): each kept drawing gets its stone back.
            PlayerPrefs.SetString(PebbleNode.StonesKey, string.Empty);
            PlayerPrefs.Save();
            phone.Command("restart");
            yield return Wait(0.4f);
            Check(phone.Garden.Count > 0 && phone.S("days") == phone.Garden.Count.ToString() && PebbleNode.Stones().Count == phone.Garden.Count
                  && PebbleNode.Stones().Contains(phone.Garden[0].when),
                $"a garden whose stones were lost gets one back per drawing, dated when it was kept ({phone.S("days")} for {phone.Garden.Count})");

            // The wizard's "erase everything": a new install again (this machine's own data is put back after).
            phone.Command("erase everything");
            yield return Until(() => phone.Board == "00-loading" && slate.Board == "00-loading", 3f);
            yield return Wait(0.3f);
            Check(phone.Garden.Count == 0 && phone.S("days") == "0" && phone.Board == "00-loading" && slate.Board == "00-loading"
                  && phone.B("nudge_off") && phone.B("quiet_hours_off") && !PlayerPrefs.HasKey(PebbleNode.StonesKey)
                  && !PlayerPrefs.HasKey(PebbleNode.MySlatesKey) && PebbleNode.MySlates().Count == 0 && !PlayerPrefs.HasKey(PebbleHifi.WelcomedKey)
                  && !PlayerPrefs.HasKey("pebble.settings.nudge_off") && Array.TrueForAll(PebbleNode.KeptVars, k => !PlayerPrefs.HasKey(PebbleNode.KeptPrefix + k))
                  && !phone.B("has_garden"),
                "the wizard's 'erase everything' goes back to a new install: no drawings, stones, slates, settings or shared garden");
            Tap(phone, "tap anywhere", Check);
            yield return Until(() => phone.Board != "00-loading", 3f);
            yield return Wait(0.4f);
            Check(WelcomeStep() == 1 && FindLabel(phone, l => l.text == "welcome to pebble.") != null,
                "and it starts with the welcome sequence again: the welcome screen, then the tutorial from step 1");
            yield return Shot("erased-welcome");
            phone.Set("welcome_step", string.Empty);
            RestorePrefs();

            // Put back the garden this machine had before the test.
            if (savedGarden != null) System.IO.File.WriteAllText(PebbleNode.GardenPath, savedGarden);
            else System.IO.File.Delete(PebbleNode.GardenPath);
            phone.LoadGarden();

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

            PebblePrompts.LoadLocal();
            Debug.Log(failures.Count == 0
                ? "[pebble] selftest PASSED"
                : $"[pebble] selftest FAILED ({failures.Count}): {string.Join("; ", failures)}");
            PlayerPrefs.SetInt(PebblePrototypePlayer.RoleKeyName, PlayerPrefs.GetInt(PreviousRoleKey, 0));
            PlayerPrefs.DeleteKey(PreviousRoleKey);
            PlayerPrefs.Save();
#if UNITY_EDITOR
            yield return Wait(0.5f);
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        /// <summary>
        /// Every visible image and every empty leaf box on the device: kind, image name, x, y, width, height in Figma px,
        /// then the child-index path from the board layer. For finding art the Figma importer dropped.
        /// </summary>
        static string ImageRects(PebbleDeviceView view)
        {
            var sb = new System.Text.StringBuilder();
            var screen = view.Screen.worldBound;
            var k = screen.width / view.Size.x;
            var layer = view.Current?.Layer;
            layer?.Query<VisualElement>().ForEach(e =>
            {
                for (var p = e; p != null; p = p.parent)
                    if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden || p.resolvedStyle.opacity < 0.01f) return;
                var r = e.worldBound;
                if (!screen.Overlaps(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f))) return;
                var bg = e.resolvedStyle.backgroundImage;
                string name = bg.texture != null ? bg.texture.name : bg.vectorImage != null ? bg.vectorImage.name : bg.sprite != null ? bg.sprite.name : null;
                string kind;
                if (name != null) kind = r.width < 1f || r.height < 1f ? "zero" : "img";
                else if (e.childCount == 0 && !(e is TextElement) && e.resolvedStyle.backgroundColor.a < 0.01f
                         && e.resolvedStyle.borderTopWidth < 0.01f && r.width / k >= 12f && r.height / k >= 12f) kind = "empty";
                else return;
                var path = new System.Collections.Generic.List<int>();
                for (var p = e; p != null && p != layer; p = p.parent) path.Insert(0, p.parent != null ? p.parent.IndexOf(p) : 0);
                sb.AppendLine($"{kind}\t{name ?? "-"}\t{(r.x - screen.x) / k:0.0}\t{(r.y - screen.y) / k:0.0}\t{r.width / k:0.0}\t{r.height / k:0.0}\t{string.Join(",", path)}");
            });
            return sb.ToString();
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
            var asleep = !node.SlateAwake;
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
                // The slate before it is tapped awake, then the daily nudge's banner on the phone.
                if (only.Length == 0 || only.Contains("_extras"))
                {
                    if (asleep && player.Role != PebbleRole.Phone)
                    {
                        yield return Wait(0.35f);
                        yield return new WaitForEndOfFrame();
                        Capture(rt, tex, $"Logs/snap/_asleep{suffix}.png");
                    }
                    foreach (var n in player.Nodes) n.WakeSlate();
                    if (player.Role != PebbleRole.Slate)
                    {
                        node.Vars["paired"] = true;
                        node.Navigate("04-home", 0f);
                        yield return Wait(0.35f);
                        player.ShowNudgeBanner(PebbleNudge.Title, PebbleNudge.Body);
                        yield return Wait(0.8f);
                        yield return new WaitForEndOfFrame();
                        Capture(rt, tex, $"Logs/snap/_nudge-banner{suffix}.png");
                        foreach (var v in node.Views) v.HideBanner();
                        yield return Wait(0.6f);
                    }
                }
                foreach (var n in player.Nodes) n.WakeSlate();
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
                    if (suffix.Length > 0)
                    {
                        System.IO.File.WriteAllText($"Logs/snap/{board.Key}{suffix}.txt", TextRects(node.Views[0]));
                        System.IO.File.WriteAllText($"Logs/snap/{board.Key}{suffix}-img.txt", ImageRects(node.Views[0]));
                    }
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
            PlayerPrefs.DeleteKey(PreviousRoleKey);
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
            foreach (var n in player.Nodes) n.WakeSlate();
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
            PlayerPrefs.DeleteKey(PreviousRoleKey);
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

        static int CairnStones(PebbleNode node) =>
            FindCairn(node)?.contentContainer[0].Children().Count(c => c.name != "milestone mark") ?? -1;

        static IEnumerator TickWhile(PebbleNode node, Func<bool> keep)
        {
            while (keep())
            {
                node.Tick(Time.unscaledDeltaTime, Time.realtimeSinceStartup);
                yield return null;
            }
        }

        /// <summary>The element a tap on the node's current board listens on, on the device that has it.</summary>
        static bool HasPicture(VisualElement e)
        {
            if (e == null) return false;
            var b = e.resolvedStyle.backgroundImage;
            return b.texture != null || b.sprite != null || b.vectorImage != null || b.renderTexture != null;
        }

        static bool IsWhite(Color c) => c.r > 0.97f && c.g > 0.97f && c.b > 0.97f && c.a > 0.97f;

        static VisualElement Element(PebbleNode node, string tapName)
        {
            foreach (var v in node.Views)
            {
                var bv = v.Current;
                var tap = bv?.Board.Taps.Find(t => t.Name == tapName);
                if (tap != null && bv.IsMine(tap.Path)) return bv.Resolve(tap);
            }
            return null;
        }

        /// <summary>A shown element by name on the node's current board.</summary>
        static VisualElement FindNamed(PebbleNode node, string name)
        {
            foreach (var v in node.Views)
            {
                var e = v.Current?.Layer.Q(name);
                if (e == null) continue;
                var shown = true;
                for (var p = e; p != null; p = p.parent)
                    if (p.resolvedStyle.display == DisplayStyle.None) shown = false;
                if (shown) return e;
            }
            return null;
        }

        /// <summary>True when a pick at the element's centre lands on it (nothing on top swallows the tap).</summary>
        static bool Pickable(PebbleNode node, VisualElement e)
        {
            if (e == null) return false;
            foreach (var v in node.Views)
            {
                var hit = v.Screen.panel?.Pick(e.worldBound.center);
                if (hit != null && (hit == e || e.Contains(hit))) return true;
            }
            return false;
        }

        static void Capture(RenderTexture rt, Texture2D tex, string path)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        }

        /// <summary>Whether something above this element (up to its board) is greyed out.</summary>
        static bool Shown(VisualElement e)
        {
            if (e == null || e.panel == null) return false;
            for (var p = e; p != null; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None) return false;
            return true;
        }

        static PebbleHifi.TimeWheel FindWheel(PebbleNode node, string name)
        {
            foreach (var v in node.Views)
                if (v.Current?.Layer.Q<PebbleHifi.TimeWheel>(name) is PebbleHifi.TimeWheel w) return w;
            return null;
        }

        static bool DimmedAbove(VisualElement e)
        {
            for (var p = e; p != null && !p.ClassListContains("pebble-board"); p = p.parent)
                if (p.style.opacity.keyword == StyleKeyword.Undefined && p.style.opacity.value < 0.99f) return true;
            return false;
        }

        static void Click(VisualElement e)
        {
            if (e == null) return;
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = e;
                e.SendEvent(evt);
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

        /// <summary>Waits for a condition, up to <paramref name="timeout"/> real seconds and at least 30 frames, so one
        /// long frame (Play mode warming up) can't use up the whole wait.</summary>
        static IEnumerator Until(Func<bool> done, float timeout)
        {
            var end = Time.realtimeSinceStartup + timeout;
            for (var frames = 0; !done() && (Time.realtimeSinceStartup < end || frames < 30); frames++) yield return null;
        }

        /// <summary>A screenshot with the bank's longest prompt in place of the picked one, which then comes back.</summary>
        static IEnumerator LongPromptShot(PebbleNode phone, PebbleNode slate, string name, Action<bool, string> check)
        {
            var picked = phone.S(PebbleNode.PromptVar);
            phone.Set(PebbleNode.PromptVar, LongPrompt);
            yield return Wait(0.4f);
            yield return Shot(name);
            // Each label showing it stays on its screen and is tall enough for all its lines.
            var problems = new List<string>();
            var seen = 0;
            foreach (var node in new[] { phone, slate })
                foreach (var v in node.Views)
                {
                    var screen = v.Screen.worldBound;
                    v.Current?.Layer.Query<Label>().ForEach(l =>
                    {
                        if (!l.text.Contains(LongPrompt)) return;
                        for (var p = (VisualElement)l; p != null; p = p.parent)
                            if (p.resolvedStyle.display == DisplayStyle.None) return;
                        seen++;
                        var b = l.worldBound;
                        var need = l.MeasureTextSize(l.text, l.layout.width, VisualElement.MeasureMode.Exactly, 0f, VisualElement.MeasureMode.Undefined);
                        bool fits;
                        if (l.resolvedStyle.whiteSpace != WhiteSpace.NoWrap) fits = need.y <= l.layout.height + 1f;
                        else if (l.parent.resolvedStyle.flexDirection == FlexDirection.Row && l.parent.parent != null)
                            // A top bar: the prompt ends before the timer beside it.
                            fits = l.parent.parent.Children().Where(c => c != l.parent && c.resolvedStyle.display != DisplayStyle.None)
                                .All(c => b.xMax <= c.worldBound.xMin - 8f);
                        else
                            // 07: a one-line label too long for its column gets squeezed to the column's whole width.
                            fits = b.width < l.parent.worldBound.width * 0.95f;
                        if (b.xMin < screen.xMin - 1f || b.xMax > screen.xMax + 1f || !fits)
                            problems.Add($"{(node == phone ? "phone" : "slate")} {b} in {l.parent.worldBound}");
                    });
                }
            check(seen > 0 && problems.Count == 0,
                $"the longest prompt fits on {name.Replace("long-prompt-", string.Empty)} ({seen} shown{(problems.Count > 0 ? ": " + string.Join("; ", problems) : string.Empty)})");
            phone.Set(PebbleNode.PromptVar, picked);
            yield return Wait(0.2f);
        }

        /// <summary>How far a slate stone button's word is from the middle of the stone's front face, and whether that's under 3 px.</summary>
        static (Vector2 off, bool centred) OnStoneFace(Label word)
        {
            var stone = word?.parent;
            if (stone == null) return (Vector2.one * 999f, false);
            var b = stone.worldBound;
            var f = PebbleHifi.SlateStoneFace;
            var face = new Vector2(b.xMin + b.width * f.center.x, b.yMin + b.height * f.center.y);
            var off = word.worldBound.center - face;
            return (off, Mathf.Abs(off.x) < 3f && Mathf.Abs(off.y) < 3f);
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
