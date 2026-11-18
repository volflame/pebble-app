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
- **Hotspots** outlines everything you can tap. A tap that misses flashes them, like in Figma.
- **Wizard** opens the operator panel.

**Pebble ▸ Run Sync Self-Test** plays the full loop over real TCP and logs `[pebble] selftest ok/FAIL` to the Console. The loop is: connect, pair, prompt, draw (drag and stroke sync, undo), timer runs out, +1 min, +2 min, done, keep, then a disconnect with standalone slate and reconnect. It also walks keep → my garden → today's pebble → drawing detail → pooled view → toss. It saves screenshots to `Logs/selftest-*.png`. Unity has to be the frontmost app while the test runs, or Play mode stalls.

**Pebble ▸ Run Tap Audit** opens every board on both devices and hit-tests every tap like a finger would, with `paired` off and on. It logs `[pebble] audit ...` lines. Run it after re-importing from Figma: it catches taps that a new layer covers.

## Run it on the iPhone + iPad

1. **File ▸ Build Profiles ▸ iOS ▸ Switch Platform**, then **Build** to a folder. The bundle id is `edu.stanford.cs147.pebble`. Change it if it collides with a teammate's.
2. Open `Unity-iPhone.xcodeproj`. Under **Signing & Capabilities**, pick your Team (a free Apple ID works). Then run it on the iPhone, and again on the iPad. Each device first needs **Settings ▸ Privacy & Security ▸ Developer Mode** turned on.
3. On the iPhone, turn on **Personal Hotspot**. Join that hotspot from the iPad.
4. Open the app on both devices. Tap **Allow** on the Local Network prompt on each.

The slate connects on its own to the phone at `172.20.10.1:47147`, which is the iPhone hotspot's address.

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
- **jump to screen**: goes to any board.

## Hi-fi behavior on top of Figma (`Runtime/PebbleHifi.cs`)

- **Taps work like in Figma**: only layers with a Figma link catch taps, and every other layer lets taps through to what's underneath. Without this, layers Figma draws on top (the garden's 346×700 spacer, the alert's labels) swallowed taps on the garden pebbles and on "slate & timer" in 01b.

- **Timer**: the 3, 5 and 10 minute timers are real countdowns. They are shown on both devices on the drawing screen and wherever the Figma copy says "3:00".
  - When the timer runs out on 08, both devices move to 09 "time's up".
  - "+1 min" and "+2 min" add time. "done" stops the timer.
- **Drawing**: on 08 the slate has a real canvas. The six swatches set the ink and undo removes the last stroke.
  - Strokes are stored in canvas-relative units, so the iPad and the phone render the same shape at any size.
- **Phone preview**: the keep-or-toss and kept screens (10, 14, 14x) show the actual drawing.
- The Figma pebble tap on 07 clears the canvas and starts the timer.
- **My garden**: **keep** (on 10) puts the drawing in the garden. Figma sets `kept` here but never showed it.
  - The drawing appears as a pebble in my garden (13), styled like the Figma pebbles, with the drawing on it.
  - It also appears as the "today" card in the pooled view (13c). That card was hidden in Figma.
  - Both open 14 "today", which nothing in Figma linked to. 14 and 14x show the kept drawing.
  - Confirming a toss removes that pebble, for today's drawing and for cat loaf and mountains alike.

## Still Wizard-of-Oz / hard-coded

- The prompt is always "draw a muscular butterfly".
- The garden holds one kept drawing. Keeping another replaces today's pebble. Cat loaf and mountains are sample pebbles, and a toss removes them until **restart**.
- Pairing is simulated by the Figma flow. The real link is the TCP connection, shown in the wizard status.
- Smart Animate becomes a cross-fade of the same length. Flipbook sequences (06b/06c sending, 09r send-back, 12s skip) play stepwise.
- The "chosen pebble" highlight was flattened into one SVG on import, so `chosen1` doesn't change it.
- Links that can't fire in the Figma board prototype were dropped. "01b connect first ▸ slate & timer" opens board 22b.

## Files

| File | What it is |
|---|---|
| `Assets/Figma/Mid-Fi--Copy/*.uxml` | Screens imported by the UI Toolkit Connector for Figma. Each UXML is one Figma step frame, with phone and slate side by side. |
| `Runtime/PebbleFlow.g.cs`, `PebbleNodes.g.cs` | Generated from Figma: 74 boards, 104 taps, 39 timers, variable defaults, visibility and text bindings, and named element paths. |
| `Runtime/PebbleHifi.cs` | Hi-fi changes applied on top of the generated flow: timer, canvas, drawing preview, my garden, timer choice, Figma-style hit testing. |
| `Runtime/PebbleNode.cs` | Flow state for one device (local, host or client): board, variables, strokes, timer. |
| `Runtime/PebbleNet.cs` | TCP host and client on port 47147, with newline-delimited JSON messages. |
| `Runtime/PebbleDeviceView.cs` | Renders one device. Uses a bezel in the Editor and fills the screen on device. Holds the wizard long-press corner. |
| `Runtime/DrawingSurface.cs` | Painter2D stroke canvas. |
| `Runtime/PebbleWizard.cs` | Operator panel. |
| `Runtime/PebblePrototypePlayer.cs` | Picks the role, builds the nodes and views, draws the Editor chrome. |
| `Runtime/PebbleSelfTest.cs` | End-to-end sync test and tap audit (Editor and development builds only). |
| `Editor/PebblePrototypeBuilder.cs` | The **Pebble** menu: panel settings, screen library, scene, iOS player settings. |
| `Editor/PebbleIosPostBuild.cs` | Adds `NSLocalNetworkUsageDescription` to Info.plist. |
| `Fonts/` | Madimi One and PoetsenOne (SIL OFL, from Google Fonts). |

Tap and binding targets are child-index paths into each board UXML (`[0]` is the board frame). **If you re-push frames from Figma, element order can change.** To update the paths, regenerate `PebbleFlow.g.cs` and `PebbleNodes.g.cs` (the generator lives outside the project), or re-check them by hand.
