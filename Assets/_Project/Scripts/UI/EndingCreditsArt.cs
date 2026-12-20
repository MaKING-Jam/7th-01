using UnityEngine;

// 기존 타이틀 로고 Sprite를 직접 참조하는 크레딧용 설정.
public sealed class EndingCreditsArt : ScriptableObject
{
    [SerializeField] private Sprite logo;
    public Sprite Logo => logo;
}
