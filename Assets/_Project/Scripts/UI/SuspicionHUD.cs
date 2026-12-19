// HUD 프리팹 안의 의심 게이지 오브젝트에 붙인다.

using UnityEngine;
using UnityEngine.UI;

/// <summary>왼쪽 위 의심 게이지. 의심 값(0~100)이 바뀔 때마다 빨간 바 길이를 갱신.</summary>
public class SuspicionHUD : MonoBehaviour
{
    [SerializeField]
    private Image fill;   // Image Type = Filled, Fill Method = Horizontal 인 빨간 바

    private void OnEnable()
    {
        GameEvents.SuspicionChanged += OnSuspicionChanged;
        OnSuspicionChanged(GameState.I.Suspicion);   // 씬 시작 시 현재 값으로 한 번 맞춤
    }

    private void OnDisable()
    {
        GameEvents.SuspicionChanged -= OnSuspicionChanged;
    }

    private void OnSuspicionChanged(int value)
    {
        fill.fillAmount = value / (float)GameState.MaxSuspicion;
    }
}
