using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;

namespace Pebble.EditorLogging
{
    /// <summary>
    /// Pebble ▸ Check iOS Scripts: compiles the prototype's runtime scripts as the iPhone build sees them (UNITY_IOS,
    /// no UNITY_EDITOR, with the iOS notifications assembly), so code behind <c>#if UNITY_IOS &amp;&amp; !UNITY_EDITOR</c>
    /// (the daily nudge) is checked without an Xcode build. Results go to Logs/pebble-ios-check.log.
    /// </summary>
    static class PebbleIosCheck
    {
        const string LogPath = "Logs/pebble-ios-check.log";
        const string OutDir = "Temp/PebbleIosCheck";

        [MenuItem("Pebble/Check iOS Scripts", false, 40)]
        static void Check()
        {
            var scripts = Directory.GetFiles("Assets/Prototype/Runtime", "*.cs", SearchOption.AllDirectories);
            Directory.CreateDirectory(OutDir);
            var builder = new AssemblyBuilder(Path.Combine(OutDir, "Assembly-CSharp-iOS.dll"), scripts) { flags = AssemblyBuilderFlags.None };
            var module = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS);
            if (module)
            {
                builder.buildTarget = BuildTarget.iOS;
                builder.buildTargetGroup = BuildTargetGroup.iOS;
            }
            else
            {
                // No iOS module: the current player target with UNITY_IOS added and the notifications assembly by hand.
                builder.additionalDefines = new[] { "UNITY_IOS" };
                builder.additionalReferences = new[] { "Library/ScriptAssemblies/Unity.Notifications.iOS.dll" };
            }
            builder.buildFinished += (path, messages) =>
            {
                var log = new StringBuilder();
                var errors = 0;
                foreach (var m in messages)
                {
                    if (m.type == CompilerMessageType.Error) errors++;
                    if (m.type == CompilerMessageType.Error || m.message.Contains("PebbleNudge")) log.AppendLine($"{m.type}: {m.message}");
                }
                log.Insert(0, $"=== iOS check {DateTime.Now:HH:mm:ss} ({(module ? "iOS target" : "UNITY_IOS define")}): {scripts.Length} scripts, {errors} error(s)\n");
                File.WriteAllText(LogPath, log.ToString());
                UnityEngine.Debug.Log($"[pebble] iOS script check: {errors} error(s). See {LogPath}.");
            };
            if (!builder.Build()) File.WriteAllText(LogPath, $"=== iOS check {DateTime.Now:HH:mm:ss}: could not start (a compile is running?)\n");
        }
    }
}
