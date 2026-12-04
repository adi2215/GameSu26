using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Часть сборки этажа 1: мини-окошко героини (HeroPortrait) на объекте GameHud.
    /// Кадры портрета берутся из Art/Sprites по префиксу Vela_Idle_ (по имени, по порядку).
    /// Им выставляется импорт для интерфейса: Sprite, без мип-мапов, Clamp, без растяжения до степени двойки.
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private const string PortraitFolder = "Assets/_Project/Adilet/Art/Sprites";
        private const string VelaPortraitPrefix = "Vela_Idle_";

        private static void BuildHeroPortrait(GameObject hud)
        {
            var portrait = hud.AddComponent<HeroPortrait>();
            Object[] frames = LoadPortraitFrames(PortraitFolder, VelaPortraitPrefix);
            SetObjectArray(portrait, "frames", frames);
            if (frames.Length == 0)
                Debug.LogWarning($"[Adilet] Не нашёл кадры портрета {PortraitFolder}/{VelaPortraitPrefix}*.png — окошко будет без портрета.");
        }

        private static Texture2D[] LoadPortraitFrames(string folder, string prefix)
        {
            if (!AssetDatabase.IsValidFolder(folder))
                return Array.Empty<Texture2D>();

            string[] paths = AssetDatabase.FindAssets("t:Texture2D", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => Path.GetFileName(path).StartsWith(prefix, StringComparison.Ordinal))
                .Distinct()
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();

            foreach (string path in paths)
                PrepareUiTexture(path);

            return paths.Select(AssetDatabase.LoadAssetAtPath<Texture2D>).Where(texture => texture != null).ToArray();
        }

        /// <summary>Импорт картинки для интерфейса (меняется только если отличается).</summary>
        private static void PrepareUiTexture(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                return;

            bool upToDate = importer.textureType == TextureImporterType.Sprite &&
                            importer.spriteImportMode == SpriteImportMode.Single &&
                            !importer.mipmapEnabled &&
                            importer.wrapMode == TextureWrapMode.Clamp &&
                            importer.alphaIsTransparency;
            if (upToDate)
                return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
    }
}
