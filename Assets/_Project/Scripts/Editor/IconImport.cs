using UnityEditor;
using UnityEngine;

namespace GS.EditorTools
{
    /// <summary>Icons in Resources/Icons are pixel art: point filtering, no mipmaps, no compression, never rescaled to a power of two (a blurry icon is a bug).</summary>
    public sealed class IconImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace((char)92, '/').Contains("/Resources/Icons/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.filterMode = FilterMode.Point;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaIsTransparency = true;
            ti.isReadable = false;
            ti.maxTextureSize = 64;
        }
    }
}
