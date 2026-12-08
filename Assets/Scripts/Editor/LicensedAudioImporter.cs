using UnityEditor;
using UnityEngine;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// Assets/_Licensed(프라이빗 서브모듈)의 소리 가져오기 설정.
    /// BGM은 길어서 통째로 메모리에 올리지 않고 스트리밍, 효과음은 짧으니 미리 풀어 둔다 (지연 없이 바로 나게).
    /// </summary>
    class LicensedAudioImporter : AssetPostprocessor
    {
        const string Root = "Assets/_Licensed/Sounds/";

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (AudioImporter)assetImporter;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            if (assetPath.StartsWith(Root + "BGM/"))
            {
                settings.loadType = AudioClipLoadType.Streaming;
                settings.quality = 0.6f;
            }
            else
            {
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.quality = 0.7f;
            }
            importer.defaultSampleSettings = settings;
        }
    }
}
