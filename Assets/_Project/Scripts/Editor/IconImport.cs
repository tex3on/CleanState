using UnityEditor;
using UnityEngine;

namespace GS.EditorTools
{
    /// <summary>Icons in Resources/Icons are pixel art (Resources/Ink: see Ink()): point filtering, no mipmaps, no compression, never rescaled to a power of two (a blurry icon is a bug).</summary>
    public sealed class IconImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (assetPath.Replace((char)92, '/').Contains("/Resources/Ink/")) { Ink(); return; }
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

        /// <summary>Resources/Ink (Intro polish: the logo, the map-menu icons) are ink drawings that the game scales, turns and reveals:
        /// smooth filtering with mipmaps (no pixel snap), no compression (clean ink edges), never rescaled to a power of two.</summary>
        void Ink()
        {
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.filterMode = FilterMode.Trilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.mipmapEnabled = true;
            ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaIsTransparency = true;
            ti.isReadable = false;
            ti.maxTextureSize = 2048;
        }
    }
}
