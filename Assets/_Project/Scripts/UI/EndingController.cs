// Ending 씬 전용 (코더 B 씬). Ending 씬의 빈 오브젝트 "EndingController"에 붙임.
// 씬에 A의 대화창 프리팹(DialogueSystem)이 있어야 대사가 나옴.

using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 엔딩 진행. EndingRouter.Result를 읽어서
/// 탈출 = ending_escape / 히든 = ending_escape → ending_hidden / 제물 = ending_sacrifice
/// 를 BGM·배경과 함께 재생하고, 끝나면 "Z: 타이틀로" → Z로 타이틀.
/// </summary>
public class EndingController : MonoBehaviour
{
    [Header("배경 (없으면 비워 둬도 됨)")]
    [SerializeField] private GameObject escapeBg;     // 새벽 선착장
    [SerializeField] private GameObject hiddenBg;     // 신문 1면
    [SerializeField] private GameObject sacrificeBg;  // 대청 / 배 안

    [Header("끝")]
    [SerializeField] private GameObject endCard;      // "Z: 타이틀로" 글자 (처음엔 꺼 둠)
    [SerializeField] private string titleScene = "Title";

    [Header("테스트용")]
    [Tooltip("Ending 씬만 바로 플레이할 때 볼 엔딩. 실제 게임에선 EndingRouter 값이 우선")]
    [SerializeField] private bool useDebugEnding = false;
    [SerializeField] private EndingType debugEnding = EndingType.Escape;

    private void Start()
    {
        if (endCard != null) endCard.SetActive(false);
        ShowBg(null);

        // 회의/마지막 박수에서 전달한 실제 결과는 Inspector의 테스트 값보다 반드시 우선한다.
        if (!EndingRouter.TryConsumeResult(out EndingType ending))
        {
#if UNITY_EDITOR
            // Ending 씬을 직접 Play한 경우에만 테스트용 엔딩을 허용한다.
            ending = useDebugEnding ? debugEnding : EndingRouter.Result;
#else
            ending = EndingRouter.Result;
#endif
        }
        Debug.Log($"[Ending] 재생 시작: {ending}");
        StartCoroutine(Run(ending));
    }

    private IEnumerator Run(EndingType ending)
    {
        // 의심 연출은 Ending 씬에서 알아서 꺼짐 (SuspicionScreenFx.IsSuspicionScene)
        if (ending == EndingType.Sacrifice)
        {
            AudioManager.I?.PlayBgm(Bgm.EndingSacrifice);
            ShowBg(sacrificeBg);
            yield return Say("ending_sacrifice");
        }
        else
        {
            AudioManager.I?.PlayBgm(Bgm.EndingEscape);   // 히든도 이 BGM 이어서
            ShowBg(escapeBg);
            yield return Say("ending_escape");

            if (ending == EndingType.Hidden)
            {
                // ending_escape 마지막이 fadeout → 검은 화면에서 배경 바꾸고, ending_hidden 첫 줄 fadein으로 드러남
                ShowBg(hiddenBg);
                yield return Say("ending_hidden");
            }
        }

        Debug.Log($"[Ending] {ending} 끝");
        if (endCard != null) endCard.SetActive(true);

        // 마지막 Z가 바로 넘어가지 않게 한 프레임 쉼
        yield return null;
        while (!Input.GetKeyDown(KeyCode.Z)) yield return null;

        GameState.I.ResetForNewGame();
        SceneManager.LoadScene(titleScene);
    }

    private void ShowBg(GameObject bg)
    {
        if (escapeBg != null) escapeBg.SetActive(bg == escapeBg);
        if (hiddenBg != null) hiddenBg.SetActive(bg == hiddenBg);
        if (sacrificeBg != null) sacrificeBg.SetActive(bg == sacrificeBg);
    }

    private IEnumerator Say(string key)
    {
        var ds = DialogueSystem.I;
        if (ds == null)
        {
            Debug.LogWarning($"[Ending] 씬에 DialogueSystem 없음 → {key} 건너뜀 (A의 대화창 프리팹 배치 필요)");
            yield break;
        }

        while (ds.IsPlaying) yield return null;
        bool done = false;
        if (!ds.TryPlay(key, () => done = true)) yield break;
        while (!done) yield return null;
    }
}
