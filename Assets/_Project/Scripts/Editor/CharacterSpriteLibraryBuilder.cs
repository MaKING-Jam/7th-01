// "Editor" 폴더 안 → 에디터 전용, 빌드에 안 들어감.
// 메뉴: Tools > 회의장 > 캐릭터 그림 목록 만들기
// 캐릭터 그림을 새로 받거나 바꾸면 한 번 더 누르면 됨.

using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Art/Characters의 Char_* 그림 전부를 Resources/CharacterSprites.asset에 모음 (MeetingActor가 이름으로 찾음).</summary>
public static class CharacterSpriteLibraryBuilder
{
    const string AssetPath = "Assets/_Project/Resources/CharacterSprites.asset";
    const string CharPath = "Assets/_Project/Art/Characters";

    [MenuItem("Tools/회의장/캐릭터 그림 목록 만들기")]
    static void Build()
    {
        var sprites = AssetDatabase.FindAssets("Char_ t:Sprite", new[] { CharPath })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Select(AssetDatabase.LoadAssetAtPath<Sprite>)
            .Where(s => s != null && s.name.StartsWith("Char_"))
            .OrderBy(s => s.name)
            .ToArray();

        var lib = AssetDatabase.LoadAssetAtPath<CharacterSpriteLibrary>(AssetPath);
        if (lib == null)
        {
            lib = ScriptableObject.CreateInstance<CharacterSpriteLibrary>();
            AssetDatabase.CreateAsset(lib, AssetPath);
        }
        lib.SetSprites(sprites);
        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();

        Selection.activeObject = lib;
        EditorGUIUtility.PingObject(lib);
        Debug.Log($"[회의장] {AssetPath} 생성: 캐릭터 그림 {sprites.Length}장");
    }
}
