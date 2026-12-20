// Ending 씬 전용 (코더 B 씬). Ending 씬의 빈 오브젝트 "EndingController"에 붙임.
// 씬에 A의 대화창 프리팹(DialogueSystem)이 있어야 대사가 나옴.

using System.Collections;
using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 엔딩 진행. EndingRouter.Result를 읽어서
/// 탈출 = ending_escape / 히든 = ending_escape → ending_hidden / 제물 = ending_sacrifice
/// 를 BGM·배경과 함께 재생하고, 크레딧이 끝나면 타이틀로 복귀.
/// </summary>
public class EndingController : MonoBehaviour
{
    [Header("배경 (없으면 비워 둬도 됨)")]
    [SerializeField] private GameObject escapeBg;     // 새벽 선착장
    [SerializeField] private GameObject hiddenBg;     // 신문 1면
    [SerializeField] private GameObject sacrificeBg;  // 대청 / 배 안

    [Header("엔딩 전용 효과음")]
    [SerializeField] private AudioClip doorOpen;
    [SerializeField] private AudioClip pageTurn;
    private AudioSource sceneSfx;

    [Header("끝")]
    [SerializeField] private GameObject endCard;      // 기존 글자는 숨기고 갈무리 폰트만 크레딧에서 재사용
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
        if (!EndingRouter.TryConsumeResult(out EndingType ending, out bool hallPlayed))
        {
#if UNITY_EDITOR
            // Ending 씬을 직접 Play한 경우에만 테스트용 엔딩을 허용한다.
            ending = useDebugEnding ? debugEnding : EndingRouter.Result;
#else
            ending = EndingRouter.Result;
#endif
        }
        Debug.Log($"[Ending] 재생 시작: {ending}");
        StartCoroutine(Run(ending, hallPlayed));
    }

    private IEnumerator Run(EndingType ending, bool hallPlayed)
    {
        // 의심 연출은 Ending 씬에서 알아서 꺼짐 (SuspicionScreenFx.IsSuspicionScene)
        if (ending == EndingType.Sacrifice)
        {
            AudioManager.I?.PlayBgm(Bgm.EndingSacrifice);
            // 배 안 그림은 대청 대사가 아니라 실제 배 장면에서 처음 공개한다.
            // 씬 전환 시 ScreenFx가 초기화되므로 검은 화면을 명시적으로 유지.
            ShowBg(null);
            ScreenFx.Fade(true, 0f);
            if (hallPlayed && GameState.I != null) GameState.I.InputLocked = false;
            yield return PlayScript("ending_sacrifice", hallPlayed);
        }
        else
        {
            // 대본 첫 장면은 BGM 없이 파도만. 배 위 장면에서 탈출 음악이 시작된다.
            AudioManager.I?.StopBgm();
            ShowBg(escapeBg);
            yield return PlayScript("ending_escape");

            if (ending == EndingType.Hidden)
            {
                // ending_escape 마지막이 fadeout → 검은 화면에서 배경 바꾸고, ending_hidden 첫 줄 fadein으로 드러남
                ScreenFx.Fade(true, 0.35f);
                yield return new WaitForSecondsRealtime(0.35f);
                ShowBg(hiddenBg);
                yield return PlayScript("ending_hidden");
            }
        }

        // 현재 엔딩 BGM과 재생 중인 환경음은 크레딧 동안 그대로 이어진다.
        ScreenFx.Zoom(false);
        Debug.Log($"[Ending] {ending} 끝");
        // 기존 Z: 타이틀로 화면은 다시 켜지지 않는다. 크레딧 종료 후 타이틀로 복귀한다.
        yield return EndingCredits.Play(endCard);

        AudioManager.I?.StopAmbience(0f);
        AudioManager.I?.StopBgm();
        GameState.I?.ResetForNewGame();
        SceneManager.LoadScene(titleScene);
    }

    private void ShowBg(GameObject bg)
    {
        if (escapeBg != null) escapeBg.SetActive(bg == escapeBg);
        if (hiddenBg != null) hiddenBg.SetActive(bg == hiddenBg);
        if (sacrificeBg != null) sacrificeBg.SetActive(bg == sacrificeBg);
    }

    private static int FindSacrificeDoor(DialogueLine[] lines)
    {
        return lines == null ? -1 : Array.FindIndex(lines, line => line != null &&
            (line.text ?? "").StartsWith("(검은 화면.", StringComparison.Ordinal));
    }

    // 제물 엔딩 전반부는 현재 대청의 실제 주민·이장님·대화 UI로 표현.
    // 문 열리는 검은 장면부터 Ending 씬이 이어받는다.
    public static IEnumerator PlaySacrificeHall(Action<bool> onCompleted)
    {
        var lines = DialogueData.getLines("ending_sacrifice");
        int door = FindSacrificeDoor(lines);
        var ds = DialogueSystem.I;
        if (door <= 0 || ds == null || !ds.isActiveAndEnabled)
        {
            onCompleted?.Invoke(false);
            yield break;
        }

        while (ds.IsPlaying) yield return null;
        AudioManager.I?.PlayBgm(Bgm.EndingSacrifice);

        var batch = new List<DialogueLine>();
        for (int i = 0; i < door; i++)
        {
            var line = lines[i];
            if (line == null) continue;
            if ((line.text ?? "").StartsWith("(주민들의 박수가", StringComparison.Ordinal))
            {
                if (batch.Count > 0)
                {
                    yield return Say(batch.ToArray());
                    batch.Clear();
                }
                var gs = GameState.I;
                bool previousLock = gs != null && gs.InputLocked;
                if (gs != null) gs.InputLocked = true;
                yield return SacrificeCrowdClaps(true);
                if (gs != null) gs.InputLocked = previousLock;
            }
            else
            {
                batch.Add(line);
            }
        }
        if (batch.Count > 0) yield return Say(batch.ToArray());

        // 이 암전에서 실제 씬을 전환한다. 다음 씬에는 동일 대청 대사를 반복하지 않는다.
        if (GameState.I != null) GameState.I.InputLocked = true;
        ScreenFx.Fade(true, 0.65f);
        yield return new WaitForSecondsRealtime(0.65f);
        onCompleted?.Invoke(true);
    }

    private static IEnumerator SacrificeCrowdClaps(bool inVillage)
    {
        MeetingActor[] actors = inVillage ? FindObjectsOfType<MeetingActor>() : Array.Empty<MeetingActor>();
        var player = inVillage ? FindObjectOfType<PlayerController>() : null;
        if (player != null)
        {
            foreach (var actor in actors)
            {
                if (actor == null || actor.HasLeft || actor.IsChief) continue;
                Vector2 to = player.transform.position - actor.transform.position;
                Dir dir = Mathf.Abs(to.x) > Mathf.Abs(to.y)
                    ? (to.x > 0f ? Dir.Right : Dir.Left)
                    : (to.y > 0f ? Dir.Up : Dir.Down);
                actor.Face(dir);
            }
        }

        ScreenFx.Zoom(true);
        for (int i = 0; i < 5; i++)
        {
            foreach (var actor in actors)
                if (actor != null && actor.isActiveAndEnabled && !actor.HasLeft && !actor.IsChief)
                    actor.PlayClapOnce();
            AudioManager.I?.Play(Sfx.ClapCrowd, 0.75f);
            ScreenFx.CamShake(ScreenFx.Shake.Normal, 0.16f);
            yield return new WaitForSecondsRealtime(0.46f);
        }
        ScreenFx.Zoom(false);
    }

    // 원본 대본의 실제 대사/독백은 그대로 둔다.
    // 해당 컷에서 그림·효과음으로 표현 가능한 지문만 실제 연출로 치환한다.
    private IEnumerator PlayScript(string key, bool hallPlayed = false)
    {
        var lines = DialogueData.getLines(key);
        if (lines == null) yield break;
        var batch = new List<DialogueLine>();
        int first = key == "ending_sacrifice" && hallPlayed ? Mathf.Max(0, FindSacrificeDoor(lines)) : 0;
        for (int index = first; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line == null) continue;
            string text = line.text ?? "";
            bool harbor = key == "ending_escape" && text.StartsWith("(새벽. 선착장.", StringComparison.Ordinal);
            bool escapeBoat = key == "ending_escape" && text.StartsWith("(배 위.", StringComparison.Ordinal);
            bool headline = key == "ending_hidden" && text.StartsWith("(몇 주 뒤.", StringComparison.Ordinal);
            bool claps = key == "ending_sacrifice" && text.StartsWith("(주민들의 박수가", StringComparison.Ordinal);
            bool door = key == "ending_sacrifice" && text.StartsWith("(검은 화면.", StringComparison.Ordinal);
            bool sacrificeBoat = key == "ending_sacrifice" && text.StartsWith("(어두운 배 안.", StringComparison.Ordinal);
            bool ledger = key == "ending_sacrifice" && text.StartsWith("(장부가 한 장 넘어간다)", StringComparison.Ordinal);
            bool morning = key == "ending_sacrifice" && text.StartsWith("(다음 날 아침,", StringComparison.Ordinal);

            if (!harbor && !escapeBoat && !headline && !claps && !door && !sacrificeBoat && !ledger && !morning)
            {
                batch.Add(line);
                continue;
            }

            // 미리 모아 둔 대사가 끝난 뒤에만 다음 컷의 효과를 시작한다.
            if (batch.Count > 0)
            {
                yield return Say(batch.ToArray());
                batch.Clear();
            }

            if (harbor)
            {
                AudioManager.I?.StopBgm();
                AudioManager.I?.PlayAmbience(Sfx.IntroHarbor, 0.4f);
                yield return new WaitForSecondsRealtime(1.1f);
            }
            else if (escapeBoat)
            {
                AudioManager.I?.PlayBgm(Bgm.EndingEscape);
                AudioManager.I?.PlayAmbience(Sfx.IntroBoat, 0.8f);
                // 별도의 배 위 그림이 없으므로 장면 설명은 그대로 유지.
                batch.Add(line);
            }
            else if (headline)
            {
                AudioManager.I?.StopAmbience(0.6f);
                ScreenFx.Fade(false, 0.8f);
                ScreenFx.Zoom(true);
                yield return new WaitForSecondsRealtime(0.9f);
                ScreenFx.Zoom(false);
            }
            else if (claps)
            {
                // Ending 씬 직접 Play 등 대청 전반부를 재생하지 않은 경우에만 대체 연출.
                yield return SacrificeCrowdClaps(false);
            }
            else if (door)
            {
                if (!hallPlayed)
                {
                    ScreenFx.Fade(true, 0.65f);
                    yield return new WaitForSecondsRealtime(0.65f);
                }
                PlaySceneSfx(doorOpen, 0.85f);
                AudioManager.I?.PlayAmbience(Sfx.IntroHarbor, 0.7f);
                yield return new WaitForSecondsRealtime(doorOpen != null ?
                    Mathf.Clamp(doorOpen.length, 0.9f, 2f) : 1.1f);
            }
            else if (sacrificeBoat)
            {
                ShowBg(sacrificeBg);
                ScreenFx.Fade(false, 0.8f);
                yield return new WaitForSecondsRealtime(0.9f);
                AudioManager.I?.PlayAmbience(Sfx.IntroBoat, 0.6f);
            }
            else if (ledger)
            {
                PlaySceneSfx(pageTurn, 0.65f);
                // 장부 내용은 원문 그대로, 소리 지시만 제거한다.
                batch.Add(new DialogueLine
                {
                    speaker = line.speaker, portrait = line.portrait, type = line.type, fx = line.fx,
                    text = text.Substring("(장부가 한 장 넘어간다)".Length).TrimStart()
                });
            }
            else if (morning)
            {
                AudioManager.I?.StopAmbience(0.5f);
                ScreenFx.Fade(true, 0.65f);
                yield return new WaitForSecondsRealtime(0.65f);
                AudioManager.I?.Play(Sfx.Morning);
                // 빈집 컷은 미제작: 새 그림 대신 검은 화면에 대본의 장면 설명과 대사를 표시.
                batch.Add(line);
            }
        }
        if (batch.Count > 0) yield return Say(batch.ToArray());
    }

    private void PlaySceneSfx(AudioClip clip, float volume)
    {
        if (clip == null) return;
        if (sceneSfx == null)
        {
            sceneSfx = gameObject.AddComponent<AudioSource>();
            sceneSfx.playOnAwake = false;
            sceneSfx.loop = false;
            sceneSfx.spatialBlend = 0f;
        }
        sceneSfx.PlayOneShot(clip, volume);
    }

    private static IEnumerator Say(DialogueLine[] lines)
    {
        var ds = DialogueSystem.I;
        if (ds == null)
        {
            Debug.LogWarning("[Ending] 씬에 DialogueSystem 없음");
            yield break;
        }

        while (ds.IsPlaying) yield return null;
        bool done = false;
        // 오프닝처럼 지문/시스템 문장도 페이지 단위 타이핑.
        if (!ds.PlayLines(lines, () => done = true, true)) yield break;
        while (!done && ds != null && ds.IsPlaying) yield return null;
    }
}
