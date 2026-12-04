using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Sharing a garden with Sam: "share with Sam" (20, 20b) lists the drawings you actually kept, unchecked until you
    /// pick them; the garden with Sam (19) is a pond garden bigger than the screen that you drag around, with your
    /// shared drawings and Sam's pebbles on its banks; your pebble (19b) shows that drawing; Sam's pebble (21) sits in
    /// a white box like a drawing in my garden. "invite someone" gets a white outline on the green.
    /// </summary>
    public static partial class PebbleHifi
    {
        /// <summary>The drawings ticked on the picker ("share_pick") and the ones shared ("shared_ids"): ids, comma separated.</summary>
        const string SharePickVar = "share_pick", SharedVar = "shared_ids", SharedSelVar = "shared_sel";
        /// <summary>What "copy link" puts on the clipboard. It opens nothing on purpose (".example" never resolves), and
        /// nothing in the app takes it back in: there's no joining from a link or a code.</summary>
        public const string InviteLink = "https://pebble.example/invite/PEB-4821";

        /// <summary>Taps run on the phone (the host), so this is the iPhone's clipboard.</summary>
        static void CopyInviteLink(IFlow f) => GUIUtility.systemCopyBuffer = InviteLink;

        static List<string> IdList(string s) =>
            new List<string>((s ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>The drawings shared with Sam that are still in my garden, oldest first.</summary>
        static List<PebbleNode.KeptDrawing> SharedDrawings(PebbleNode n)
        {
            var ids = IdList(n.S(SharedVar));
            return n.Garden.FindAll(d => ids.Contains(d.id));
        }

        static PebbleNode.KeptDrawing SharedSelected(PebbleNode n)
        {
            var id = n.S(SharedSelVar);
            return n.Garden.Find(d => d.id == id);
        }

        static void ApplyShared(Dictionary<string, Board> boards)
        {
            // "invite someone": a white outline, so the blue button stands off the green garden.
            foreach (var (key, button) in new[] { ("16-shared-gardens", new[] { 0, 2, 9 }), ("16b-shared-gardens--list", new[] { 0, 0, 9 }) })
                boards[key].Decorate(new TweakDecorator(true, new[] { button }, v =>
                {
                    if (v.Get(button) is VisualElement b) SetBorder(b.style, 3f, Color.white, 30f);
                }));

            // The picker starts with nothing ticked when inviting Sam, and with what you already share when you come from
            // the garden; "share these" shares what's ticked.
            Before(boards, "17-invite", "btn: Sam", f =>
            {
                f.Set(SharePickVar, string.Empty);
            });
            // Once you share a garden with Sam, Sam's row on the invite page opens it instead of inviting Sam again.
            {
                var sam = boards["17-invite"].Taps.Find(t => t.Name == "btn: Sam");
                var invite = sam.Run;
                sam.Run = f =>
                {
                    if (f.B("has_garden")) f.Go("19-garden-with-Sam", 0.25f);
                    else invite(f);
                };
            }

            // "copy link" and "copy again" really copy the invite link; "copy again" keeps the pop-up open.
            Before(boards, "17-invite", "btn: copy link", CopyInviteLink);
            Replace(boards, "17s-link-copied", "btn: copy again", CopyInviteLink);
            Before(boards, "19-garden-with-Sam", "btn: choose what you share", f => f.Set(SharePickVar, f.S(SharedVar)));
            foreach (var key in new[] { "20-pick-pebbles-for-Sam--pooled", "20b-pick-pebbles--from-garden" })
            {
                Before(boards, key, "btn: share these", f => f.Set(SharedVar, f.S(SharePickVar)));
                boards[key].Decorate(new SharePickDecorator(new[] { 0, 2, 6, 1 }));
            }

            // The garden with Sam: drag it around; your pebbles open your drawing, Sam's open Sam's.
            var garden = boards["19-garden-with-Sam"];
            var mine = boards["13-my-garden"];
            garden.Decorate(new SharedGardenDecorator(new[] { 0, 0, 1 }, new[] { 0, 0, 9 },
                new[] { PathOf(mine, "btn: pebble 1"), PathOf(mine, "btn: pebble 2") }, new[] { 0, 0, 7, 0 }, new[] { 0, 0, 7, 3 }));
            // "choose what you share": a white outline, so the blue button stands off the green (like "invite someone").
            int[] chooseButton = PathOf(garden, "btn: choose what you share");
            garden.Decorate(new TweakDecorator(true, new[] { chooseButton }, v =>
            {
                if (v.Get(chooseButton) is VisualElement b) SetBorder(b.style, 3f, Color.white, 30f);
            }));
            // No "tap a pebble to pick it up" over the garden: the pebbles pass under it, and it distracted.
            int[] hint = { 0, 0, 11 };
            garden.Decorate(new TweakDecorator(true, new[] { hint }, v =>
            {
                if (v.Get(hint) is VisualElement h) h.style.display = DisplayStyle.None;
            }));

            // Your pebble in the shared garden: the drawing, then its prompt and details (date, time of day, timer, shared
            // with Sam) in a white box like my garden's drawing (14), which grows with a long prompt.
            var yours = boards["19b-your-pebble-in-garden"];
            yours.Decorate(new PreviewDecorator(PebbleNodes.DetailDrawing, n => SharedSelected(n)?.strokes));
            yours.Decorate(new LabelDecorator("draw a muscular butterfly", (n, figma) =>
                string.IsNullOrEmpty(SharedSelected(n)?.prompt) ? figma : SharedSelected(n).prompt));
            yours.Decorate(new LabelDecorator("3 min · in your garden", (n, figma) =>
                SharedSelected(n) is PebbleNode.KeptDrawing d ? DetailCaption(d) + "\nshared with Sam" : figma));
            int[] yourPrompt = { 0, 0, 7 }, yourGap = { 0, 0, 8 }, yourCaption = { 0, 0, 9 };
            yours.Decorate(new TweakDecorator(true, new[] { yourPrompt, yourGap, yourCaption }, v =>
            {
                if (v.Get(yourPrompt) is Label p && v.Get(yourCaption) is Label c) DetailBoxDecorator.Wrap(p, v.Get(yourGap), c);
            }));

            // Sam's pebble: Sam's "S", prompt and line sit in a white box too; the prompt wraps (the box grows) instead of
            // running off the screen.
            int[] samText = { 0, 0, 7 }, samPrompt = { 0, 0, 7, 1, 0 }, samLine = { 0, 0, 7, 1, 1 };
            boards["21-Sam-s-pebble"].Decorate(new TweakDecorator(true, new[] { samText, samPrompt, samLine }, v =>
            {
                if (!(v.Get(samText) is VisualElement row)) return;
                var s = row.style;
                s.backgroundColor = Color.white;
                SetBorder(s, 0f, Color.clear, 16f);
                s.paddingTop = 16f;
                s.paddingBottom = 16f;
                s.paddingLeft = 18f;
                s.paddingRight = 18f;
                foreach (var path in new[] { samPrompt, samLine })
                    if (v.Get(path) is Label l)
                    {
                        l.style.whiteSpace = WhiteSpace.Normal;
                        l.style.height = StyleKeyword.Auto;
                        l.style.alignSelf = Align.Stretch;
                    }
                if (v.Get(samPrompt)?.parent is VisualElement words) words.style.flexShrink = 1f;
            }));

            // Sam's pebble: the drawing in a white box like my garden's (Figma had it on Sam's pink), without "only the
            // two of you can see this garden"; Sam's "S" stays.
            int[] picture = { 0, 0, 5 }, note = { 0, 0, 9 };
            boards["21-Sam-s-pebble"].Decorate(new TweakDecorator(true, new[] { picture, note }, v =>
            {
                if (v.Get(note) is VisualElement n) n.style.display = DisplayStyle.None;
                if (!(v.Get(picture) is VisualElement host)) return;
                // The same drawing on white: the drawing detail's (14) picture, inside the box.
                var source = Screens != null ? Screens.Get("14-drawing-detail") : null;
                var art = source == null ? null : Board.Resolve(source.Instantiate(), picture);
                if (art == null) return;
                art.RemoveFromHierarchy();
                art.name = "sam drawing";
                SetPicking(art, false);
                // That picture is a card with its own thin frame; a little larger than its window, the frame falls
                // outside and only the drawing shows, inset like a kept drawing's.
                var window = new VisualElement { name = "sam drawing window", pickingMode = PickingMode.Ignore };
                var w = window.style;
                w.position = Position.Absolute;
                w.left = 14f;
                w.top = 14f;
                w.right = 14f;
                w.bottom = 14f;
                w.overflow = Overflow.Hidden;
                var a = art.style;
                a.position = Position.Absolute;
                a.left = Length.Percent(-8f);
                a.top = Length.Percent(-8f);
                a.right = Length.Percent(-8f);
                a.bottom = Length.Percent(-8f);
                a.height = StyleKeyword.Auto;
                window.Add(art);
                host.style.backgroundImage = new StyleBackground(StyleKeyword.None);
                host.style.backgroundColor = Color.white;
                SetBorder(host.style, 2f, InkColor, 16f);
                host.Add(window);
            }));
        }

        /// <summary>
        /// The Editor has no touch: a mouse drag pans a scroll view too. <paramref name="dragged"/> is set while a drag is
        /// on (and for the click that ends it), so a drag that ends on a pebble doesn't open it.
        /// </summary>
        static void PanWithMouse(ScrollView scroll, Action<bool> dragged)
        {
            var down = false;
            var moved = false;
            Vector2 start = default, from = default;
            scroll.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.pointerType != UnityEngine.UIElements.PointerType.mouse || e.button != 0) return;
                down = true;
                moved = false;
                dragged(false);
                start = e.position;
                from = scroll.scrollOffset;
            }, TrickleDown.TrickleDown);
            scroll.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!down) return;
                var d = (Vector2)e.position - start;
                if (!moved && d.magnitude < 6f) return;
                if (!moved)
                {
                    moved = true;
                    dragged(true);
                    scroll.CapturePointer(e.pointerId);
                }
                scroll.scrollOffset = from - d;
            }, TrickleDown.TrickleDown);
            scroll.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!down) return;
                down = false;
                if (scroll.HasPointerCapture(e.pointerId)) scroll.ReleasePointer(e.pointerId);
                scroll.schedule.Execute(() => dragged(false));
            }, TrickleDown.TrickleDown);
        }

        /// <summary>A click that isn't the end of a drag (a finger or the mouse that moved more than a few points).</summary>
        static void OnTapOnly(VisualElement e, Func<bool> dragging, Action run)
        {
            Vector2? downAt = null;
            e.RegisterCallback<PointerDownEvent>(evt => downAt = evt.position, TrickleDown.TrickleDown);
            e.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                var moved = downAt.HasValue && ((Vector2)evt.position - downAt.Value).sqrMagnitude > 12f * 12f;
                downAt = null;
                if (!moved && !dragging()) run();
            });
        }

        /// <summary>
        /// 20 and 20b, "share with Sam": a card per drawing kept (newest first) with the drawing, the day and the prompt,
        /// in place of Figma's sample cards; tapping one ticks or unticks it. They scroll, and say so when nothing is kept.
        /// </summary>
        sealed class SharePickDecorator : IBoardDecorator
        {
            readonly int[] model;

            sealed class State
            {
                public VisualElement Grid;
                public Label Empty, Caption;
                public string Sig;
                public readonly List<VisualElement> Cards = new List<VisualElement>();
                public readonly Dictionary<string, VisualElement> Ticks = new Dictionary<string, VisualElement>();
            }

            /// <param name="model">A Figma card in the grid (with its tick).</param>
            public SharePickDecorator(int[] model) => this.model = model;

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
                st.Empty = new Label("nothing to share yet. keep a drawing and it shows up here.");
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
                if (sig.ToString() != st.Sig)
                {
                    st.Sig = sig.ToString();
                    foreach (var c in st.Cards) c.RemoveFromHierarchy();
                    st.Cards.Clear();
                    st.Ticks.Clear();
                    for (var i = garden.Count - 1; i >= 0; i--)
                    {
                        var d = garden[i];
                        var card = CopyOf(v, model);
                        if (card == null || card.childCount < 5) continue;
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
                        card.name = "share: " + d.id;
                        SetPicking(card, true);
                        var id = d.id;
                        OnTapOnly(card, () => false, () =>
                        {
                            var picked = IdList(v.Node.S(SharePickVar));
                            if (!picked.Remove(id)) picked.Add(id);
                            v.Node.Set(SharePickVar, string.Join(",", picked));
                        });
                        st.Grid.Add(card);
                        st.Cards.Add(card);
                        st.Ticks[id] = card[4];
                    }
                    foreach (var g in v.Board.Gaps)
                        if (v.Get(g.Path) == st.Grid) ApplyGap(st.Grid, g);
                }
                var ticked = IdList(v.Node.S(SharePickVar));
                foreach (var kv in st.Ticks) kv.Value.style.display = ticked.Contains(kv.Key) ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>
        /// 19, the garden with Sam: a pond garden bigger than the screen (Resources/pond-world.png, 2 px per point, built by
        /// Tools/makepond.py from Figma's one-screen pond; that picture if it's missing) that you drag around in both
        /// directions. Your shared drawings and Sam's three pebbles take turns on the spots around the middle, on grass clear
        /// of the water and rocks. They are my garden's pebbles (each of yours looks as it does in my garden) with the outline
        /// in the legend's colour: red yours, blue Sam's; the legend's swatches are the same pebbles. Yours open your drawing
        /// (19b), Sam's open 21.
        /// </summary>
        sealed class SharedGardenDecorator : IBoardDecorator
        {
            const float PxPerPoint = 2f;
            static readonly Vector2 OneScreen = new Vector2(402f, 874f);
            // My garden's two pebbles (Figma 13), at my garden's scale.
            static readonly Vector2[] Native = { new Vector2(140f, 79f), new Vector2(150f, 85f) };
            const float PebbleScale = 0.86f;
            static readonly Color YoursColor = new Color32(0xFF, 0x00, 0x00, 0xFF), SamsColor = new Color32(0x27, 0x00, 0xD4, 0xFF);
            /// <summary>Where the garden opens and what the spots are sorted around (points).</summary>
            static readonly Vector2 Middle = new Vector2(603f, 814f);
            const int SamPebbles = 3;
            // From Tools/makepond.py: a staggered grid over the grass, nearest the middle first (points).
            static readonly Vector2[] Spots =
            {
                new Vector2(600f, 775f), new Vector2(675f, 900f), new Vector2(525f, 900f), new Vector2(675f, 650f), new Vector2(600f, 1025f), new Vector2(825f, 900f),
                new Vector2(375f, 900f), new Vector2(750f, 1025f), new Vector2(450f, 1025f), new Vector2(825f, 650f), new Vector2(900f, 775f), new Vector2(750f, 525f),
                new Vector2(675f, 1150f), new Vector2(525f, 1150f), new Vector2(900f, 1025f), new Vector2(300f, 1025f), new Vector2(975f, 900f), new Vector2(825f, 1150f),
                new Vector2(375f, 1150f), new Vector2(975f, 650f), new Vector2(900f, 525f), new Vector2(675f, 400f), new Vector2(525f, 400f), new Vector2(1050f, 775f),
                new Vector2(600f, 1275f), new Vector2(450f, 1275f), new Vector2(1050f, 1025f), new Vector2(150f, 1025f), new Vector2(975f, 1150f), new Vector2(225f, 1150f),
                new Vector2(1125f, 900f), new Vector2(1050f, 525f), new Vector2(75f, 900f), new Vector2(600f, 275f), new Vector2(1125f, 650f), new Vector2(300f, 1275f),
                new Vector2(75f, 650f), new Vector2(450f, 275f), new Vector2(675f, 1400f), new Vector2(525f, 1400f), new Vector2(300f, 275f), new Vector2(1125f, 1150f),
                new Vector2(75f, 1150f), new Vector2(150f, 1275f), new Vector2(675f, 150f), new Vector2(525f, 150f), new Vector2(75f, 400f), new Vector2(825f, 150f),
                new Vector2(375f, 150f), new Vector2(150f, 275f), new Vector2(600f, 1525f), new Vector2(750f, 1525f), new Vector2(450f, 1525f), new Vector2(975f, 150f),
                new Vector2(225f, 150f), new Vector2(75f, 1400f), new Vector2(1125f, 150f), new Vector2(75f, 150f)
            };

            readonly int[] backdrop, plot, legendYours, legendSams;
            readonly int[][] designs;

            static bool loaded;
            static Texture2D worldArt;

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            static void ResetStatics()
            {
                loaded = false;
                worldArt = null;
            }

            sealed class State
            {
                public ScrollView Scroll;
                public VisualElement Ground, Backdrop;
                public string Sig;
                public bool Dragged;
                /// <summary>Where the garden opens: the middle of its pebbles (garden points).</summary>
                public Vector2 Focus;
            }

            /// <param name="backdrop">Figma's one-screen pond: hidden, the big pond garden replaces it.</param>
            /// <param name="plot">Figma's box of six pebbles: kept for its room in the layout, but invisible.</param>
            /// <param name="designs">My garden's two pebbles, on 13.</param>
            /// <param name="legendYours">The legend's swatch for yours; <paramref name="legendSams"/> for Sam's.</param>
            public SharedGardenDecorator(int[] backdrop, int[] plot, int[][] designs, int[] legendYours, int[] legendSams)
            {
                this.backdrop = backdrop;
                this.plot = plot;
                this.designs = designs;
                this.legendYours = legendYours;
                this.legendSams = legendSams;
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return backdrop;
                    yield return plot;
                    yield return legendYours;
                    yield return legendSams;
                }
            }

            /// <summary>One of my garden's pebbles (a copy of Figma 13's), its outline layer in <paramref name="outline"/>.</summary>
            VisualElement GardenPebble(int design, bool flip, Color outline)
            {
                var source = Screens != null ? Screens.Get("13-my-garden") : null;
                var e = source == null ? null : Board.Resolve(source.Instantiate(), designs[design & 1]);
                if (e == null) return null;
                e.RemoveFromHierarchy();
                var s = e.style;
                s.display = DisplayStyle.Flex;
                s.visibility = Visibility.Visible;
                s.position = Position.Absolute;
                s.left = 0f;
                s.top = 0f;
                if (flip) s.scale = new Scale(new Vector2(-1f, 1f));
                // Figma's pebble is a body, a shade and an outline (tinted #1A1A1A); the outline takes the colour.
                if (e.childCount > 2) e[2].style.unityBackgroundImageTintColor = outline;
                SetPicking(e, false);
                return e;
            }

            /// <summary>The legend's swatch becomes a small pebble with the same outline as the ones in the garden.</summary>
            void Swatch(BoardView v, int[] path, Color outline, string name)
            {
                if (!(v.Get(path) is VisualElement old) || !(old.hierarchy.parent is VisualElement row)) return;
                var holder = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
                var h = holder.style;
                h.width = 28f;
                h.height = 24f;
                h.flexShrink = 0f;
                var pebble = GardenPebble(0, false, outline);
                if (pebble != null)
                {
                    pebble.style.width = 28f;
                    pebble.style.height = 28f * Native[0].y / Native[0].x;
                    pebble.style.top = (24f - 28f * Native[0].y / Native[0].x) * 0.5f;
                    holder.Add(pebble);
                }
                row.hierarchy.Insert(row.hierarchy.IndexOf(old), holder);
                old.style.display = DisplayStyle.None;
            }

            static Texture2D WorldArt()
            {
                if (!loaded)
                {
                    loaded = true;
                    worldArt = Resources.Load<Texture2D>("pond-world");
                }
                return worldArt;
            }

            static Vector2 WorldSize(Texture2D art) => art != null ? new Vector2(art.width, art.height) / PxPerPoint : OneScreen;

            static Vector2 Spot(int slot) => Spots[slot % Spots.Length] + new Vector2(40f, 30f) * (slot / Spots.Length);

            public void Attach(BoardView v)
            {
                if (!v.IsPhone || !(v.Get(backdrop) is VisualElement picture) || picture.hierarchy.parent == null) return;
                Swatch(v, legendYours, YoursColor, "legend: yours");
                Swatch(v, legendSams, SamsColor, "legend: Sam's");
                if (v.Get(plot) is VisualElement box)
                {
                    box.style.visibility = Visibility.Hidden;
                    SetPicking(box, false);
                }
                var art = WorldArt();
                var world = WorldSize(art);
                var st = new State();
                st.Scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal)
                {
                    name = "shared garden",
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
                st.Ground = new VisualElement { name = "shared garden ground" };
                st.Ground.style.flexShrink = 0f;
                st.Ground.style.width = world.x;
                st.Ground.style.height = world.y;
                st.Backdrop = new VisualElement { name = "shared garden backdrop", pickingMode = PickingMode.Ignore };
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
                // In place of Figma's picture, behind the header, legend, hint and buttons.
                var parent = picture.hierarchy.parent;
                parent.hierarchy.Insert(parent.hierarchy.IndexOf(picture) + 1, st.Scroll);
                picture.style.display = DisplayStyle.None;
                PanWithMouse(st.Scroll, d => st.Dragged = d);
                st.Focus = art != null ? Middle : world * 0.5f;
                EventCallback<GeometryChangedEvent> settle = null;
                settle = _ =>
                {
                    st.Scroll.UnregisterCallback(settle);
                    // The scroll view clamps to its scrollers' range, which can lag a frame behind the layout: try until it takes.
                    var tries = 0;
                    void Go()
                    {
                        var view = st.Scroll.contentViewport.layout.size;
                        var content = st.Scroll.contentContainer.layout.size;
                        if (view.x > 1f && view.y > 1f && content.x > 1f && content.y > 1f)
                        {
                            var max = Vector2.Max(Vector2.zero, content - view);
                            var want = new Vector2(Mathf.Clamp(st.Focus.x - view.x * 0.5f, 0f, max.x), Mathf.Clamp(st.Focus.y - view.y * 0.5f, 0f, max.y));
                            st.Scroll.scrollOffset = want;
                            if ((st.Scroll.scrollOffset - want).sqrMagnitude < 1f) return;
                        }
                        if (++tries < 60) st.Scroll.schedule.Execute(Go).ExecuteLater(16);
                    }
                    st.Scroll.schedule.Execute(Go);
                };
                st.Scroll.RegisterCallback(settle);
                v.Data[this] = st;
                Refresh(v);
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var yours = SharedDrawings(v.Node);
                var sig = new StringBuilder();
                foreach (var d in yours) sig.Append(d.id).Append(',');
                if (sig.ToString() == st.Sig) return;
                st.Sig = sig.ToString();
                st.Ground.Clear();
                st.Ground.Add(st.Backdrop);
                // Yours and Sam's take turns on the spots nearest the middle; the garden opens with them centred.
                var slot = 0;
                var first = Spot(0);
                var bounds = new Rect(first, Vector2.zero);
                for (var i = 0; i < Mathf.Max(yours.Count, SamPebbles); i++)
                {
                    if (i < yours.Count)
                    {
                        var d = yours[i];
                        var id = d.id;
                        // The same pebble as in my garden.
                        Place(st, GardenPebble(d.design, d.flip, YoursColor), d.design, slot++, "pebble: " + id, () =>
                        {
                            v.Node.Set(SharedSelVar, id);
                            v.Node.Push("19b-your-pebble-in-garden");
                        }, ref bounds);
                    }
                    if (i < SamPebbles)
                        Place(st, GardenPebble(i & 1, i == 2, SamsColor), i & 1, slot++, "Sam's pebble " + (i + 1),
                            () => v.Node.Push("21-Sam-s-pebble"), ref bounds);
                }
                st.Focus = bounds.center;
            }

            static void Place(State st, VisualElement pebble, int design, int slot, string name, Action open, ref Rect bounds)
            {
                if (pebble == null) return;
                var size = Native[design & 1] * PebbleScale;
                var c = Spot(slot);
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, c.x - size.x * 0.5f), Mathf.Min(bounds.yMin, c.y - size.y * 0.5f),
                    Mathf.Max(bounds.xMax, c.x + size.x * 0.5f), Mathf.Max(bounds.yMax, c.y + size.y * 0.5f));
                var ps = pebble.style;
                ps.left = c.x - size.x * 0.5f;
                ps.top = c.y - size.y * 0.5f;
                ps.width = size.x;
                ps.height = size.y;
                pebble.name = name;
                SetPicking(pebble, true);
                OnTapOnly(pebble, () => st.Dragged, open);
                st.Ground.Add(pebble);
            }
        }
    }
}
