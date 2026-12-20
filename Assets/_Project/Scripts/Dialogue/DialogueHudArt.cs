using UnityEngine;

// 기존 UI_PortraitIdle 원본을 직접 참조하는 설정. 씬 파일 변경 없이 빌드에서 로드.
// 깨어난 주민의 눈 뜬 초상화도 여기서 가져옴 (씬의 DialogueSystem 칸을 늘리지 않으려고).
public sealed class DialogueHudArt : ScriptableObject
{
    [SerializeField] private Sprite idlePortrait;
    public Sprite IdlePortrait => idlePortrait;

    [Header("깨어난 뒤 초상화 (눈 뜬 그림)")]
    [SerializeField] private Sprite jeongEyesOpen;
    [SerializeField] private Sprite choiEyesOpen;
    [SerializeField] private Sprite parkEyesOpen;
    [SerializeField] private Sprite hanEyesOpen;

    /// <summary>깨어난 주민의 눈 뜬 초상화. 없는 인물(player·chief 등)은 null.</summary>
    public Sprite EyesOpen(string id)
    {
        switch (id)
        {
            case "jeong": return jeongEyesOpen;
            case "choi": return choiEyesOpen;
            case "park": return parkEyesOpen;
            case "han": return hanEyesOpen;
            default: return null;
        }
    }
}
