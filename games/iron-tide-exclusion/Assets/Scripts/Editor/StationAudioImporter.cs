using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Beds stream from disk; short, synchronization-sensitive one-shots stay decoded in memory.
public sealed class StationAudioImporter : AssetPostprocessor
{
    private void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith("Assets/Resources/Audio/",StringComparison.Ordinal)) return;
        var importer=(AudioImporter)assetImporter;
        var settings=importer.defaultSampleSettings;
        string name = Path.GetFileNameWithoutExtension(assetPath);
        bool loop = name=="Sounding" || name=="Updraft" || name=="Shaft" || name=="Siphon" || name=="PressureShell" || name=="SignalUnderIce" || name=="PressureVector" || name=="MareHelmet";
        settings.loadType=loop ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
        settings.compressionFormat=loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
        settings.quality=.91f;
        settings.sampleRateSetting=AudioSampleRateSetting.PreserveSampleRate;
        settings.preloadAudioData=!loop;
        importer.defaultSampleSettings=settings;
        importer.loadInBackground=loop;
    }
    [MenuItem("Iron Tide Exclusion/Audio/Reimport station sounds")]
    public static void Refresh()
    {
        var files=Directory.GetFiles("Assets/Resources/Audio","*.wav");
        foreach(var file in files) AssetDatabase.ImportAsset(file.Replace('\\','/'),ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("SOUND_IMPORT "+files.Length);
    }
}
