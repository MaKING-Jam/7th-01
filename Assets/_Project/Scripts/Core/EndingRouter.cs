// 엔딩 결과를 Ending 씬으로 넘기는 정거장. MonoBehaviour 아님 → 씬에 둘 것 없음.
// 보내는 쪽: EndingRouter.Go(EndingType.Sacrifice);              (A의 1·2일차 회의 지목)
//            EndingRouter.Go(EndingRouter.EscapeOrHidden());     (FinalClapController 탈출)
// 받는 쪽:   switch (EndingRouter.Result) { ... }                (Ending 씬의 EndingController)

using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>엔딩 종류. Hidden = 탈출 + 취재 단서 4개 이상 (ending_escape 뒤에 ending_hidden).</summary>
public enum EndingType { Escape, Hidden, Sacrifice }

/// <summary>
/// 엔딩 결과 저장 + Ending 씬 로드.
/// static 값이라 씬이 바뀌어도 유지된다 (GameState 계약을 안 건드리려고 따로 뺌).
/// </summary>
public static class EndingRouter
{
    public const string EndingScene = "Ending";
    public const int HiddenNeed = 4;   // 취재 단서 7개(취재 6 + 장부) 중 4개 이상

    /// <summary>마지막으로 정해진 엔딩. Ending 씬에서 읽는다.</summary>
    public static EndingType Result { get; private set; } = EndingType.Sacrifice;

    // 실제 게임에서 전달한 결과와, 에디터에서 Ending 씬만 재생한 경우를 구분한다.
    private static bool hasPendingResult;
    private static bool sacrificeHallPlayed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForPlaySession() => ResetForNewGame();

    public static void ResetForNewGame()
    {
        Result = EndingType.Sacrifice;
        hasPendingResult = false;
        sacrificeHallPlayed = false;
    }

    public static bool TryConsumeResult(out EndingType type) => TryConsumeResult(out type, out _);

    public static bool TryConsumeResult(out EndingType type, out bool hallPlayed)
    {
        type = Result;
        hallPlayed = hasPendingResult && sacrificeHallPlayed;
        if (!hasPendingResult) return false;
        hasPendingResult = false;
        sacrificeHallPlayed = false;
        return true;
    }

    /// <summary>엔딩을 정하고 Ending 씬으로 이동. Build Settings에 Ending 씬이 있어야 함.</summary>
    public static void Go(EndingType type) => Go(type, false);

    private static void Go(EndingType type, bool hallPlayed)
    {
        Result = type;
        hasPendingResult = true;
        sacrificeHallPlayed = type == EndingType.Sacrifice && hallPlayed;
        SceneManager.LoadScene(EndingScene);
    }

    // 1·2일차 지목 및 마지막 박수 패배 모두 현재 대청을 보존한 채 전반부를 재생.
    // 호출하는 회의 코루틴이 이 루틴을 기다려야 주민이 먼저 사라지지 않는다.
    public static IEnumerator GoSacrificeFromVillage()
    {
        bool played = false;
        if (SceneManager.GetActiveScene().name == "Village")
            yield return EndingController.PlaySacrificeHall(ok => played = ok);
        Go(EndingType.Sacrifice, played);
    }

    /// <summary>
    /// 탈출일 때 히든 조건까지 확인해서 Escape / Hidden 중 하나를 돌려줌.
    /// 장부(ledger)는 설득·취재 공용이라 어느 모음에 들어 있든 한 번만 셈.
    /// </summary>
    public static EndingType EscapeOrHidden()
    {
        var gs = GameState.I;
        int count = gs.PressClues.Count;

        bool ledgerInPress = false;
        foreach (var id in gs.PressClues)
            if (id == "ledger") ledgerInPress = true;

        bool ledgerInClues = false;
        foreach (var id in gs.Clues)
            if (id == "ledger") ledgerInClues = true;

        if (ledgerInClues && !ledgerInPress) count++;

        return count >= HiddenNeed ? EndingType.Hidden : EndingType.Escape;
    }
}
