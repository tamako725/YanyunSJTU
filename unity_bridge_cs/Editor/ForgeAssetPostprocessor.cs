using UnityEditor;
using UnityEngine;

namespace YanyunSJTU.Editor.Forge
{
    /// <summary>
    /// JD-aligned Asset Pipeline Import Gate (AssetPostprocessor).
    /// Automatically enforces project asset standards at import time:
    /// 1. Textures: clamps maxTextureSize <= 2048, enables mipmaps for non-UI textures.
    /// 2. Models: disables Read/Write (saves 50% mesh memory) and forbids auto MeshCollider generation.
    /// 3. Audio: streams BGM clips to reduce runtime memory spikes.
    /// </summary>
    public sealed class ForgeAssetPostprocessor : AssetPostprocessor
    {
        private const int MaxWorldTextureSize = 2048;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/_Game/")) return;

            TextureImporter importer = assetImporter as TextureImporter;
            if (importer == null) return;

            bool isUiOrCg = assetPath.Contains("/UI/") || assetPath.Contains("/CG/") || assetPath.Contains("cg_");
            if (!isUiOrCg)
            {
                if (importer.maxTextureSize > MaxWorldTextureSize)
                {
                    importer.maxTextureSize = MaxWorldTextureSize;
                    Debug.Log($"[ForgeAssetGate] Auto-clamped texture maxSize to {MaxWorldTextureSize}: {assetPath}");
                }
                importer.mipmapEnabled = true;
                importer.isReadable = false;
            }
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/_Game/")) return;

            ModelImporter importer = assetImporter as ModelImporter;
            if (importer == null) return;

            if (importer.isReadable)
            {
                importer.isReadable = false;
                Debug.Log($"[ForgeAssetGate] Disabled Mesh Read/Write for memory safety: {assetPath}");
            }

            if (importer.addCollider)
            {
                importer.addCollider = false;
                Debug.LogWarning($"[ForgeAssetGate] Blocked automatic MeshCollider generation on import: {assetPath}");
            }
        }

        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/_Game/")) return;

            AudioImporter importer = assetImporter as AudioImporter;
            if (importer == null) return;

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            bool isBgm = assetPath.ToLowerInvariant().Contains("bgm");
            settings.loadType = isBgm ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = isBgm ? 0.7f : 0.85f;
            importer.defaultSampleSettings = settings;
        }
    }
}
