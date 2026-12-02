using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>How a board change looks: taps push the new screen in from the right (back taps from the left);
    /// timed steps (Figma's flipbook frames, timers) cross-fade.</summary>
    public enum ScreenTransition { Fade, Push, Back }

    /// <summary>
    /// One device screen (phone or slate). Shows its half of each board, forwards taps to its node,
    /// and applies variables, the timer and hi-fi decorators. On a real device it fills the screen;
    /// in the Editor it sits in a bezel next to the other device.
    /// </summary>
    public sealed class PebbleDeviceView
    {
        static readonly Color Ink = new Color32(0x2B, 0x2A, 0x28, 0xFF);
        static readonly Color Muted = new Color32(0x8A, 0x87, 0x84, 0xFF);

        readonly PebblePrototypePlayer player;
        public readonly PebbleNode Node;
        public readonly bool IsPhone;
        /// <summary>Clip area at Figma size (402x874 phone, 1194x834 slate).</summary>
        public readonly VisualElement Screen;
        readonly VisualElement corner;
        /// <summary>Slate only: the dark "asleep" screen shown until the slate is tapped awake.</summary>
        VisualElement sleep;
        bool waking;
        /// <summary>Phone only: the notification banner (daily nudge) that slides down from the top.</summary>
        VisualElement banner;
        Label bannerTitle, bannerBody;
        IVisualElementScheduledItem bannerHide;
        VisualElement layer;
        BoardView current;
        readonly List<VisualElement> hotspots = new List<VisualElement>();
        readonly Dictionary<VisualElement, VisualElement> overlays = new Dictionary<VisualElement, VisualElement>();
        readonly Dictionary<TextElement, string> timerTexts = new Dictionary<TextElement, string>();
        /// <summary>The text this device showed for the current board, to tell a new screen from an overlay.</summary>
        HashSet<string> shownText;
        const float PushSeconds = 0.35f;

        public Vector2 Size => IsPhone ? Board.PhoneSize : Board.SlateSize;
        /// <summary>The board currently shown on this device.</summary>
        public BoardView Current => current;

        /// <summary>
        /// Figma-style hit testing: only hotspots (and everything inside them) catch taps, every other layer lets
        /// taps through. Without it, non-interactive layers that Figma draws on top (spacers, fades) swallow taps.
        /// Off only to measure the difference in the tap audit.
        /// </summary>
        public static bool FigmaPicking = true;

        public PebbleDeviceView(PebblePrototypePlayer player, PebbleNode node, bool isPhone, VisualElement parent, bool bezel)
        {
            this.player = player;
            Node = node;
            IsPhone = isPhone;

            Screen = new VisualElement();
            Screen.style.width = Size.x;
            Screen.style.height = Size.y;
            Screen.style.overflow = Overflow.Hidden;
            Screen.style.backgroundColor = Color.white;

            if (bezel)
            {
                var column = new VisualElement();
                column.style.alignItems = Align.Center;
                var label = new Label(isPhone ? "phone" : "slate");
                label.style.fontSize = 15f;
                label.style.color = Muted;
                label.style.marginBottom = 8f;
                player.SetUiFont(label);
                var frame = new VisualElement();
                var pad = isPhone ? 10f : 12f;
                frame.style.paddingLeft = pad;
                frame.style.paddingRight = pad;
                frame.style.paddingTop = pad;
                frame.style.paddingBottom = pad;
                frame.style.backgroundColor = Ink;
                SetRadius(frame, isPhone ? 54f : 34f);
                SetRadius(Screen, isPhone ? 44f : 22f);
                frame.Add(Screen);
                column.Add(label);
                column.Add(frame);
                parent.Add(column);
                BuildChrome();
                return;
            }

            // Full-screen device build: scaled to fit by FitInto, with a hidden wizard corner (long-press top right).
            Screen.style.position = Position.Absolute;
            Screen.style.transformOrigin = new TransformOrigin(0, 0, 0);
            parent.Add(Screen);
            corner = new VisualElement();
            corner.style.position = Position.Absolute;
            corner.style.right = 0f;
            corner.style.top = 0f;
            corner.style.width = 56f;
            corner.style.height = 56f;
            Screen.Add(corner);
            WireLongPress(corner);
            BuildChrome();
        }

        // ---- Slate sleep screen and phone notification banner ---------------------------------------

        static readonly Color SleepColor = new Color32(0x16, 0x15, 0x14, 0xFF);
        static readonly Color Paper = new Color32(0xF4, 0xF1, 0xEC, 0xFF);

        void BuildChrome()
        {
            if (IsPhone) BuildBanner();
            else BuildSleep();
            FrontChrome();
        }

        void BuildSleep()
        {
            sleep = new VisualElement { name = "pebble-sleep" };
            sleep.style.position = Position.Absolute;
            sleep.style.left = 0f;
            sleep.style.top = 0f;
            sleep.style.right = 0f;
            sleep.style.bottom = 0f;
            sleep.style.backgroundColor = SleepColor;
            sleep.style.alignItems = Align.Center;
            sleep.style.justifyContent = Justify.Center;
            var title = new Label("pebble.");
            title.style.fontSize = 72f;
            title.style.color = new Color(Paper.r, Paper.g, Paper.b, 0.22f);
            player.SetHeadingFont(title);
            var hint = new Label("tap to wake");
            hint.style.fontSize = 20f;
            hint.style.marginTop = 18f;
            hint.style.color = new Color(Paper.r, Paper.g, Paper.b, 0.45f);
            player.SetUiFont(hint);
            foreach (var l in new[] { title, hint })
            {
                l.pickingMode = PickingMode.Ignore;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                sleep.Add(l);
            }
            sleep.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
            sleep.style.transitionDuration = new List<TimeValue> { new TimeValue(0.45f, TimeUnit.Second) };
            sleep.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOut) };
            sleep.RegisterCallback<ClickEvent>(e =>
            {
                e.StopPropagation();
                if (Node.SlateAwake || waking) return;
                waking = true;
                sleep.style.opacity = 0f;
                Node.WakeSlate();
                sleep.schedule.Execute(() =>
                {
                    waking = false;
                    SyncSleep();
                }).ExecuteLater(500);
            });
            Screen.Add(sleep);
            SyncSleep();
        }

        /// <summary>Dark while the slate sleeps; hidden (after its fade) once it's awake.</summary>
        void SyncSleep()
        {
            if (sleep == null || waking) return;
            var awake = Node.SlateAwake;
            sleep.style.display = awake ? DisplayStyle.None : DisplayStyle.Flex;
            sleep.style.opacity = 1f;
        }

        void BuildBanner()
        {
            banner = new VisualElement { name = "pebble-banner" };
            banner.style.position = Position.Absolute;
            banner.style.left = 10f;
            banner.style.right = 10f;
            banner.style.top = 56f;
            banner.style.flexDirection = FlexDirection.Row;
            banner.style.alignItems = Align.Center;
            banner.style.paddingLeft = 14f;
            banner.style.paddingRight = 16f;
            banner.style.paddingTop = 13f;
            banner.style.paddingBottom = 13f;
            banner.style.backgroundColor = new Color(0.97f, 0.96f, 0.95f, 0.97f);
            SetRadius(banner, 24f);
            var line = new Color(0f, 0f, 0f, 0.08f);
            banner.style.borderLeftColor = line;
            banner.style.borderRightColor = line;
            banner.style.borderTopColor = line;
            banner.style.borderBottomColor = line;
            banner.style.borderLeftWidth = 1f;
            banner.style.borderRightWidth = 1f;
            banner.style.borderTopWidth = 1f;
            banner.style.borderBottomWidth = 1f;

            var icon = new VisualElement();
            icon.style.width = 40f;
            icon.style.height = 40f;
            icon.style.flexShrink = 0f;
            icon.style.marginRight = 12f;
            icon.style.backgroundColor = (Color)new Color32(0x76, 0xB8, 0xE1, 0xFF);
            icon.style.alignItems = Align.Center;
            icon.style.justifyContent = Justify.Center;
            icon.style.overflow = Overflow.Hidden;
            SetRadius(icon, 10f);
            // The app's icon (Resources/app-icon.png); "p." if it's missing.
            var glyph = new Label("p.");
            var art = Resources.Load<Texture2D>("app-icon");
            if (art != null)
            {
                icon.style.backgroundImage = new StyleBackground(art);
                glyph.style.display = DisplayStyle.None;
            }
            glyph.style.fontSize = 22f;
            glyph.style.color = Color.white;
            glyph.style.unityTextAlign = TextAnchor.MiddleCenter;
            player.SetHeadingFont(glyph);
            icon.Add(glyph);

            var text = new VisualElement();
            text.style.flexGrow = 1f;
            text.style.flexShrink = 1f;
            var head = new VisualElement();
            head.style.flexDirection = FlexDirection.Row;
            head.style.justifyContent = Justify.SpaceBetween;
            bannerTitle = new Label();
            bannerTitle.style.fontSize = 16f;
            bannerTitle.style.color = Ink;
            player.SetHeadingFont(bannerTitle);
            var when = new Label("now");
            when.style.fontSize = 13f;
            when.style.color = Muted;
            player.SetUiFont(when);
            head.Add(bannerTitle);
            head.Add(when);
            bannerBody = new Label();
            bannerBody.style.fontSize = 15f;
            bannerBody.style.color = Ink;
            bannerBody.style.whiteSpace = WhiteSpace.Normal;
            bannerBody.style.marginTop = 2f;
            player.SetUiFont(bannerBody);
            text.Add(head);
            text.Add(bannerBody);
            banner.Add(icon);
            banner.Add(text);
            foreach (var l in new[] { glyph, bannerTitle, when, bannerBody }) l.pickingMode = PickingMode.Ignore;

            banner.style.translate = new Translate(0f, -180f);
            banner.style.display = DisplayStyle.None;
            banner.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate") };
            banner.style.transitionDuration = new List<TimeValue> { new TimeValue(0.4f, TimeUnit.Second) };
            banner.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOutCubic) };
            banner.RegisterCallback<ClickEvent>(e =>
            {
                e.StopPropagation();
                HideBanner();
            });
            Screen.Add(banner);
        }

        /// <summary>An iOS-style notification banner at the top of the phone (the Editor's stand-in for the real one).</summary>
        public void ShowBanner(string title, string body)
        {
            if (banner == null) return;
            bannerTitle.text = title;
            bannerBody.text = body;
            bannerHide?.Pause();
            banner.style.display = DisplayStyle.Flex;
            banner.style.translate = new Translate(0f, -180f);
            FrontChrome();
            banner.schedule.Execute(() => banner.style.translate = new Translate(0f, 0f)).ExecuteLater(30);
            bannerHide = banner.schedule.Execute(HideBanner);
            bannerHide.ExecuteLater(5000);
        }

        public bool BannerShowing => banner != null && banner.style.display.value == DisplayStyle.Flex;

        public void HideBanner()
        {
            if (banner == null || banner.style.display == DisplayStyle.None) return;
            bannerHide?.Pause();
            banner.style.translate = new Translate(0f, -180f);
            banner.schedule.Execute(() => banner.style.display = DisplayStyle.None).ExecuteLater(450);
        }

        /// <summary>Sleep screen, banner and the wizard corner stay above the boards.</summary>
        void FrontChrome()
        {
            sleep?.BringToFront();
            banner?.BringToFront();
            corner?.BringToFront();
        }

        /// <summary>Scale the screen to fit the panel, centered (device builds).</summary>
        public void FitInto(Vector2 area)
        {
            if (area.x < 1f || area.y < 1f) return;
            var s = Mathf.Min(area.x / Size.x, area.y / Size.y);
            Screen.style.left = (area.x - Size.x * s) * 0.5f;
            Screen.style.top = (area.y - Size.y * s) * 0.5f;
            Screen.style.scale = new Scale(new Vector2(s, s));
        }

        void WireLongPress(VisualElement zone)
        {
            var pressed = false;
            var pointer = PointerId.invalidPointerId;
            zone.RegisterCallback<PointerDownEvent>(e =>
            {
                pressed = true;
                pointer = e.pointerId;
                zone.CapturePointer(pointer);
                zone.schedule.Execute(() =>
                {
                    if (!pressed) return;
                    pressed = false;
                    if (zone.HasPointerCapture(pointer)) zone.ReleasePointer(pointer);
                    player.OpenWizard(Node, Screen);
                }).ExecuteLater(800);
                e.StopPropagation();
            });
            zone.RegisterCallback<PointerUpEvent>(e =>
            {
                pressed = false;
                if (zone.HasPointerCapture(e.pointerId)) zone.ReleasePointer(e.pointerId);
            });
            zone.RegisterCallback<PointerCancelEvent>(_ => pressed = false);
            zone.RegisterCallback<ClickEvent>(e => e.StopPropagation());
        }

        public void Show(Board next, float fade, ScreenTransition transition = ScreenTransition.Fade)
        {
            var uxml = player.Screens != null ? player.Screens.Get(next.Key) : null;
            if (uxml == null)
            {
                Debug.LogError($"[pebble] No UXML for board '{next.Key}'. Run Pebble > Build Prototype Scene.");
                return;
            }

            var incoming = uxml.Instantiate();
            // Figma's board frame is white around the phone and slate parts; in a push that white slid over the old
            // screen as a bar beside the new one. Clear, the two screens slide edge to edge.
            if (incoming.childCount > 0) incoming[0].style.backgroundColor = Color.clear;
            incoming.AddToClassList("pebble-board"); // PebbleRuntimeTheme.tss strips Unity's default label spacing here
            var origin = IsPhone ? next.PhoneOrigin : Board.SlateOrigin;
            incoming.style.position = Position.Absolute;
            incoming.style.left = -origin.x;
            incoming.style.top = -origin.y;
            incoming.style.width = Board.Size.x;
            incoming.style.height = Board.Size.y;

            var view = new BoardView(next, incoming, IsPhone, Node) { Source = uxml };
            view.Prefetch(next.AllPaths());
            foreach (var p in IsPhone ? next.SlateParts : next.PhoneParts)
            {
                var e = view.Get(p);
                if (e != null) e.style.display = DisplayStyle.None;
            }
            player.ApplyFonts(view);
            foreach (var kv in next.TextHeights)
                if (view.IsMine(kv.Key) && view.Get(kv.Key) is TextElement label) PebbleHifi.SetLineBox(label, kv.Value);
            if (FigmaPicking) PebbleHifi.SetPicking(incoming, false);

            ClearOverlays();
            hotspots.Clear();
            timerTexts.Clear();
            // Decorators first: some taps listen on elements they add.
            foreach (var d in next.Decorators) d.Attach(view);
            for (var i = 0; i < next.Taps.Count; i++)
            {
                var tap = next.Taps[i];
                if (!view.IsMine(tap.Path)) continue;
                var e = view.Resolve(tap);
                if (e == null)
                {
                    Debug.LogWarning($"[pebble] {next.Key}: no element for tap '{tap.Name}'.");
                    continue;
                }
                var index = i;
                // A finger that drags (scrolling the cairn or the garden) isn't a tap.
                Vector2? downAt = null;
                e.RegisterCallback<PointerDownEvent>(evt => downAt = (Vector2)evt.position, TrickleDown.TrickleDown);
                e.RegisterCallback<ClickEvent>(evt =>
                {
                    evt.StopPropagation();
                    var dragged = downAt.HasValue && ((Vector2)evt.position - downAt.Value).sqrMagnitude > 12f * 12f;
                    downAt = null;
                    if (dragged) return;
                    if (view == current) Node.Tap(next.Key, index);
                });
                hotspots.Add(e);
                if (FigmaPicking) PebbleHifi.SetPicking(e, true);
            }

            var previous = layer;
            layer = incoming;
            current = view;
            Apply(next);
            Screen.Add(incoming);
            FrontChrome();
            // Styles from the imported UXML resolve once the board is in the panel: re-apply what depends on them.
            EventCallback<GeometryChangedEvent> settle = null;
            settle = _ =>
            {
                incoming.UnregisterCallback(settle);
                Apply(next);
            };
            incoming.RegisterCallback(settle);

            // Push only when this device's screen really changes. A board that keeps most of the old text is the
            // same screen with something on top (a pop-up, a toast) or the slate's unchanged half: those fade.
            var text = VisibleText(view);
            var push = transition != ScreenTransition.Fade && !SameScreen(shownText, text);
            shownText = text;
            if (previous == null || fade <= 0f)
            {
                previous?.RemoveFromHierarchy();
                return;
            }
            if (push)
            {
                Push(previous, incoming, transition == ScreenTransition.Back, Mathf.Max(fade, PushSeconds));
                return;
            }
            incoming.style.opacity = 0f;
            incoming.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
            incoming.style.transitionDuration = new List<TimeValue> { new TimeValue(fade, TimeUnit.Second) };
            incoming.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOut) };
            EventCallback<GeometryChangedEvent> start = null;
            start = _ =>
            {
                incoming.UnregisterCallback(start);
                incoming.schedule.Execute(() => incoming.style.opacity = 1f);
            };
            incoming.RegisterCallback(start);
            Screen.schedule.Execute(() => previous.RemoveFromHierarchy()).ExecuteLater((long)(fade * 1000f) + 60);
        }

        /// <summary>
        /// Everything moves on the right-hand side: a new screen slides in from the right over the old one; going back,
        /// the current screen slides out to the right and uncovers the one underneath.
        /// </summary>
        void Push(VisualElement from, VisualElement to, bool back, float seconds)
        {
            var w = Size.x;
            if (back)
            {
                // Going back: the screen you're leaving slides out to the right, uncovering the one underneath.
                from.BringToFront();
                FrontChrome();
            }
            else to.style.translate = new Translate(w, 0f);
            foreach (var e in new[] { from, to })
            {
                e.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate") };
                e.style.transitionDuration = new List<TimeValue> { new TimeValue(seconds, TimeUnit.Second) };
                e.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOutCubic) };
            }
            EventCallback<GeometryChangedEvent> start = null;
            start = _ =>
            {
                to.UnregisterCallback(start);
                to.schedule.Execute(() =>
                {
                    if (back)
                    {
                        from.style.translate = new Translate(w, 0f);
                        return;
                    }
                    to.style.translate = new Translate(0f, 0f);
                    from.style.translate = new Translate(-w, 0f);
                });
            };
            to.RegisterCallback(start);
            Screen.schedule.Execute(() => from.RemoveFromHierarchy()).ExecuteLater((long)(seconds * 1000f) + 60);
        }

        /// <summary>Visible label text on this device's half of a board (clocks and the fake status dots left out).</summary>
        HashSet<string> VisibleText(BoardView view)
        {
            var set = new HashSet<string>();
            foreach (var part in IsPhone ? view.Board.PhoneParts : view.Board.SlateParts)
            {
                var root = view.Get(part);
                if (root == null) continue;
                root.Query<TextElement>().ForEach(t =>
                {
                    var s = t.text?.Trim();
                    if (string.IsNullOrEmpty(s) || s == "\u25CF\u25CF\u25CF" || IsClock(s)) return;
                    for (var p = (VisualElement)t; p != null; p = p.parent)
                    {
                        if (p.style.display.keyword == StyleKeyword.Undefined && p.style.display.value == DisplayStyle.None) return;
                        if (p == root) break;
                    }
                    set.Add(s);
                });
            }
            return set;
        }

        static bool IsClock(string s)
        {
            var colon = s.IndexOf(':');
            if (colon < 1 || colon != s.Length - 3) return false;
            foreach (var c in s) if (c != ':' && !char.IsDigit(c)) return false;
            return true;
        }

        /// <summary>True when most of the smaller screen's text is on the other screen too.</summary>
        static bool SameScreen(HashSet<string> a, HashSet<string> b)
        {
            if (a == null || b == null) return false;
            var small = a.Count <= b.Count ? a : b;
            var large = small == a ? b : a;
            if (small.Count == 0) return large.Count == 0;
            var shared = 0;
            foreach (var s in small) if (large.Contains(s)) shared++;
            return shared >= 0.6f * small.Count;
        }

        public void Apply(Board b)
        {
            SyncSleep();
            if (current == null || current.Board != b) return;
            foreach (var kv in b.VisibleIf)
            {
                if (!current.IsMine(kv.Value)) continue;
                var e = current.Get(kv.Value);
                if (e == null) continue;
                if (kv.Key == "timer3" && e is TextElement label)
                {
                    // Figma only built the 3-minute label; the hi-fi fills in the real length or the live countdown.
                    label.style.display = DisplayStyle.Flex;
                    label.text = TimerLabel(label, b);
                    continue;
                }
                e.style.display = Node.B(kv.Key) ? DisplayStyle.Flex : DisplayStyle.None;
            }
            foreach (var kv in b.TextFrom)
                if (current.Get(kv.Value) is TextElement te) te.text = Node.S(kv.Key);
            // After visibility: Figma only spaces the children that are showing.
            foreach (var g in b.Gaps)
                if (current.IsMine(g.Path)) PebbleHifi.ApplyGap(current.Get(g.Path), g);
            foreach (var d in b.Decorators) d.Refresh(current);
            if (player.ShowHotspots) ShowHotspots(true);
        }

        string TimerLabel(TextElement label, Board b)
        {
            if (!timerTexts.TryGetValue(label, out var original))
            {
                original = label.text;
                timerTexts[label] = original;
            }
            if (b.LiveTimer) return PebbleHifi.Clock(Node.TimerOn || Node.TimerLeft > 0f ? Node.TimerLeft : Node.TimerDuration());
            return original.Replace("3:00", PebbleHifi.Clock(Node.TimerDuration()));
        }

        public void ShowHotspots(bool on)
        {
            if (!on)
            {
                ClearOverlays();
                return;
            }
            foreach (var e in hotspots)
            {
                if (overlays.ContainsKey(e)) continue;
                var o = new VisualElement { pickingMode = PickingMode.Ignore };
                o.style.position = Position.Absolute;
                o.style.left = 0f;
                o.style.top = 0f;
                o.style.right = 0f;
                o.style.bottom = 0f;
                o.style.backgroundColor = new Color(0.18f, 0.5f, 0.93f, 0.2f);
                var c = new Color(0.18f, 0.5f, 0.93f, 0.9f);
                o.style.borderLeftColor = c;
                o.style.borderRightColor = c;
                o.style.borderTopColor = c;
                o.style.borderBottomColor = c;
                o.style.borderLeftWidth = 2f;
                o.style.borderRightWidth = 2f;
                o.style.borderTopWidth = 2f;
                o.style.borderBottomWidth = 2f;
                SetRadius(o, 8f);
                e.Add(o);
                overlays[e] = o;
            }
        }

        void ClearOverlays()
        {
            foreach (var o in overlays.Values) o.RemoveFromHierarchy();
            overlays.Clear();
        }

        static void SetRadius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = r;
            e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = r;
            e.style.borderBottomRightRadius = r;
        }
    }
}
