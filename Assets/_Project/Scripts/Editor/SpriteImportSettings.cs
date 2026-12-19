// "Editor"라는 이름의 폴더 안에 있어야 함 → 에디터 전용 코드로 취급되어 빌드(WebGL)에 안 들어감.

using UnityEditor;
using UnityEngine;

/// <summary>
/// Art 폴더에 들어오는 png를 도트 규격으로 자동 임포트한다.
/// Texture Type = Sprite, Filter = Point, Compression = None, PPU = 16.
/// Characters 폴더 이미지는 처음 임포트할 때 피벗을 발밑 중앙(Bottom Center)으로.
/// 그래픽이 같은 파일명으로 덮어써도 설정이 유지된다.
/// </summary>
public class SpriteImportSettings : AssetPostprocessor
{
    // 이 경로 아래의 이미지에만 적용 (_Reference 등 다른 곳은 건드리지 않음)
    const string ArtPath = "Assets/_Project/Art/";
    const string CharactersPath = "Assets/_Project/Art/Characters/";
    const int PixelsPerUnit = 16;

    /// <summary>텍스처가 임포트되기 직전에 Unity가 자동 호출.</summary>
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(ArtPath)) return;

        var importer = (TextureImporter)assetImporter;

        // 처음 임포트될 때만 Sprite·Single로 지정
        // (나중에 스프라이트 시트를 Multiple로 바꿔도 다시 덮어쓰지 않게)
        if (importer.importSettingsMissing)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;

            // 캐릭터는 키가 제각각이라 피벗을 발밑에 둬야 땅에 서 있는 높이가 맞음
            if (assetPath.StartsWith(CharactersPath))
            {
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);   // 현재 설정을 통째로 읽어서
                settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
                importer.SetTextureSettings(settings);    // 피벗만 바꿔 다시 넣음
            }
        }

        // 아래는 규격이라 매번 강제
        importer.spritePixelsPerUnit = PixelsPerUnit;
        importer.filterMode = FilterMode.Point;                            // 도트 안 뭉개지게
        importer.textureCompression = TextureImporterCompression.Uncompressed; // 색 안 변하게
        importer.mipmapEnabled = false;                                    // 2D에선 불필요
        importer.wrapMode = TextureWrapMode.Clamp;                         // 가장자리 번짐 방지
        importer.alphaIsTransparency = true;
    }
}