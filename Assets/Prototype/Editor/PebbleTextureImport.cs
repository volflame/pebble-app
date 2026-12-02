using UnityEditor;

namespace Pebble.Prototype.EditorTools
{
    /// <summary>
    /// Import settings for the big garden pictures (Resources/garden-world.png and pond-world.png, drawn at 2 px per point): full size up to
    /// 4096 px, no power-of-two rescale, no mipmaps. A replacement picture at the same path gets the same settings.
    /// </summary>
    sealed class PebbleTextureImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.EndsWith("/Resources/garden-world.png", System.StringComparison.OrdinalIgnoreCase)
                && !assetPath.EndsWith("/Resources/pond-world.png", System.StringComparison.OrdinalIgnoreCase)) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 4096;
            importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            importer.alphaSource = TextureImporterAlphaSource.None;
        }
    }
}
