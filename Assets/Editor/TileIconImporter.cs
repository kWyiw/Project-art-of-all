using System;
using UnityEditor;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// Ensures board tile icon and HUD UI icon PNGs import with clean alpha transparency and clamped edges.
    /// </summary>
    public sealed class TileIconImporter : AssetPostprocessor
    {
        private const string TileIconsFolder = "Assets/Resources/TileIcons/";
        private const string UiIconsFolder = "Assets/Resources/UI/";

        private void OnPreprocessTexture()
        {
            bool isTileIcon = assetPath.StartsWith(TileIconsFolder, StringComparison.OrdinalIgnoreCase);
            bool isUiIcon = assetPath.StartsWith(UiIconsFolder, StringComparison.OrdinalIgnoreCase);
            if (!isTileIcon && !isUiIcon)
            {
                return;
            }

            TextureImporter importer = assetImporter as TextureImporter;
            if (importer == null)
            {
                return;
            }

            importer.textureType = isUiIcon
                ? TextureImporterType.Sprite
                : TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = isUiIcon ? 1 : 4;
            importer.mipmapEnabled = !isUiIcon;
            importer.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
