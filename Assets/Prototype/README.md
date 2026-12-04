# pebble hi-fi in Unity

This is the Figma prototype ("Mid-Fi (Copy)", page **Mid-Fi — phone + slate**) as a working two-device app:

- **iPhone** runs the phone app. It owns the flow state.
- **iPad** stands in for the slate (Wizard of Oz for the slate hardware). The drawing is real and is sent back to the phone.

Both devices run the same build. The role is chosen per device: an iPad becomes the slate, anything else becomes the phone.

## Run it in the Editor

1. **Pebble ▸ Build Prototype Scene** (once, or again after re-importing from Figma).
2. **Pebble ▸ Play Prototype**, or open `Assets/Scenes/PebblePrototype.unity` and press Play.

By default the Editor shows both devices side by side and shares one state with no networking ("Both" role). You can change this in **Wizard ▸ this device is the**:

| Role | What it does |
|---|---|
| both | Phone and slate share one state on this computer. |
| both, networked | Phone and slate run as two nodes that talk over TCP on 127.0.0.1. This is the same code path as on the devices. |
| phone / slate | Shows only one device. Use this to pair the Editor with a real iPhone or iPad. |

The chrome buttons do the following:
- **Restart** resets every variable.
- **Hotspots** outlines everything you can tap. (A tap that misses does nothing; Figma's flash of the hotspots is gone.)
- **Wizard** opens the operator panel.

**Pebble ▸ Run Sync Self-Test** plays the full loop over real TCP and logs `[pebble] selftest ok/FAIL` to the Console. The loop is: connect, pair, prompt, draw (drag and stroke sync, undo), timer runs out, +1 min, +2 min, done, keep, then a disconnect with standalone slate and reconnect. It also walks keep → my garden → today's pebble → drawing detail → pooled view → toss. It also checks the one-extension rule, does a second drawing the same day (a second stone and pebble), grows a 20-drawing garden, and checks that only the pebbles scroll. With a second iPad connected, it switches slates, unpairs and re-pairs on slate settings. It saves and restores this machine's cairn, garden and "my slates". It saves screenshots to `Logs/selftest-*.png`. Unity has to be the frontmost app while the test runs, or Play mode stalls.

**Pebble ▸ Run Tap Audit** opens every board on both devices and hit-tests every tap like a finger would, with `paired` off and on. It logs `[pebble] audit ...` lines. Run it after re-importing from Figma: it catches taps that a new layer covers.

**Pebble ▸ Snapshot Screens** renders every board off-screen at 2× Figma size into `Logs/snap/`. **Phone Full Size** and **Slate Full Size** also write each label's position, for comparing with Figma. To limit a run to some boards, put their keys, comma-separated, in `Logs/snap-only.txt`.

A small Game view makes text look thin and blurry: it renders the phone at about half size. Use the snapshots, or make the Game view bigger, to judge fonts.

## Run it on the iPhone + iPad

1. **File ▸ Build Profiles ▸ iOS ▸ Switch Platform**, then **Build** to a folder. The bundle id is `edu.stanford.cs147.pebble`. Change it if it collides with a teammate's.
2. Open `Unity-iPhone.xcodeproj`. Under **Signing & Capabilities**, pick your Team (a free Apple ID works). Then run it on the iPhone, and again on the iPad. Each device first needs **Settings ▸ Privacy & Security ▸ Developer Mode** turned on.
3. On the iPhone, turn on **Personal Hotspot**. Join that hotspot from the iPad.
4. Open the app on both devices. Tap **Allow** on the Local Network prompt on each, and on the iPhone, **Allow** notifications too (for the daily nudge).
5. To try the nudge: turn **daily nudge** on (tutorial or settings), then **nudge in 5 s** in the wizard and lock the phone. Notifications need no extra Xcode capability (they're local, not push).

Before building, **Pebble ▸ Check iOS Scripts** compiles the iPhone-only code (the nudge, the native time wheel's C# side) in the Editor, so a mistake there shows up without a trip through Xcode.

The slate connects on its own to the phone at `172.20.10.1:47147`, which is the iPhone hotspot's address. The phone's connect screen then lists it by name.

On iOS 16 and later, apps get a generic device name ("iPad") unless Apple grants them the user-assigned device name entitlement, so a real iPad is listed as "iPad".

On a device the UI's units are the screen's points (the panel is scaled to the phone or slate board, which then fits at scale 1). Scaled up afterwards, as before, scroll views moved their content about 4x as far as the finger, so the gardens and settings scrolled far too fast.

Both devices show the system status bar. The player settings that turn it on (along with the bundle id and orientations) are applied before every build.

**Using shared Wi-Fi instead of the hotspot:** read the phone's address from its wizard status line. On the iPad, enter that address under **Wizard ▸ phone address ▸ connect**. Campus Wi-Fi often blocks device-to-device traffic, which is why the hotspot is the default.

## Sync model

- The phone is the authority. Taps on the slate are forwarded to the phone, which runs them and sends back the board, variables and timer state.
- Strokes stream from the slate to the phone as they are drawn. Undo is synced too.
- If the connection drops, the slate keeps running on its own, including the Figma auto-advance delays. When it reconnects, the phone's state wins.
- If the app is backgrounded, it reconnects on resume.

## Wizard (operator backup)

To open the wizard on a device, **long-press the top-right corner** of the screen for about 0.8 s. In the Editor, use the **Wizard** button. The wizard has these controls:

- **restart**, **end timer**, **+1 min**. When the devices are connected, these run on the phone, so they work the same from either device.
- **short timers**: each timer minute becomes 10 s, for demos and tests.
- **slate paired**: forces the `paired` variable on or off.
- **phone address / connect** (slate only), **this device is the** (role).
- **pretend it's tomorrow**: new drawings are dated a day later, so the garden shows older ones as "yesterday" and so on.
- **start over**: empties the cairn and the garden.
- **milestones**: shows the drawings and milestones (e.g. "5 ✓ · 4 (3 to go)"). **−1 / +1 drawing** and **+5 drawings** change how many drawings are on the cairn (no stone falls; taking drawings away drops milestones they no longer reach), so you can see the dashed lines; **reach a milestone** draws the rest of the current one (or sets one of 5 and draws it); **forget milestones** clears them. Milestones redraws as they change.
- **show the welcome again**: clears "pebble.welcomed" and opens the first-time tutorial over home.
- **nudge in 5 s** (phone, or the Editor): sends the daily nudge now. On the iPhone it's a real notification (lock the phone to see it on the lock screen); in the Editor it slides down as a banner on the phone view.
- **forget my slates**: clears "my slates" on the phone, as if it had never paired.
- **erase everything** (tap twice): back to a new install. Every drawing and the garden, the cairn, "my slates", the nudge and quiet-hours settings, the timer length, the phone-prompt switch and the milestones go (all of these are otherwise kept when the app closes), pebble restarts at the welcome screen, and the first-time tutorial follows it, as on a new install. The device's role and phone address stay.
- **jump to screen**: goes to any board.

## Matching the Figma layout

The UI Toolkit importer loses some of Figma's layout. The hi-fi puts it back:

- **Auto-layout spacing**: the importer drops item spacing. 100 Figma frames get their gaps back (`.Gap(...)` in `PebbleFlow.g.cs`). This is what had the home tiles touching.
- **Text boxes**: UI Toolkit has no line height, and Unity's default label style adds padding and margins. Labels get Figma's text box heights (`.TextHeight(...)`), with no extra spacing (`PebbleRuntimeTheme.tss`). That lines up titles such as "pick a prompt" with the back arrow.
- **Fonts**: Madimi One for titles, buttons and numbers; PoetsenOne for body text and captions. This follows Figma, and it also covers labels Figma only shows in some states (the paired slate, the 5:00 and 10:00 timers, the other pebbles' prompts).
- **Text alignment**: the importer puts most text alignment in USS classes. Fitting a label to its Figma text box used to read only the inline style, so class-centred text came out left-aligned (03, 06, 09, 10, 12, the 01b prompt, the 05 footer, and others). It now keeps the class alignment.
- **Lost art** (`Runtime/PebbleFigmaArt.cs`): what the importer dropped is drawn with Painter2D, in Figma's geometry.
  - Slate "connected!": the phone, ✓ and slate link glyph. Its vectors were hidden in the Figma component, so they imported as blank 1x1 images.
  - Slate "not connected…": the dashed connector line had zero height, so it never showed. The phone, slate, ⓧ ring and ✕ were boxed without their stroke, so each shrank. All five get the right boxes.
  - "you & Sam" (19): the six pebbles (red outline yours, blue Sam's) and the legend's two swatches imported as empty frames.
  - Dashed strokes, which UI Toolkit borders can't draw: the "slate not connected" pill and the settings tile on 01 and 01b.
- **Hand-drawn art** (`Art/HD/`): Figma's traced vector copies of the team's artwork are replaced by the original HD drawings. This covers the back arrow, the four prompt pebbles, the slate, the stones (cairn and slate buttons), the "done" button, the checkbox, the rainbow (mirrored on the slate), and the sample butterfly drawing. Each PNG is the HD drawing placed exactly where the trace sat in its Figma frame, so it drops into the same box. The imported UXML/USS point at these PNGs instead of the traced SVGs, which stay in `images/` unused. The rainbow-and-pebble flipbook frames on 06b/06c keep their traces; the hi-fi flight hides them at runtime.

Measured against Figma, 195 of the 207 labels that keep their Figma text sit within 4 px on both devices. The rest, all within 8 px except one fake status-bar label, are small font-metric differences.

## Hi-fi behavior on top of Figma (`Runtime/PebbleHifi.cs`)

- **Taps work like in Figma**: only layers with a Figma link catch taps, and every other layer lets taps through to what's underneath. Without this, layers Figma draws on top (the garden's 346×700 spacer, the alert's labels) swallowed taps on the garden pebbles and on "slate & timer" in 01b.

- **Status bar**: Figma's fake "3:00 ●●●" row is hidden on the devices so the real status bar shows. In the Editor it shows the real time.
- **Screen transitions** (`PebbleDeviceView.cs`): the white of Figma's board frame around the phone and slate is cleared, so screens slide edge to edge (it used to slide in as a white bar beside the new screen).
- **Screen transitions, direction**: screens stack like layers. Tapping to a new screen slides it in from the right on both devices, on top of the one you were on. Going back (any button with "back" in its name, or any way back to a screen still in the stack) slides the screens above it out to the right in the order they came in, uncovering it; a screen never comes in from the right on the way back, and nothing comes in from the left. The phone keeps the stack (`PebbleNode.History`; home with or without a slate is one screen), and clears it at a restart. A device whose screen barely changes (a pop-up or toast over the same screen, or the slate's unchanged half) cross-fades instead, as do timed steps (the rainbow and cairn sequences, time's up). The phone sends the transition with each board change, so the slate matches.
- **Welcome screen** (00): a tap on the phone sends white rings rippling slowly across the whole screen from the finger (about 1.5 s), the sky floods out from it, and the next screen fades in (the tap goes ahead once the screen is covered).
- **App icon**: the team's pebble (Untitled Artwork 7) on pebble blue, `Resources/app-icon.png`. It's set as the app's icon before every build, and it's the icon on the Editor's notification banner and in the tutorial.
- **First-time tutorial**: the first time pebble opens (until it's finished or skipped; PlayerPrefs `pebble.welcomed`), five steps sit over home, with progress dots and "skip": 1. welcome to pebble. 2. set up your slate ("connect my slate" goes to the connect screen, and "continue" on "connected!" comes back; "later" skips; if a slate is paired it just says so). 3. the daily nudge and quiet hours: their switches, and their times (the nudge's, and sleep's and work's from and to) in grey capsules that open the same hour, minute and am/pm wheels as settings. 4. a first milestone: it explains that a milestone is how many *more* drawings from now (not a total) and can't be changed once set; a number box (tapping it brings up the number pad; 1 to 30, typing more stops at 30), "set milestone", then "set this milestone?" with ✕ / ✓ ("later" skips). 5. you're all set ("pick a prompt" with a slate, "done" without). Each step's picture is one of home's tiles. The wizard can show it again.
- **Home** (01, 01b, 04): "pick a prompt" sits above the four tiles, so the main action comes first. There's no "a few minutes is plenty." under the header. "pick a prompt" is as tall as the other tiles, and the three rows spread evenly between the header and the footer line (the same space above, between and below them).
- **Milestones** (15, 10c/10d, 12c/12d): a milestone is a sprint you set yourself, "N more drawings" from the moment it's set (1 to 30), not a running total, and it can't be changed once set. Every milestone set is kept, oldest first, in the `milestones` variable as "start:size" pairs (start = drawings done when it was set).
  - **The window** sets the next milestone: it explains the rule, has a number box (not focused, so the number pad only comes up when you tap it; tapping elsewhere puts it away), "set milestone" and "set up later". "set milestone" asks "set this milestone?" on the ✕ / ✓ panel. On milestones it sits below the header, so the back arrow still works.
  - **Reaching one**: on the cairn a drawing lands on (10d/12d), the drawing that reaches a milestone draws a dashed line across the cairn at its stone with "1st milestone: 5 drawings" above it on the left (2nd, 3rd, ... for later ones), and the window for the next milestone comes up once the stone has landed. The lines stay on the cairn.
  - **Set up later**: you don't have to set the next one then. With no milestone to work towards (after "set up later", or "later" in the tutorial), drawings still add stones and the count; the box says "milestone not set" ("milestone reached!" right as you reach one); and a **set up milestone** pill at the top right of milestones and the cairns opens the window again. A milestone counts the drawings made after it is set, however many came in between.
  - **The count box** at the bottom has two texts; a sideways swipe (either way) turns to the other, and two dots under them show which. The first: "3 more to go / to hit your goal of 5!" (or "milestone reached!", "milestone not set"). The second: the drawings in all. It is a fixed width, centred, and a little higher than Figma's to fit the dots.
  - Milestones are kept between launches, like the garden: closing and opening the app changes nothing. Only **erase everything** clears them.
  - The garden shared with Sam is *not* kept, for live demos: each launch (or leaving Play mode) starts with no shared garden, so you invite Sam again.
  - The cairn animation (10c/10d, 12c/12d) uses milestones' own picture (15's, whose ground has its ledge lines) instead of Figma's plainer one.
  - After keeping or skipping, the stone lands and the cairn waits: "tap to continue" fades in, and a tap anywhere on the phone (the cairn included) goes on to "added to your garden" (11) or "skipped" (12).
- **Finishing early** (08): "done!" on the slate (or "done early" on the phone) asks "all done?" on both devices, with the countdown paused. "send it" sends the drawing back along the rainbow; "keep drawing" carries on where the timer was. Time's up (09) already asks, so it doesn't ask again.
- **See my garden** (11 → 13): the pebble just added has a soft blue halo and a "just added" tag, and the garden scrolls to it. It's for that visit only.
- **Added to your garden** (11): the pebble you picked for the prompt (05) replaces Figma's green blob, at its pick-a-prompt size.
- **Link copied** (17s): "done" closes the pop-up, back to the invite page; "copy again" copies the link again and keeps the pop-up open.
- **The slate starts asleep**: a dark screen with "pebble." and "tap to wake". It doesn't introduce itself to the phone (so the phone doesn't list it) until it's tapped awake, as an iPad does; then it fades to "not connected".
- **Text colour** (heuristic-evaluation fix): Figma's grey text is black everywhere, phone and slate, unless its background is dark. On the phone, small white text on the sky-blue accent (the home screen's "slate connected" pill, the selected slate card, the small "connect" and "invite" pills) is black too, like Figma's big accent buttons. Dimmed states use opacity, so they still read as dimmed.
- **Nice pick** (06): a back arrow before "nice pick." goes back to pick a prompt.
- **Keep or toss** (10): both buttons ask first, in the garden's confirmation panel: "keep this pebble?" or "toss this pebble?". Both cancel with a red ✕ stone beside the check (`Resources/x-button.png`), as does the garden's "toss this pebble?" (14x); the ✕ (or a tap outside) cancels, the check goes ahead.
- **Tossing** (12s): "tap to skip your pebble" throws the stone in one smooth motion on a single board (12s-1): it skips across the lake in five hops that get shorter and further away, a ring spreading on the water at each touch, then sinks, and the cairn follows. Figma's eleven flipbook boards (which stuttered, and made both screens blink frame to frame) are skipped; the slate's screen doesn't change during the throw.
- **Shared gardens** (16, 16b): the pond garden from "garden with Sam" (19) is the background, with black text. "invite someone" has a white outline so it stands off the green. With no gardens yet, "no shared gardens" and its line sit just above "invite someone" (Figma's yellow blob is hidden). The list (16b) says "invite someone to create a shared garden" above the button.
- **Pick a prompt** (05): the four pebbles zig-zag down the screen (left, right, left, right) to the footer, which reads "there is no wrong pebble." The fade behind the title is the ground's brown, not white.
- **Slates**: the connect screen (02) lists the iPads nearby (connected to the phone over the network) by name and battery level. The slate already in use isn't listed.
  - A two-step guide sits above the slate cards: 1. wake your slate (tap its screen; it then shows up in the list), 2. pick it, tap "pair with this slate", then "pair" on the slate. The step to do now is blue, the other dimmed.
  - The "slate connected / not connected" pill on the home screen opens settings.
  - Tapping one turns its card blue; "pair with this slate" asks that iPad first.
  - **Confirmation on the slate**: the iPad shows "pair with <phone name>?" with "pair" and "not now". Nothing pairs until it says yes. "Not now" leaves the phone as it was, and the phone says so.
  - Only one slate is in use at a time. Pairing another unpairs the first, which goes to "not connected" and its taps are ignored.
  - Pairing shows "connected!" (03), whose button goes to settings: "back to settings" when the connect started there ("connect a new slate"; "back" on the connect screen returns there too), "go to settings" after a first connect from home.
  - Slate names come from the iPad (on iOS 16 and later that's just "iPad" unless Apple grants the device-name permission). In the Editor's "both" role the slate is simulated in the same window, so it's listed as "simulated slate".
- **Settings** (22, called "settings", also on the home tile; one screen with or without a slate; Figma's greyed-out 22b is folded into it):
  - "my slates" lists every slate this phone has paired with before, like iPhone Bluetooth settings: the one in use first, then the ones nearby, then the rest (dimmed, "not nearby"). Each row shows the name, its status and the battery.
  - Tap a nearby slate to use it: it asks for confirmation on that slate, as above. The slate in use has a "disconnect" button.
  - "connect a new slate" at the bottom opens the connect screen to find new slates. It's the main (blue) button when none of your slates is nearby. The phone stores the list (wizard: **forget my slates**).
  - Everything works with or without a slate paired: the timer, the daily nudge, quiet hours and the phone prompt. Each switch has a short description. Section titles are black.
  - The timer note says "when time’s up you can also add a minute or two if you need it" (no longer "a hard stop"). The white knob on the chosen length drags: it follows the finger and, let go, settles on the nearest of 3, 5 and 10 min. A sideways drag holds the page still; a tap still picks a length.
  - **Daily nudge**, **quiet hours** and **show prompt on phone too** start off for a new user. Switched on, the nudge and quiet hours each show their time(s) in a white box under the switch ("remind me at 7:00 pm"; quiet hours has two ranges, every day: **sleep** "from 10:00 pm" / "to 8:00 am" and **work** "from 9:00 am" / "to 5:00 pm"). While on, their descriptions end "tap the time to edit." / "tap a time to edit.". On the iPhone, tapping a time opens iOS's own time wheel (`Runtime/PebbleNativeTime.cs`, `Plugins/iOS/PebbleTimePicker.mm`: a UIDatePicker in a short sheet titled with the time being set, with "done"), which clicks with a haptic tick as each hour or minute passes, like the Clock app; it saves as the wheels settle, and "done" or swiping it down closes it. In the Editor the same tap opens pebble's own hour, minute and am/pm wheels in a sheet (drag or flick, tap a row, or use the mouse wheel); a flick's speed is taken over the last tenth of a second, so it no longer shoots to 1 or 12. The settings page scrolls when the boxes make it taller than the screen.
  - The phone schedules a real iOS notification ("pebble." · "pick up your pebble today!") every day at the nudge time (a repeating local-time calendar trigger), and reschedules it when anything changes; it shows as a banner even with pebble open. iOS asks for permission the first time the nudge is scheduled (one request at a time); if the newest settings changed while it asked, only they are scheduled. If notifications are off, pebble asks iOS again each time it comes back to the front, so turning them on in Settings ▸ pebble takes effect without changing the time. When the nudge falls inside sleep or work hours, it waits until they end (if sleep runs straight into work, until work ends). The nudge and quiet-hours settings are kept between launches (`pebble.settings.*` in PlayerPrefs).
- **Timer**: the 3, 5 and 10 minute timers are real countdowns. The choice on slate settings sets the drawing length, and its knob shows the choice.
  - The kept drawing's detail says how many minutes it had (the setting plus any added time). They are shown on both devices on the drawing screen and wherever the Figma copy says "3:00".
  - When the timer runs out on 08, both devices move to 09 "time's up".
  - "+1 min" and "+2 min" add time. "done" stops the timer.
  - The phone's drawing screen shows the countdown centred and only "done early" (Figma's "+ 2 min" there is gone).
  - A drawing gets one extension: one +1 or +2 min at time's up. After that, the extend buttons are gone and the next time's up only offers "done" ("that was your extra time.").
- **Drawing**: on 08 the slate has a real canvas. The six swatches set the ink, undo removes the last stroke, and redo (next to undo) puts it back; a new stroke clears what can be redone.
  - **Tools** (in the canvas's top right corner, level with the swatches; the one in use is blue): **pencil**; **eraser** (a wider line in the paper's colour; picking a colour while erasing goes back to the pencil); **fill**, a paint bucket: a tap floods the area of one colour under the finger (bounded by lines of any other colour and the canvas edges) with the ink. Undo takes back a fill or an eraser line like any stroke.
  - A fill is computed from the strokes before it, rasterised at a fixed 1024 px width, so the slate and the phone fill the same area; it's drawn as a texture between the lines in drawing order (`DrawingSurface.cs`, `Fills`). Fills and erasing show in every preview on the phone (keep or toss, the drawing detail, the pooled view).
  - Strokes are stored in canvas-relative units, so the iPad and the phone render the same shape at any size.
- **Phone preview**: the keep-or-toss and kept screens (10, 14, 14x) show the actual drawing. On keep-or-toss, "would you like to…" and the buttons follow the drawing rather than sitting at the bottom.
- On 07, a tap anywhere on the slate ("tap anywhere to start drawing") clears the canvas and starts the timer.
- **The pebble you pick** (1–4) is remembered: "nice pick." (06), the flight and the prompt on the slate (07) all show it.
- **Prompt bank** (`Runtime/PebblePrompts.cs`): each pebble hides its own prompt for the day. The four are taken in turn from a fixed shuffle of the bank, so a prompt comes back only once the whole bank has been used. Picking a pebble puts its prompt in the `prompt` variable, which the slate gets with the others; 07, 08, 09 and 10 show it on both devices in place of Figma's sample, and a kept pebble keeps the prompt it was drawn to (14, 19b, 21).
  - The bank is a Google Sheet, published to the web as CSV (File ▸ Share ▸ Publish to web ▸ the prompts sheet ▸ Comma-separated values ▸ Publish). The link is in `PebblePrompts.SheetUrl`. Prompts go one per row under a column headed `prompt` (or in the first column if no column is called that), written as they should read, e.g. "draw a muscular butterfly". Blank rows and repeats are skipped.
  - Each launch the phone downloads the sheet (5-second timeout) and saves a copy on the phone (`prompts.csv` in the app's data folder). Offline, or if the sheet isn't published, it uses the last copy; before any download, `Resources/prompts.csv` (same format). **Pebble ▸ Update Built-in Prompts** copies the sheet into it; run it before a build so a fresh install starts with the current bank. Edits to the sheet reach the phone the next time the app opens. The slate never downloads it.
  - The wizard says how many prompts are in use and where they came from (sheet, saved copy, built in).
  - On 07 the slate draws the picked pebble itself, because Figma's variants for pebbles 2–4 there are empty placeholders. The prompt text shows for every pebble on 07, 08 and 09; Figma only showed it for pebble 1.
  - Sending it to the slate is one smooth flight up the phone's rainbow and down the slate's, through the positions of Figma's flipbook frames. Sending the drawing back reverses it.
  - The flight replaces Figma's stepwise frames, which always showed pebble 1.
- **Milestones**: the cairn has one stone per drawing finished (kept or skipped), and you can draw as many times a day as you like. The stones are stored on the phone. (Stones saved per day by older builds carry over, one per day.)
  - The new stone falls in from the top and lands; the count updates as it lands.
  - A tall cairn scrolls; it opens at the bottom, or where the new stone lands.
  - The count box's second text says "drawing"/"drawings"; its first, how many more to the milestone you set.
  - There's no "see past milestones" button.
- **Shared gardens** (16, 16b): no inbox. Invites go out as a text with a link, outside the app.
- **Sharing with Sam** (`PebbleHifi.Shared.cs`):
  - "share with Sam" (20, and 20b from the garden) lists the drawings you actually kept, newest first, as cards with the drawing, the day and the prompt (Figma's sample "cat that is also a loaf" and "mountains" are gone). From the invite they all start unticked; from the garden, ticked as you share them now. A tap ticks or unticks; "share these" shares what's ticked.
  - The garden with Sam (19) is two-dimensional like my garden: a pond garden bigger than the screen (`Resources/pond-world.png`, three screens wide and two tall, built by `Tools/makepond.py` from Figma's one-screen pond) that you drag in any direction. Your shared drawings and Sam's three pebbles are my garden's pebbles (each of yours looks as it does in my garden), outlined red (yours) or blue (Sam's), like the legend's swatches. They take turns on spots around the middle, on grass clear of the water, rocks and reeds; it opens with them centred on the screen. There's no "tap a pebble to pick it up" hint over it.
  - "choose what you share" has a white outline, so the blue button stands off the green.
  - Your pebble (19b) shows that drawing, its prompt, and "today · 3 min · shared with Sam".
  - Sam's pebble (21) shows Sam's drawing in a white box like a kept drawing's (Figma had it on pink), keeps Sam's "S", and drops "only the two of you can see this garden".
- **Invite link** (17, 17s): "copy link" and "copy again" put `https://pebble.example/invite/PEB-4821` on the phone's clipboard (`PebbleHifi.InviteLink`). It's a dummy: `.example` never resolves and nothing in the app reads it back. Shared gardens has only "invite someone"; there's no "enter an invite code".
- **Invite** (17, 17s): once you share a garden with Sam, Sam's row reads "you share a garden" and "open", and opens the garden instead of inviting Sam again. One "copy link" button; Figma's separate code box (PEB-4821) is hidden. Sam's button reads "invite" (not "pick"), and the "link copied!" note no longer mentions the inbox.
- **My garden** (13) starts empty. Each drawing you **keep** (on 10) becomes a pebble. The drawings are saved on the phone (`pebble-garden.json` in the app's data folder).
  - Each pebble is one of Figma's two garden pebbles, picked at random (sometimes mirrored). The drawing is not on the pebble.
  - The garden is two-dimensional: a sand garden bigger than the screen (`Resources/garden-world.png`, three screens wide and two tall) that you drag in any direction; the picture moves with the pebbles. On the phone you drag; in the Editor you can mouse-drag or use the trackpad.
  - It opens with the pebbles centred on the screen (or on the one just added, pointed out), or the middle while it's empty. The spot grid is laid out from the middle of the garden, so the pebbles fill it evenly to both sides.
  - Pebbles take spots on a staggered grid over clear sand, filled from the middle of the garden outwards; spots on the picture's rocks and their shadows (anything clearly darker than the sand) are skipped.
  - **To use new garden art**, replace `Assets/Prototype/Resources/garden-world.png` with a picture drawn at 2 px per point (the phone screen is 402 × 874 pt, so 804 × 1748 px per screen); any size works, up to 4096 px a side. The spots follow the new picture's rocks automatically. The current picture is built by `Tools/makeworld.py` from Figma's garden (its sand, raked lines and complete rocks).
  - Tapping a pebble opens its drawing (14). The title is the day it was drawn ("today", "yesterday", a weekday, or a date). The caption gives the date, time of day and minutes, e.g. "thu, nov 19 · 8:47 pm · 4 min".
  - The pooled view (13c) shows the same drawings as cards, newest first, and scrolls.
  - **toss it ▸ confirm** removes that drawing's pebble. Its spot stays free for the next drawing kept.

## Still Wizard-of-Oz / hard-coded

- The big garden picture is a stand-in made from Figma's one-screen garden until the team's art is ready. Figma's sample pebbles (cat loaf, mountains) are gone.
- A toss from the garden still plays the skip animation ("skipped! … it still counts").
- Sam and Sam's three pebbles are pretend; Sam's drawing is Figma's sample butterfly. What you share isn't sent anywhere.
- The phone prompt switch only flips; nothing reads it yet. The nudge's text is fixed (it doesn't name the day's prompt).
- Pairing is simulated by the Figma flow. The real link is the TCP connection, shown in the wizard status.
- Other Smart Animate transitions become cross-fades of the same length.
- The cairn uses Figma's two drawn stones (stone 3 only has a placeholder image in the import), alternated, mirrored and tilted.
- The pick-a-prompt screen doesn't highlight the pebble you tap; the next screen shows it.
- Links that can't fire in the Figma board prototype were dropped.

## Files

| File | What it is |
|---|---|
| `Assets/Figma/Mid-Fi--Copy/*.uxml` | Screens imported by the UI Toolkit Connector for Figma. Each UXML is one Figma step frame, with phone and slate side by side. |
| `Runtime/PebbleFlow.g.cs`, `PebbleNodes.g.cs` | Generated from Figma: 74 boards, 104 taps, 39 timers, variable defaults, visibility and text bindings, fonts, 100 layout gaps, 788 text box heights, and named element paths. |
| `Runtime/PebbleHifi.cs` | Hi-fi changes applied on top of the generated flow: timer, canvas, drawing preview, my garden, slates, status bar, pebble flight, cairn, Figma layout fixes and hit testing. |
| `Runtime/PebbleHifi.Milestones.cs`, `.Settings.cs`, `.Flow.cs`, `.Welcome.cs`, `.Shared.cs` | milestones (the window, the count box, the lines on the cairn) and the cairn's picture; settings' nudge time and sleep/work quiet hours; "all done?", tap to leave the cairn, the new pebble's halo, the invite pop-up's "done", the toss; the welcome screen's ripple and the first-time tutorial; sharing with Sam. |
| `Resources/garden-world.png`, `Resources/pond-world.png`, `Editor/PebbleTextureImport.cs`, `../../Tools/makeworld.py`, `../../Tools/makepond.py` | The big garden pictures (my garden, the garden with Sam), their import settings (full size, no rescale), and the scripts that built them. |
| `Runtime/PebblePrompts.cs`, `Resources/prompts.csv` | The prompt bank: downloads the published Google Sheet, keeps a copy, falls back to the built-in list, and gives each pebble its prompt for the day. |
| `Runtime/PebbleNudge.cs` | The daily nudge: schedules the iOS notification (Mobile Notifications package), quiet hours, saved settings, "nudge in 5 s". |
| `Art/HD/` | The team's HD drawings, placed to fit Figma's traced-art frames (see "Hand-drawn art"). |
| `Runtime/PebbleFigmaArt.cs` | Figma art the importer lost: the slate link glyphs, 19's pebbles and legend, and dashed borders. |
| `Runtime/PebbleNode.cs` | Flow state for one device (local, host or client): board, variables, strokes, timer. |
| `Runtime/PebbleNet.cs` | TCP host and client on port 47147, with newline-delimited JSON messages. |
| `Runtime/PebbleDeviceView.cs` | Renders one device. Uses a bezel in the Editor and fills the screen on device. Holds the wizard long-press corner, the slate's sleep screen and the phone's notification banner. |
| `Runtime/DrawingSurface.cs` | Painter2D stroke canvas. |
| `Runtime/PebbleWizard.cs` | Operator panel. |
| `Runtime/PebblePrototypePlayer.cs` | Picks the role, builds the nodes and views, draws the Editor chrome. |
| `Runtime/PebbleSelfTest.cs` | End-to-end sync test, tap audit and screen snapshots (Editor and development builds only). |
| `Editor/PebblePrototypeBuilder.cs` | The **Pebble** menu: panel settings, screen library, scene, iOS player settings. |
| `Editor/PebbleIosPostBuild.cs` | Adds `NSLocalNetworkUsageDescription` to Info.plist. |
| `Editor/CompileLog/PebbleIosCheck.cs` | **Pebble ▸ Check iOS Scripts**: compiles the runtime scripts as the iPhone build sees them (the iOS-only nudge code included), without an Xcode build; results in `Logs/pebble-ios-check.log`. |
| `Editor/PebbleBuildSettings.cs` | Applies the pebble player settings before every build. |
| `PebbleRuntimeTheme.tss` | Unity's default theme, minus label spacing on the imported boards. |
| `Fonts/` | Madimi One and PoetsenOne (SIL OFL, from Google Fonts). |

Tap and binding targets are child-index paths into each board UXML (`[0]` is the board frame). **If you re-push frames from Figma, element order can change.** To update the paths, regenerate `PebbleFlow.g.cs` and `PebbleNodes.g.cs` (the generator lives outside the project), or re-check them by hand.
