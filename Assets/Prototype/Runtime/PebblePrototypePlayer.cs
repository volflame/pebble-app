using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    public enum PebbleRole
    {
        /// <summary>iPhone → phone, iPad → slate, Editor/desktop → both.</summary>
        Auto,
        Phone,
        Slate,
        /// <summary>Phone and slate side by side, one shared state (Editor).</summary>
        Both,
        /// <summary>Phone and slate side by side, talking over the network to localhost (Editor sync test).</summary>
        BothNetwork
    }

    /// <summary>
    /// pebble hi-fi. One build plays either device: an iPhone is the phone (it owns the flow and hosts the
    /// connection) and an iPad is the slate (it joins the phone, draws, and mirrors the flow). The Editor
    /// shows both side by side.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(UIDocument))]
    public sealed class PebblePrototypePlayer : MonoBehaviour
    {
        /// <summary>The iPhone's own address on its Personal Hotspot.</summary>
        public const string DefaultHost = "172.20.10.1";
        const string RoleKey = "pebble.role";
        public const string RoleKeyName = RoleKey;
        const string HostKey = "pebble.host";

        [SerializeField] PebbleScreenLibrary screens;
        [SerializeField] Font madimiOne;
        [SerializeField] Font poetsenOne;
        [Tooltip("Role in the Editor and desktop builds while the saved role is Auto.")]
        [SerializeField] PebbleRole desktopRole = PebbleRole.Both;

        static readonly Color Ink = new Color32(0x2B, 0x2A, 0x28, 0xFF);
        static readonly Color Muted = new Color32(0x8A, 0x87, 0x84, 0xFF);
        static readonly Color Backdrop = new Color32(0xED, 0xEA, 0xE5, 0xFF);

        readonly List<PebbleNode> nodes = new List<PebbleNode>();
        readonly List<PebbleDeviceView> views = new List<PebbleDeviceView>();
        VisualElement root;
        Label boardLabel;
        Label statusLabel;
        Button hotspotsButton;
        PebbleWizard wizard;
        float statusAt;
        /// <summary>Milestones start from 0 each time the app opens (not on every role switch).</summary>
        static bool stonesReset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => stonesReset = false;
        float addressesAt = -100f;
        string addresses = "";

        public PebbleScreenLibrary Screens => screens;
        public IReadOnlyList<PebbleNode> Nodes => nodes;
        public PebbleRole Role { get; private set; }
        public bool ShowHotspots { get; private set; }

        public static PebbleRole SavedRole
        {
            get => (PebbleRole)PlayerPrefs.GetInt(RoleKey, 0);
            set
            {
                PlayerPrefs.SetInt(RoleKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static string SavedHost
        {
            get => PlayerPrefs.GetString(HostKey, DefaultHost);
            set
            {
                PlayerPrefs.SetString(HostKey, string.IsNullOrWhiteSpace(value) ? DefaultHost : value.Trim());
                PlayerPrefs.Save();
            }
        }

        void OnEnable()
        {
            root = GetComponent<UIDocument>().rootVisualElement;
            if (root == null) return;
            if (Application.isMobilePlatform)
            {
                Application.targetFrameRate = 60;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }
            Rebuild();
            // The phone downloads the prompt bank once a launch; the slate gets the picked prompt from the phone.
            if (Role != PebbleRole.Slate) PebblePrompts.FetchOnce();
        }

        void OnDisable() => Teardown();

        void OnApplicationPause(bool paused)
        {
            if (paused) return;
            foreach (var n in nodes) n.Reconnect();
            // Notifications may have been turned on in Settings while the app was away.
            PebbleNudge.Resume();
        }

        void Update()
        {
            var now = Time.realtimeSinceStartup;
            var dt = Time.unscaledDeltaTime;
            foreach (var n in nodes) n.Tick(dt, now);
            // The phone keeps the daily nudge scheduled to match the settings.
            foreach (var n in nodes)
                if (n.Mode != PebbleNode.Kind.Client) PebbleNudge.Sync(this, n);
            if (now - statusAt > 0.5f)
            {
                statusAt = now;
                UpdateStatus();
            }
        }

        PebbleRole ResolveRole()
        {
            var saved = SavedRole;
            if (Application.isMobilePlatform)
            {
                if (saved == PebbleRole.Phone || saved == PebbleRole.Slate) return saved;
                return SystemInfo.deviceModel.StartsWith("iPad") ? PebbleRole.Slate : PebbleRole.Phone;
            }
            if (saved != PebbleRole.Auto) return saved;
            return desktopRole == PebbleRole.Auto ? PebbleRole.Both : desktopRole;
        }

        /// <summary>Tear everything down and start again in the saved role.</summary>
        public void Rebuild()
        {
            PebbleHifi.Screens = screens;
            PebbleHifi.Player = this;
            if (root == null) return;
            Teardown();
            root.Clear();
            Role = ResolveRole();

            var boards = new Dictionary<string, Board>();
            foreach (var b in PebbleFlow.CreateBoards()) boards[b.Key] = b;
            PebbleHifi.Apply(boards);

            root.style.flexGrow = 1f;
            root.style.backgroundColor = Backdrop;
            wizard = new PebbleWizard(this);

            switch (Role)
            {
                case PebbleRole.Phone:
                    BuildDevice(new PebbleNode(boards, PebbleNode.Kind.Host, "phone"), true);
                    break;
                case PebbleRole.Slate:
                    BuildDevice(new PebbleNode(boards, PebbleNode.Kind.Client, "slate", SavedHost), false);
                    break;
                case PebbleRole.BothNetwork:
                    BuildStage(new PebbleNode(boards, PebbleNode.Kind.Host, "phone"),
                        new PebbleNode(boards, PebbleNode.Kind.Client, "slate", "127.0.0.1"));
                    break;
                default:
                    var local = new PebbleNode(boards, PebbleNode.Kind.Local, "local");
                    BuildStage(local, local);
                    break;
            }

            if (Application.isMobilePlatform)
                Screen.orientation = Role == PebbleRole.Slate ? ScreenOrientation.LandscapeLeft : ScreenOrientation.Portrait;

            if (!stonesReset)
            {
                stonesReset = true;
                PebbleNode.ResetStones();
            }
            foreach (var n in nodes) n.Restart();
            Debug.Log($"[pebble] Running as {Role}.");
            UpdateStatus();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var test = PlayerPrefs.GetInt(PebbleSelfTest.FlagKey, 0);
            if (test != 0)
            {
                PlayerPrefs.DeleteKey(PebbleSelfTest.FlagKey);
                StartCoroutine(test == PebbleSelfTest.TapAuditFlag ? PebbleSelfTest.TapAudit(this)
                    : test == PebbleSelfTest.SnapshotFlag ? PebbleSelfTest.Snapshots(this)
                    : PebbleSelfTest.Run(this));
            }
#endif
        }

        void Teardown()
        {
            foreach (var n in nodes) n.Dispose();
            nodes.Clear();
            views.Clear();
            wizard = null;
            boardLabel = null;
            statusLabel = null;
            hotspotsButton = null;
            ShowHotspots = false;
        }

        void BuildDevice(PebbleNode node, bool isPhone)
        {
            nodes.Add(node);
            if (!Application.isEditor) FitPanel(isPhone ? Board.PhoneSize : Board.SlateSize);
            var view = new PebbleDeviceView(this, node, isPhone, root, false);
            node.Views.Add(view);
            views.Add(view);
            root.RegisterCallback<GeometryChangedEvent>(_ => view.FitInto(root.layout.size));
        }

        /// <summary>
        /// On the iPhone or iPad the panel's units are the board's points, so the screen fits at scale 1. Scaled up with
        /// style.scale instead (about 4x on an iPhone), a scroll view moved its content that many times as far as the
        /// finger: the gardens and settings scrolled far too fast.
        /// </summary>
        void FitPanel(Vector2 size)
        {
            var settings = GetComponent<UIDocument>().panelSettings;
            if (settings == null) return;
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.screenMatchMode = PanelScreenMatchMode.Shrink;
            settings.referenceResolution = new Vector2Int(Mathf.RoundToInt(size.x), Mathf.RoundToInt(size.y));
        }

        void BuildStage(PebbleNode phoneNode, PebbleNode slateNode)
        {
            nodes.Add(phoneNode);
            if (slateNode != phoneNode) nodes.Add(slateNode);
            root.style.alignItems = Align.Center;
            root.style.justifyContent = Justify.Center;

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.width = 1684f;
            bar.style.marginBottom = 14f;

            var title = new Label("pebble · hi-fi");
            title.style.fontSize = 24f;
            title.style.color = Ink;
            SetHeadingFont(title);
            boardLabel = new Label();
            boardLabel.style.fontSize = 17f;
            boardLabel.style.color = Muted;
            boardLabel.style.marginLeft = 18f;
            SetUiFont(boardLabel);
            statusLabel = new Label();
            statusLabel.style.fontSize = 13f;
            statusLabel.style.color = Muted;
            statusLabel.style.marginLeft = 18f;
            statusLabel.style.flexGrow = 1f;
            SetUiFont(statusLabel);

            var restart = new Button(() => phoneNode.Command("restart")) { text = "Restart" };
            hotspotsButton = new Button(ToggleHotspots) { text = "Show hotspots" };
            var wizardButton = new Button(() => OpenWizard(phoneNode, root)) { text = "Wizard" };
            var networked = Role == PebbleRole.BothNetwork;
            var mode = new Button(() =>
            {
                SavedRole = networked ? PebbleRole.Both : PebbleRole.BothNetwork;
                Rebuild();
            }) { text = networked ? "Shared state" : "Sync test" };
            bar.Add(title);
            bar.Add(boardLabel);
            bar.Add(statusLabel);
            foreach (var b in new[] { restart, hotspotsButton, wizardButton, mode })
            {
                b.style.fontSize = 15f;
                b.style.paddingLeft = 12f;
                b.style.paddingRight = 12f;
                b.style.height = 32f;
                SetUiFont(b);
                bar.Add(b);
            }

            var stage = new VisualElement();
            stage.style.flexDirection = FlexDirection.Row;
            stage.style.alignItems = Align.FlexStart;
            var phone = new PebbleDeviceView(this, phoneNode, true, stage, true);
            var gap = new VisualElement();
            gap.style.width = 48f;
            stage.Add(gap);
            var slate = new PebbleDeviceView(this, slateNode, false, stage, true);
            phoneNode.Views.Add(phone);
            slateNode.Views.Add(slate);
            views.Add(phone);
            views.Add(slate);

            root.Add(bar);
            root.Add(stage);
        }

        // ---- Status and wizard -----------------------------------------------------------------

        public void OpenWizard(PebbleNode node, VisualElement container) => wizard?.Open(node, container);

        /// <summary>Show the nudge as a banner on the phone screen (the Editor has no notification centre).</summary>
        public void ShowNudgeBanner(string title, string body)
        {
            foreach (var v in views)
                if (v.IsPhone) v.ShowBanner(title, body);
        }

        void UpdateStatus()
        {
            if (nodes.Count == 0) return;
            if (boardLabel != null) boardLabel.text = nodes[0].CurrentBoard?.Title ?? string.Empty;
            if (statusLabel != null)
            {
                var text = Describe(nodes[0]);
                if (nodes.Count > 1) text += "   |   " + Describe(nodes[1]);
                statusLabel.text = text;
            }
            if (wizard != null && wizard.IsOpen) wizard.Refresh();
        }

        public string Describe(PebbleNode node)
        {
            switch (node.Mode)
            {
                case PebbleNode.Kind.Host:
                    if (Time.realtimeSinceStartup - addressesAt > 5f)
                    {
                        addresses = PebbleNet.LocalAddresses();
                        addressesAt = Time.realtimeSinceStartup;
                    }
                    var error = node.Net?.LastError;
                    if (node.Connected) return $"phone · slate connected · {addresses}:{PebbleNet.Port}";
                    return $"phone · waiting for the slate · slate joins {addresses}" + (string.IsNullOrEmpty(error) ? string.Empty : $" ({error})");
                case PebbleNode.Kind.Client:
                    if (node.Connected) return $"slate · connected to the phone at {node.HostAddress}";
                    var why = node.Net?.LastError;
                    return $"slate · looking for the phone at {node.HostAddress} · running on its own" + (string.IsNullOrEmpty(why) ? string.Empty : $" ({why})");
                default:
                    return "phone and slate share one state on this computer (no network)";
            }
        }

        // ---- Hotspots and fonts -------------------------------------------------------------------

        void ToggleHotspots()
        {
            ShowHotspots = !ShowHotspots;
            if (hotspotsButton != null) hotspotsButton.text = ShowHotspots ? "Hide hotspots" : "Show hotspots";
            foreach (var v in views) v.ShowHotspots(ShowHotspots);
        }

        public void ApplyFonts(BoardView view)
        {

            if (poetsenOne != null)
            {
                var body = new StyleFontDefinition(FontDefinition.FromFont(poetsenOne));
                view.Layer.Query<TextElement>().ForEach(t => { t.style.unityFontDefinition = body; });
            }
            if (madimiOne != null)
            {
                var heading = new StyleFontDefinition(FontDefinition.FromFont(madimiOne));
                foreach (var p in view.Board.MadimiLabels)
                    if (view.Get(p) is TextElement t) t.style.unityFontDefinition = heading;
            }
        }

        public void SetUiFont(VisualElement e)
        {
            if (poetsenOne != null) e.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(poetsenOne));
        }

        public void SetHeadingFont(VisualElement e)
        {
            if (madimiOne != null) e.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(madimiOne));
        }
    }
}
