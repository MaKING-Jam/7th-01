using UnityEngine;

// 기존 UI_PortraitIdle 원본을 직접 참조하는 설정. 씬 파일 변경 없이 빌드에서 로드.
public sealed class DialogueHudArt : ScriptableObject
{
    [SerializeField] private Sprite idlePortrait;
    public Sprite IdlePortrait => idlePortrait;
}
