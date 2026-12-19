// 시연용 디버그 키 중 GameState만 건드리는 것. 씬에 둘 필요 없음 (자동 생성).
// Shift+1 의식 즉시 = RitualManager / Shift+3 마지막 박수 = FinalClapController / Shift+5 남은 시간 5초 = DayManager

using UnityEngine;

/// <summary>Shift+2 설득 단서 5개 획득, Shift+4 의심 0. 빌드에서도 켜 둠 (발표 시연 시간 절약).</summary>
public class DebugKeys : MonoBehaviour
{
    static readonly string[] PersuadeClues = { "missing_list", "ritual_order", "ledger", "wet_shoes", "diary" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void AutoCreate()
    {
        var go = new GameObject("[DebugKeys]");
        DontDestroyOnLoad(go);
        go.AddComponent<DebugKeys>();
    }

    void Update()
    {
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (!shift || GameState.I == null) return;

        if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            foreach (var id in PersuadeClues) GameState.I.AddClue(id);
            Debug.Log("[Debug] Shift+2 설득 단서 5개");
        }
        if (Input.GetKeyDown(KeyCode.Alpha4))
        {
            GameState.I.SetSuspicion(0);
            Debug.Log("[Debug] Shift+4 의심 0");
        }
    }
}
