using UnityEditor;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Импорт звуков игры (Resources/IsatayAudio): короткие эффекты — моно, распаковка при загрузке
    /// (без задержки на первом проигрывании); фоновые лупы (ambience_*) — стерео, потоковое чтение с диска.
    /// Resources/IsatayMusic (слои боевой музыки) — стерео, Vorbis в памяти.
    /// </summary>
    public class IsatayAudioImporter : AssetPostprocessor
    {
        private const string Folder = "/Resources/" + GameAudio.ResourceFolder + "/";

        private const string MusicFolder = "/Resources/" + BattleMusic.ResourceFolder + "/";

        private void OnPreprocessAudio()
        {
            if (assetPath.Contains(MusicFolder))
            {
                // Слои боевой музыки: стерео, сжатые в памяти (петли стартуют одним PlayScheduled, без задержки на декодер)
                var music = (AudioImporter)assetImporter;
                music.forceToMono = false;
                music.loadInBackground = false;
                var ms = music.defaultSampleSettings;
                ms.loadType = AudioClipLoadType.CompressedInMemory;
                ms.compressionFormat = AudioCompressionFormat.Vorbis;
                ms.quality = 0.75f;
                music.defaultSampleSettings = ms;
                return;
            }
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
