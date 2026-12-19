// HUD_Suspicion 프리팹 최상위(UI_GaugePanel)에 붙인다. 나중에 A의 HUD 프리팹 안에 끼워 넣음.
// 구성: UI_GaugePanel
//        ├ UI_SuspicionGauge        (틀)
//        │  └ UI_SuspicionGauge_fill
//        │     (Image Type = Filled, Fill Method = Vertical, Fill Origin = Bottom)
//        └ Face                      (UI_SuspicionFace_0 넣어 두기)

using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 왼쪽 의심 게이지. 의심 값(0~100)이 바뀔 때마다
/// 빨간 바를 아래에서 위로 채우고, 하회탈 얼굴을 단계(0~49 / 50~79 / 80+)에 맞게 바꾼다.
/// </summary>
public class SuspicionHUD : MonoBehaviour
{
    [SerializeField]
    private Image fill;            // UI_SuspicionGauge_fill

    [SerializeField]
    private Image face;            // 게이지 밑 얼굴

    [SerializeField]
    private Sprite[] faceSprites;  // [0] = _0, [1] = _1, [2] = _2

    [SerializeField]
    private int fillPixels = 94;   // fill 스프라이트 세로 픽셀 수

    private void OnEnable()
    {
        GameEvents.SuspicionChanged += OnSuspicionChanged;
        OnSuspicionChanged(GameState.I.Suspicion);   // 씬 시작 시 현재 값으로 한 번 맞춤
    }

    private void OnDisable()
    {
        GameEvents.SuspicionChanged -= OnSuspicionChanged;
    }

    /// <summary>의심 값이 바뀌면 바 길이와 얼굴을 갱신.</summary>
    private void OnSuspicionChanged(int value)
    {
        // 94px에 0~100을 그대로 나누면 10당 9.4px라 픽셀이 반쯤 걸침 → 1픽셀 단위로 반올림
        float ratio = value / (float)GameState.MaxSuspicion;
        fill.fillAmount = Mathf.Round(ratio * fillPixels) / fillPixels;

        face.sprite = faceSprites[StageOf(value)];
    }

    /// <summary>
    /// 의심 단계. 0 = 0~49, 1 = 50~79, 2 = 80 이상.
    /// 사운드·화면 연출도 같은 기준이라 거기서도 SuspicionHUD.StageOf로 가져다 쓰면 됨.
    /// </summary>
    public static int StageOf(int suspicion)
    {
        if (suspicion >= 80) return 2;
        if (suspicion >= 50) return 1;
        return 0;
    }
}