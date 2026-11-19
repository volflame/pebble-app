using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Pebble.Prototype.EditorTools
{
    /// <summary>Applies the pebble player settings (iOS id, orientations, status bar, ...) before every build.</summary>
    sealed class PebbleBuildSettings : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) => PebblePrototypeBuilder.ConfigurePlayer();
    }
}
