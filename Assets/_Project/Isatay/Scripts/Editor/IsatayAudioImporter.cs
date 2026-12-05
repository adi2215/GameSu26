using UnityEditor;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Импорт звуков игры (Resources/IsatayAudio): короткие эффекты — моно, распаковка при загрузке
    /// (без задержки на первом проигрывании); фоновые лупы (ambience_*) — стерео, потоковое чтение с диска.
    /// </summary>
    public class IsatayAudioImporter : AssetPostprocessor
    {
        private const string Folder = "/Resources/" + GameAudio.ResourceFolder + "/";

        private void OnPreprocessAudio()
        {
            if (!assetPath.Contains(Folder))
                return;
            var importer = (AudioImporter)assetImporter;
            bool ambience = System.IO.Path.GetFileNameWithoutExtension(assetPath).StartsWith("ambience_");
            var settings = importer.defaultSampleSettings;
            if (ambience)
            {
                importer.forceToMono = false;
                importer.loadInBackground = true;
                settings.loadType = AudioClipLoadType.Streaming;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.6f;
            }
            else
            {
                importer.forceToMono = true;
                importer.loadInBackground = false;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.8f;
            }
            importer.defaultSampleSettings = settings;
        }
    }
}
