using UnityEditor;
using UnityEngine;

namespace RealmBound.EditorTools
{
    /// <summary>
    /// Import settings for the recorded sound in Resources/Audio: effects are short, mono and kept decompressed so they
    /// start instantly; background beds are compressed in memory; music streams from disk so a long theme costs little
    /// memory on the phone. Vorbis everywhere.
    /// </summary>
    public class AudioImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.Contains("/Resources/Audio/")) return;
            var imp = (AudioImporter)assetImporter;
            var s = imp.defaultSampleSettings;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            if (assetPath.Contains("/Audio/Sfx/"))
            {
                imp.forceToMono = true; imp.loadInBackground = false;
                s.loadType = AudioClipLoadType.DecompressOnLoad; s.quality = 0.7f;
            }
            else if (assetPath.Contains("/Audio/Beds/"))
            {
                imp.forceToMono = false; imp.loadInBackground = true;
                s.loadType = AudioClipLoadType.CompressedInMemory; s.quality = 0.5f;
            }
            else
            {
                imp.forceToMono = false; imp.loadInBackground = true;
                s.loadType = AudioClipLoadType.Streaming; s.quality = 0.6f;
            }
            imp.defaultSampleSettings = s;
        }
    }
}
