using UnityEditor;
using UnityEngine;

namespace ZombieShooter.EditorTools
{
    /// <summary>
    /// Import settings for the downloaded PBR textures (Assets/Textures), chosen by file-name suffix:
    ///   *_nor_gl      -> normal map (Poly Haven OpenGL convention = Unity's)
    ///   *_MetalSmooth -> linear data (metallic in RGB, smoothness in A)
    ///   *_AO          -> linear data
    /// Everything is capped at 2048 and gets anisotropic filtering so the ground stays sharp at grazing angles.
    /// </summary>
    public class AssetImportRules : AssetPostprocessor
    {
        /// <summary>Music is long (up to 5+ min): stream it from disk instead of decompressing into RAM.</summary>
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Resources/Music/")) return;
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            ai.defaultSampleSettings = s;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Textures/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.maxTextureSize = 2048;
            ti.anisoLevel = 8;
            ti.mipmapEnabled = true;
            if (assetPath.Contains("_nor_gl"))
            {
                ti.textureType = TextureImporterType.NormalMap;
            }
            else if (assetPath.Contains("_MetalSmooth") || assetPath.Contains("_AO"))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
            }
        }
    }
}
