// 시연용 디버그 키. 씬에 둘 필요 없음 (자동 생성).
// Shift+1 의식 즉시 = RitualManager / Shift+5 남은 시간 5초 = DayManager / Shift+6·7 소지품 검사 = BagCheckController

using UnityEngine;

/// <summary>
/// Ctrl+Shift+2 설득 단서 5개, Ctrl+Shift+F9 게임오버(에디터/개발 빌드 전용), Shift+3 마지막 박수, Shift+4 의심 0,
/// Shift+8 이름 있는 주민 다음 1명 깨우기(정→최→박→한), Shift+9 삼박 마무리.
/// 단서 강제 지급은 출시용 빌드에서만 비활성화. 다른 시연 키는 그대로 유지.
/// </summary>
public class DebugKeys : MonoBehaviour
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    static readonly string[] PersuadeClues = { "missing_list", "ritual_order", "ledger", "wet_shoes", "diary" };
#endif
    static readonly string[] NamedVillagers = { "jeong", "choi", "park", "han" };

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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 탐색 중 일반 Shift 입력이나 발표용 빠른 진행과 혼동되지 않게 의도적인 조합키만 허용.
        // 일반 빌드에서는 실제 획득하지 않은 설득 단서가 주입되지 않는다.
        bool control = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (control && Input.GetKeyDown(KeyCode.Alpha2))
        {
            foreach (var id in PersuadeClues) GameState.I.AddClue(id);
            Debug.Log("[Debug] Ctrl+Shift+2 설득 단서 5개 강제 지급 (테스트 전용)");
        }
        // 게임오버 화면 및 당일 재시작 전체 경로를 확인하는 개발 빌드 전용 키.
        if (control && Input.GetKeyDown(KeyCode.F9) &&
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Village" &&
            GameState.I.Day > 0)
        {
            GameState.I.AddSuspicion(GameState.MaxSuspicion, "게임오버 검증");
        }
#endif
        if (Input.GetKeyDown(KeyCode.Alpha3))
        {
            FinalClapController.StartFinal();   // 프리팹이 씬에 없어도 Resources에서 불러와 시작
            Debug.Log("[Debug] Shift+3 마지막 박수");
        }
        if (Input.GetKeyDown(KeyCode.Alpha4))
        {
            GameState.I.SetSuspicion(0);
            Debug.Log("[Debug] Shift+4 의심 0");
        }
        if (Input.GetKeyDown(KeyCode.Alpha8))
        {
            foreach (var id in NamedVillagers)
            {
                bool awake = false;
                foreach (var a in GameState.I.Awakened) if (a == id) awake = true;
                if (awake) continue;
                GameState.I.Awaken(id);   // VillagerAwakened → 대청이 켜져 있으면 HallCrowd가 고개 돌림
                Debug.Log($"[Debug] Shift+8 {id} 깨어남 (깨운 수 {GameState.I.Awakened.Count})");
                break;
            }
        }
        if (Input.GetKeyDown(KeyCode.Alpha9))
        {
            if (RitualManager.I == null) Debug.LogWarning("[Debug] Shift+9: 씬에 RitualManager 없음");
            else RitualManager.I.TriggerClosingClap(ok => Debug.Log($"[Debug] 삼박 마무리 끝 → {(ok ? "성공" : "실패")}"));
        }
    }
}
