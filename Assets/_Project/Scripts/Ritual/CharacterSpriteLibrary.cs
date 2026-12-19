// Resources/CharacterSprites.asset (메뉴 Tools > 회의장 > 캐릭터 그림 목록 만들기로 생성).
// 회의장 주민(MeetingActors)은 그림만 붙은 오브젝트라, 실행 중에 "Char_jeong_side_clap_01" 같은 이름으로 그림을 찾으려고 씀.

using System.Collections.Generic;
using UnityEngine;

/// <summary>Art/Characters의 Char_* 그림 전부를 이름으로 찾는 목록.</summary>
public class CharacterSpriteLibrary : ScriptableObject
{
    [SerializeField] private Sprite[] sprites;

    static CharacterSpriteLibrary cached;
    Dictionary<string, Sprite> byName;

    /// <summary>Resources에서 한 번만 불러옴. 없으면 null (메뉴로 만들어야 함).</summary>
    public static CharacterSpriteLibrary Load()
    {
        if (cached == null)
        {
            cached = Resources.Load<CharacterSpriteLibrary>("CharacterSprites");
            if (cached == null)
                Debug.LogWarning("[MeetingActor] Resources/CharacterSprites 없음 → 메뉴 Tools > 회의장 > 캐릭터 그림 목록 만들기");
        }
        return cached;
    }

    /// <summary>이름으로 그림 찾기 (예: "Char_jeong_up_02"). 없으면 null.</summary>
    public Sprite Get(string spriteName)
    {
        if (byName == null)
        {
            byName = new Dictionary<string, Sprite>();
            if (sprites != null)
                foreach (var s in sprites)
                    if (s != null) byName[s.name] = s;
        }
        return byName.TryGetValue(spriteName, out var sp) ? sp : null;
    }

#if UNITY_EDITOR
    /// <summary>에디터 메뉴에서 채움.</summary>
    public void SetSprites(Sprite[] list) { sprites = list; byName = null; }
#endif
}
