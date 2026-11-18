#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace Pebble.Prototype.EditorTools
{
    /// <summary>iOS asks before an app talks to other devices on the network; this is the reason it shows.</summary>
    public static class PebbleIosPostBuild
    {
        [PostProcessBuild]
        public static void OnPostprocessBuild(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;
            var plistPath = Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString("NSLocalNetworkUsageDescription", "pebble connects your phone and your slate over the local network.");
            plist.WriteToFile(plistPath);
        }
    }
}
#endif
