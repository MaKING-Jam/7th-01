// 위치: Assets/_Project/Scripts/UI/DayHUD.cs
// HUD_Clock 프리팹 최상위에 붙이고 clockFill만 연결,
// HUD_DayBox 프리팹 최상위에 붙이고 dayText만 연결. (안 쓰는 칸은 비워 둬도 됨)

using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 일차 글자("1일차")와 남은 시간 시계를 표시.
/// 값은 GameState에서 매 프레임 읽는다 (시간은 매 프레임 바뀌어서 이벤트보다 단순).
/// </summary>
public class DayHUD : MonoBehaviour
{
    [SerializeField]
    private TMP_Text dayText;     // UI_DayBox 안 글자 (가운데 정렬)

    [SerializeField]
    private Image clockFill;      // UI_Clock_fill (Filled, Radial 360)

    [SerializeField]
    private string dayFormat = "{0}일차";

    private int shownDay = -1;

    private void Update()
    {
        var gs = GameState.I;
        // 씬 전환/Play 재시작 중 GameState가 아직 준비되지 않았다면 다음 프레임에 갱신.
        if (gs == null)
        {
            shownDay = -1;
            return;
        }

        // 일차는 바뀔 때만 글자 갱신 (TMP는 글자 바꿀 때마다 메시를 다시 만듦)
        if (dayText != null && gs.Day != shownDay)
        {
            shownDay = gs.Day;
            dayText.text = gs.Day > 0 ? string.Format(dayFormat, gs.Day) : "";
        }

        // Hall 씬처럼 DayManager가 없으면 시계는 마지막 값 그대로
        if (clockFill != null && DayManager.I != null)
            clockFill.fillAmount = gs.TimeLeft / DayManager.I.DaySeconds;
    }
}
