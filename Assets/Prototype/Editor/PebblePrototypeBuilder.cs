using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype.EditorTools
{
    /// <summary>Pebble > Build Prototype Scene: wires the imported Figma screens into a playable scene.</summary>
    public static class PebblePrototypeBuilder
    {
        const string Root = "Assets/Prototype";
        const string FigmaFolder = "Assets/Figma/Mid-Fi--Copy";
        const string ScenePath = "Assets/Scenes/PebblePrototype.unity";
        const string LibraryPath = Root + "/PebbleScreens.asset";
        const string PanelPath = Root + "/PebblePanelSettings.asset";
        const string ThemePath = Root + "/PebbleRuntimeTheme.tss";
        const string MadimiPath = Root + "/Fonts/MadimiOne-Regular.ttf";
        const string PoetsenPath = Root + "/Fonts/PoetsenOne-Regular.ttf";

        [MenuItem("Pebble/Build Prototype Scene", false, 0)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (!File.Exists(ThemePath))
            {
                File.WriteAllText(ThemePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(ThemePath);
            }
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);

            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, PanelPath);
            }
            panel.themeStyleSheet = theme;
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1760, 1040);
            panel.screenMatchMode = PanelScreenMatchMode.Expand;
            EditorUtility.SetDirty(panel);

            var library = AssetDatabase.LoadAssetAtPath<PebbleScreenLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<PebbleScreenLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }
            var entries = new List<PebbleScreenLibrary.Entry>();
            var missing = new List<string>();
            var boards = PebbleFlow.CreateBoards();
            foreach (var board in boards)
            {
                var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>($"{FigmaFolder}/{board.Key}.uxml");
                if (uxml == null) missing.Add(board.Key);
                entries.Add(new PebbleScreenLibrary.Entry { key = board.Key, uxml = uxml });
            }
            library.SetEntries(entries);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            // NewScene unloads unreferenced assets, so reload the ones we just saved before wiring them up.
            panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            library = AssetDatabase.LoadAssetAtPath<PebbleScreenLibrary>(LibraryPath);
            var cam = Object.FindFirstObjectByType<Camera>();
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color32(0xED, 0xEA, 0xE5, 0xFF);
            }
            var go = new GameObject("Pebble Prototype");
            go.AddComponent<UIDocument>().panelSettings = panel;
            var player = go.AddComponent<PebblePrototypePlayer>();
            var so = new SerializedObject(player);
            so.FindProperty("screens").objectReferenceValue = library;
            so.FindProperty("madimiOne").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>(MadimiPath);
            so.FindProperty("poetsenOne").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>(PoetsenPath);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene, ScenePath);

            ConfigurePlayer();

            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            var taps = boards.Sum(b => b.Taps.Count);
            var timers = boards.Count(b => b.AfterAction != null);
            Debug.Log($"[pebble] Built {ScenePath}: {boards.Count} boards, {taps} taps, {timers} timers. Press Play to run the prototype.");
            if (missing.Count > 0)
                Debug.LogWarning($"[pebble] {missing.Count} board UXML files are missing from {FigmaFolder}: {string.Join(", ", missing)}");
        }

        /// <summary>One app for both devices: portrait on iPhone, landscape on iPad, full screen, no status bar.</summary>
        internal static void ConfigurePlayer()
        {
            var ios = UnityEditor.Build.NamedBuildTarget.iOS;
            var id = PlayerSettings.GetApplicationIdentifier(ios);
            if (string.IsNullOrEmpty(id) || id.StartsWith("com.DefaultCompany") || id.StartsWith("com.Company"))
                PlayerSettings.SetApplicationIdentifier(ios, "edu.stanford.cs147.pebble");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            // The phone shows the system status bar where Figma drew a fake one (PebbleHifi hides the fake row on device).
            PlayerSettings.statusBarHidden = false;
            PlayerSettings.runInBackground = true;
            PlayerSettings.iOS.requiresFullScreen = true;
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            // The app icon: the team's pebble (Untitled Artwork 7) on pebble blue.
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Prototype/Resources/app-icon.png");
            if (icon != null) PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        }

        [MenuItem("Pebble/Run Sync Self-Test", false, 2)]
        public static void SelfTest() => StartTest(PebbleRole.BothNetwork, 1);

        [MenuItem("Pebble/Run Tap Audit", false, 3)]
        public static void TapAudit() => StartTest(PebbleRole.Both, PebbleSelfTest.TapAuditFlag);

        [MenuItem("Pebble/Snapshot Screens/Both Devices", false, 4)]
        public static void Snapshots() => StartTest(PebbleRole.Both, PebbleSelfTest.SnapshotFlag);

        [MenuItem("Pebble/Snapshot Screens/Phone Full Size", false, 5)]
        public static void PhoneSnapshots() => StartTest(PebbleRole.Phone, PebbleSelfTest.SnapshotFlag);

        [MenuItem("Pebble/Snapshot Screens/Slate Full Size", false, 6)]
        public static void SlateSnapshots() => StartTest(PebbleRole.Slate, PebbleSelfTest.SnapshotFlag);

        static void StartTest(PebbleRole role, int flag)
        {
            // Keep the role from before the first of overlapping runs, so a test never leaves the Editor in its test role.
            if (!PlayerPrefs.HasKey(PebbleSelfTest.PreviousRoleKey))
                PlayerPrefs.SetInt(PebbleSelfTest.PreviousRoleKey, PlayerPrefs.GetInt(PebblePrototypePlayer.RoleKeyName, 0));
            PlayerPrefs.SetInt(PebblePrototypePlayer.RoleKeyName, (int)role);
            PlayerPrefs.SetInt(PebbleSelfTest.FlagKey, flag);
            PlayerPrefs.Save();
            if (EditorApplication.isPlaying)
            {
                var player = Object.FindFirstObjectByType<PebblePrototypePlayer>();
                if (player != null) player.Rebuild();
                return;
            }
            if (!File.Exists(ScenePath)) Build();
            else if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>Copies the prompt sheet into the app's built-in list (Resources/prompts.csv), used before the phone's first download.</summary>
        [MenuItem("Pebble/Update Built-in Prompts", false, 21)]
        public static void UpdateBuiltInPrompts()
        {
            const string path = Root + "/Resources/prompts.csv";
            try
            {
                using (var http = new System.Net.Http.HttpClient { Timeout = System.TimeSpan.FromSeconds(15) })
                {
                    var csv = http.GetStringAsync(PebblePrompts.SheetUrl).GetAwaiter().GetResult();
                    var prompts = PebblePrompts.Parse(csv);
                    if (prompts.Count == 0)
                    {
                        Debug.LogError("[pebble] prompts: the sheet has no prompts (is it published as CSV?). Built-in list unchanged.");
                        return;
                    }
                    File.WriteAllText(path, csv);
                    AssetDatabase.ImportAsset(path);
                    Debug.Log($"[pebble] prompts: built-in list updated from the sheet ({prompts.Count} prompts).");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[pebble] prompts: couldn't download the sheet ({e.GetBaseException().Message}). Built-in list unchanged.");
            }
        }

        [MenuItem("Pebble/Reset Device Role", false, 20)]
        public static void ResetRole()
        {
            PlayerPrefs.DeleteKey("pebble.role");
            PlayerPrefs.DeleteKey(PebbleSelfTest.PreviousRoleKey);
            PlayerPrefs.DeleteKey("pebble.host");
            Debug.Log("[pebble] Role reset to Auto (both devices side by side in the Editor).");
        }

        [MenuItem("Pebble/Play Prototype", false, 1)]
        public static void Play()
        {
            if (!File.Exists(ScenePath)) Build();
            else if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.EnterPlaymode();
        }
    }
}
