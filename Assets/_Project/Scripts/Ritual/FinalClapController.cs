// 프리팹: Prefabs/FinalClap.prefab (자기 Canvas + 「이장님의 박수」 게이지 UI) → A가 Hall 씬에 배치.
// 회의는 Village 씬 안 대청(ChiefHall)에서 진행 → 프리팹은 Resources/FinalClap.prefab에서 알아서 불러옴 (씬 배치 불필요).
// 시작: 3일차 이장님 발언이 끝나면(meeting.json chief.then == "final_clap", 반박 못 해도)
//       FinalClapController.StartFinal();
// 디버그: Shift+3 (DebugKeys) → 바로 마지막 박수. 대청 주민(MeetingActors)이 보이는 상태에서 눌러야 연출이 다 보임

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 마지막 박수 진행과 판정.
/// 게이지 3칸 가득 → 이장님 웨이브 3번(짝! / 짝!짝! / 짝짝짝짝!) → 웨이브마다 응답 창.
/// 응답 창 안에 Space = 플레이어가 따라 침(가득이면 제물, 아니면 1칸 회복).
/// 안 치면: 깨운 이름 있는 주민이 3명 이상이면 1칸 깨짐(남은 1명은 2번째 웨이브에 혼자 따라 치지만 회복 없음),
/// 3명 미만이면 못 깨운 주민이 따라 쳐서 1칸 회복.
/// 3칸 다 깨지면 탈출(취재 단서 4개 이상이면 히든), 3웨이브 끝나도 남아 있으면 제물.
/// </summary>
public class FinalClapController : MonoBehaviour
{
    /// <summary>
    /// 마지막 박수 시작 (어디서 불러도 됨). 씬에 없으면 Resources/FinalClap 프리팹을 하나 만들어서 시작.
    /// 이미 진행 중이면 무시.
    /// </summary>
    public static void StartFinal()
    {
        var fc = I;
        if (fc == null)
        {
            var prefab = Resources.Load<FinalClapController>("FinalClap");
            if (prefab == null) { Debug.LogError("[FinalClap] Resources/FinalClap 프리팹 없음"); return; }
            fc = Instantiate(prefab);
            fc.name = "[FinalClap]";
        }
        fc.Begin();
    }

    /// <summary>지금 있는 마지막 박수 (없으면 null). 시작은 StartFinal() 사용.</summary>
    public static FinalClapController I { get; private set; }

    /// <summary>게이지가 0이 돼 무너지는 순간. v4 "무너지는 이장님 뒤 주민 퇴장"이 듣고 처리.</summary>
    public static event Action Collapsed;

    const int MaxGauge = 3;

    // 주민 순서 = final_break 순서 (정 → 최 → 박), 한 씨는 깨짐 대사 없음
    static readonly string[] VillagerOrder = { "jeong", "choi", "park", "han" };
    static readonly string[] VillagerNames = { "정 씨", "최 씨", "박 씨", "한 씨" };

    [Header("UI (프리팹 안)")]
    [SerializeField] private GameObject root;            // 게이지 묶음 전체. 시작 전엔 꺼 둠
    [SerializeField] private Image[] slots = new Image[3];   // 왼쪽부터 1·2·3칸
    [SerializeField] private Sprite slotFull;            // UI_ClapGauge_full
    [SerializeField] private Sprite slotBroken;          // UI_ClapGauge_broken
    [SerializeField] private TMP_Text shoutText;         // 화면 가운데 "짝!" 글자

    [Header("대청 금 가는 연출 (끝날 때 한 번)")]
    [SerializeField] private SpriteRenderer hallRenderer; // 대청 배경. 비우면 씬의 "ChiefHall/ChiefHall"을 찾아 씀
    [SerializeField] private Sprite[] crackFrames;        // Map_Hall_event_00 ~ _12
    [SerializeField] private float crackFps = 7f;

    [Header("무너진 뒤 주민 퇴장")]
    [SerializeField] private Transform exitPoint;          // 대청 출구. 비우면 씬의 "MeetingExit"(A의 회의 출구), 그것도 없으면 화면 아래로
    [SerializeField] private Vector2 exitStagger = new Vector2(0f, 1.5f);   // 한 명씩 엇갈려 일어나게
    [SerializeField] private float exitMaxWait = 6f;       // 이 시간이 지나면 다 못 나가도 엔딩으로

    [Header("타이밍")]
    [SerializeField] private float responseWindow = 1.25f; // 칸마다 응답 창
    [SerializeField] private float wavePause = 0.8f;       // 웨이브 사이 숨 고르기
    [SerializeField] private float clapGap = 0.35f;        // 2번째 웨이브 짝 간격
    [SerializeField] private float fastClapGap = 0.18f;    // 3번째 웨이브 짝짝짝짝 간격

    [Header("판정")]
    [SerializeField] private int awakenToBreak = 3;        // 깨운 '이름 있는' 주민이 이 수 이상이면 침묵 → 1칸 깨짐
    [SerializeField] private int loneFollowWave = 1;       // 3명 깨웠을 때 남은 1명이 혼자 따라 치는 웨이브 ("쳐라!" 다음)

    [Header("촛불 (깨질 때마다 대청이 어두워짐)")]
    [SerializeField] private float dimPerBreak = 0.18f;   // 3칸 다 깨지면 0.54

    [Header("연출")]
    [SerializeField] private float bigScale = 1.5f;
    [SerializeField] private Color redColor = new Color32(0xD8, 0x48, 0x3C, 0xFF);   // 팔레트 RD

    /// <summary>진행 중인지. 중복 시작 막기용.</summary>
    public bool IsRunning { get; private set; }

    int gauge;
    int breakCount;
    bool followShown;     // final_han_clap 대사는 처음 한 번만
    List<MeetingActor> villagers = new List<MeetingActor>();   // 대청 주민 (HallCrowd가 관리)
    Transform chief;
    PlayerController player;
    Color shoutBaseColor;
    float shoutBaseSize;
    Vector2 shoutBasePos;

    private void Awake()
    {
        I = this;
        if (root != null) root.SetActive(false);
        if (shoutText != null)
        {
            shoutBaseColor = shoutText.color;
            shoutBaseSize = shoutText.fontSize;
            shoutBasePos = shoutText.rectTransform.anchoredPosition;
            shoutText.gameObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (I == this) I = null;
    }

    /// <summary>씬에서 대청 주민·이장님·플레이어·배경을 찾음 → A 씬 오브젝트를 인스펙터로 연결할 필요 없음.</summary>
    private void FindSceneObjects()
    {
        villagers = HallCrowd.I != null
            ? HallCrowd.I.Present()
            : new List<MeetingActor>();

        player = FindObjectOfType<PlayerController>();

        chief = DayMeetingController.I != null
            ? DayMeetingController.I.MeetingChief
            : null;

        // 기존 마커 검색을 예비 경로로 유지
        if (chief == null)
        {
            foreach (var m in FindObjectsOfType<LandmarkMarker>())
            {
                if (m.Landmark == Landmark.ChiefHouse)
                {
                    chief = m.transform;

                    break;
                }
            }
        }

        // 현재 대청 배경의 SpriteRenderer 검색
        if (hallRenderer == null)
        {
            GameObject hall = MapTransitionManager.I != null
                ? MapTransitionManager.I.CurrentArea
                : null;

            if (hall == null || hall.name != "ChiefHall")
            {
                hall = GameObject.Find("ChiefHall");
            }

            if (hall != null)
            {
                hallRenderer = hall.GetComponent<SpriteRenderer>();
            }
        }

        if (hallRenderer == null)
        {
            Debug.LogWarning("대청 배경 SpriteRenderer를 찾지 못했습니다.");
        }
    }

    /// <summary>마지막 박수 시작. 이미 진행 중이면 무시.</summary>
    public void Begin()
    {
        if (IsRunning) return;
        StartCoroutine(Run());
    }

    // ── 진행 ───────────────────────────────────────────────

    private IEnumerator Run()
    {
        IsRunning = true;

        FindSceneObjects();

        gauge = MaxGauge;
        followShown = false;

        if (player != null)
        {
            player.MovementLocked = true;
        }

        AudioManager.I?.PlayBgm(Bgm.FinalClap);

        if (root != null)
        {
            root.SetActive(true);
        }

        RefreshGauge();

        // 보스전 시작 시 기본 배경 유지
        ScreenFx.SetDim(0f);

        if (hallRenderer != null &&
            crackFrames != null &&
            crackFrames.Length > 0 &&
            crackFrames[0] != null)
        {
            hallRenderer.sprite = crackFrames[0];
        }

        yield return Say("final_start");

        for (int wave = 0; wave < 3; wave++)
        {
            // 이장님의 웨이브별 대사
            yield return SayIndexed("final_wave_shout", wave);

            yield return new WaitForSeconds(wavePause);

            // 이장님 박수
            yield return ChiefClaps(wave);

            // 플레이어의 Space 입력 확인
            bool playerClapped = false;
            float t = 0f;

            while (t < responseWindow)
            {
                if (Input.GetKeyDown(KeyCode.Space))
                {
                    playerClapped = true;

                    break;
                }

                yield return null;

                t += Time.deltaTime;
            }

            HideShout();

            // 플레이어가 박수를 친 경우
            if (playerClapped)
            {
                bool wasFull = gauge >= MaxGauge;

                PlayerClap();

                yield return Say("final_player_clap");

                // 게이지가 가득 찬 상태에서 박수
                if (wasFull)
                {
                    yield return Finish(EndingType.Sacrifice);

                    yield break;
                }
            }
            // 플레이어가 침묵하고 주민을 3명 이상 설득
            else if (MeetingDebate.PersuadedCount >= awakenToBreak)
            {
                // 기존 3명 설득 시 남은 한 명의 박수 연출
                if (wave == loneFollowWave &&
                    FirstNotAwakened() >= 0)
                {
                    yield return LoneFollow();
                }

                // 게이지 1칸 파괴 및 주민 대사
                yield return BreakOne(wave);

                if (gauge <= 0)
                {
                    yield return Collapse();

                    yield return Finish(EndingRouter.EscapeOrHidden());

                    yield break;
                }
            }
            // 설득된 주민이 3명 미만
            else
            {
                // 설득되지 않은 주민이 따라 박수
                yield return Follow();

                // 이미 설득된 주민은 대사 후 등 돌림
                yield return SpeakAndTurnAwakened(wave);
            }
        }

        // 3웨이브 종료 후에도 게이지가 남아 있으면
        // 제물 엔딩
        yield return Finish(EndingType.Sacrifice);
    }

    /// <summary>이장님 박수. 웨이브마다 횟수·글자 효과가 세진다 (README_data 연출표).</summary>
    private IEnumerator ChiefClaps(int wave)
    {
        string[][] steps =
        {
        new[] { "짝!" },

        new[] { "짝!", "짝! 짝!" },

        new[]
        {
            "짝",
            "짝짝",
            "짝짝짝",
            "짝짝짝짝!"
        }
    };

        string[] step = steps[wave];

        float gap = wave == 2
            ? fastClapGap
            : clapGap;

        MeetingActor chiefActor = chief != null
            ? chief.GetComponent<MeetingActor>()
            : null;

        for (int i = 0; i < step.Length; i++)
        {
            // 이장님 박수 스프라이트 애니메이션
            chiefActor?.PlayClapOnce();

            // 박수 소리
            AudioManager.I?.Play(Sfx.ClapSingle);

            // 짝! 글자
            ShowShout(step[i], wave);

            // 웨이브별 화면 흔들림
            ScreenFx.CamShake(
                wave == 0
                ? ScreenFx.Shake.Weak
                : wave == 1
                    ? ScreenFx.Shake.Normal
                    : ScreenFx.Shake.Strong
            );

            yield return new WaitForSeconds(gap);
        }
    }

    private void PlayerClap()
    {
        AudioManager.I?.Play(Sfx.ClapSingle);
        if (player != null) player.GetComponent<PlayerAnimation>()?.PlayClap();
        if (gauge < MaxGauge) gauge++;
        RefreshGauge();
        Debug.Log($"[FinalClap] 플레이어 박수 → 게이지 {gauge}");
    }

    /// <summary>아무도 안 침 → 1칸 깨짐. 깨운 주민 중 순서대로 한 명이 이장님에게서 고개를 돌림.</summary>
    private IEnumerator BreakOne(int wave)
    {
        gauge = Mathf.Max(0, gauge - 1);

        RefreshGauge();

        AudioManager.I?.Play(Sfx.GaugeBreak);

        // 주민 대사 출력 후 등을 돌림
        yield return SpeakAndTurnAwakened(wave);

        Debug.Log($"[FinalClap] 게이지 깨짐 → {gauge}");
    }

    /// <summary>깨운 주민이 모자람 → 못 깨운 주민이 따라 쳐서 1칸 회복 (가득이면 그대로).</summary>
    private IEnumerator Follow()
    {
        int order = FollowerClap();
        if (gauge < MaxGauge) gauge++;
        RefreshGauge();
        Debug.Log($"[FinalClap] {(order >= 0 ? VillagerOrder[order] : "주민")} 따라 침 → 게이지 {gauge}");
        yield return FollowLine(order);
    }

    /// <summary>3명 이상 깨웠을 때 남은 1명이 혼자 따라 침. 회복 없음 (바로 뒤에 BreakOne).</summary>
    private IEnumerator LoneFollow()
    {
        int order = FollowerClap();
        Debug.Log($"[FinalClap] {(order >= 0 ? VillagerOrder[order] : "주민")} 혼자 따라 침 → 회복 없음");
        yield return FollowLine(order);
    }

    /// <summary>첫 번째 못 깨운 주민이 박수 한 번. 그 주민 순서 번호를 돌려줌 (없으면 -1).</summary>
    private int FollowerClap()
    {
        int order = FirstNotAwakened();
        MeetingActor v = order >= 0 ? FindVillager(VillagerOrder[order]) : null;
        if (v != null) v.PlayClapOnce();

        // 못 깨운 일반 주민들도 같이 따라 침
        if (HallCrowd.I != null)
            foreach (var e in HallCrowd.I.SleepingExtras()) e.PlayClapOnce();

        AudioManager.I?.Play(Sfx.ClapSingle);
        return order;
    }

    /// <summary>n번째 깨짐에 맞춰 깨어난 일반 주민 2명이 이장님에게서 고개를 돌림 (명단 순서대로 2명씩).</summary>
    private void TurnAwayExtras(int n)
    {
        if (HallCrowd.I == null || chief == null) return;
        var awake = HallCrowd.I.AwakeExtras();
        for (int i = n * 2; i < n * 2 + 2 && i < awake.Count; i++)
            awake[i].LookAwayFrom(chief.position);
    }

    /// <summary>final_han_clap 대사. 처음 한 번만, 한 씨가 아니면 이름만 바꿔 씀.</summary>
    private IEnumerator FollowLine(int order)
    {
        if (followShown || order < 0) yield break;
        followShown = true;

        DialogueLine[] lines = DialogueData.getLines("final_han_clap");
        if (lines == null) yield break;

        var copy = new DialogueLine[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            copy[i] = new DialogueLine
            {
                speaker = lines[i].speaker,
                portrait = lines[i].portrait,
                text = lines[i].text.Replace("한 씨", VillagerNames[order]),
                type = lines[i].type,
                fx = lines[i].fx,
            };
        }
        yield return SayLines(copy);
    }

    /// <summary>게이지 0 → 대청 금 가는 연출 한 번 → 무너지는 대사.</summary>
    private IEnumerator Collapse()
    {
        AudioManager.I?.StopBgm();

        if (root != null)
        {
            root.SetActive(false);
        }

        MeetingActor chiefActor = chief != null
            ? chief.GetComponent<MeetingActor>()
            : null;

        DialogueLine[] lines =
            DialogueData.getLines("final_collapse");

        if (lines != null && lines.Length >= 3)
        {
            // 1. 이장님 혼자 느린 박수 두 번
            for (int i = 0; i < 2; i++)
            {
                chiefActor?.PlayClapOnce();

                AudioManager.I?.Play(Sfx.ClapSingle);

                yield return SayLines(
                    new DialogueLine[] { lines[i] }
                );
            }

            // 2. 이장님이 주저앉는 대사 출력
            DialogueSystem ds = DialogueSystem.I;

            if (ds != null)
            {
                while (ds.IsPlaying)
                {
                    yield return null;
                }

                ds.PlayLines(
                    new DialogueLine[] { lines[2] }
                );
            }

            // 대사가 표시되면 대청 애니메이션 재생
            yield return PlayCrack();

            Collapsed?.Invoke();

            // 애니메이션이 끝나고 대사도 끝날 때까지 기다림
            while (ds != null && ds.IsPlaying)
            {
                yield return null;
            }

            // 3. 기존 이장님 붕괴 컷씬
            // 마지막 주민 퇴장 대사는 제외
            int cutCount = lines.Length - 4;

            if (cutCount > 0)
            {
                DialogueLine[] collapseLines =
                    new DialogueLine[cutCount];

                Array.Copy(
                    lines,
                    3,
                    collapseLines,
                    0,
                    collapseLines.Length
                );

                bool cutPlayed = false;

                yield return MeetingCutsceneOverlay.PlayCollapse(
                    collapseLines,
                    ok => cutPlayed = ok
                );

                // 컷씬 재생 실패 시 기존 대사 출력
                if (!cutPlayed)
                {
                    yield return SayLines(collapseLines);
                }
            }

            // 4. 원래 대청 화면으로 돌아온 후 주민 퇴장 대사
            if (lines.Length > 3)
            {
                yield return SayLines(
                    new DialogueLine[]
                    {
                    lines[lines.Length - 1]
                    }
                );
            }
        }
        else
        {
            // 대사 데이터가 누락되어도 배경 연출 진행
            yield return PlayCrack();

            Collapsed?.Invoke();

            yield return SayLines(lines);
        }

        // 5. 주민 전원 퇴장
        yield return VillagersLeave();
    }

    /// <summary>무너진 이장님을 두고 주민 전원(이름 있는 주민 + 일반 주민)이 출구로 걸어 나감.</summary>
    private IEnumerator VillagersLeave()
    {
        Vector3 exit = ExitPosition();
        int count = 0;
        foreach (var v in villagers)
        {
            if (v == null || !v.gameObject.activeInHierarchy) continue;
            v.WalkOut(exit, UnityEngine.Random.Range(exitStagger.x, exitStagger.y));
            count++;
        }
        Debug.Log($"[FinalClap] 주민 {count}명 퇴장 → {exit}");

        float t = 0f;
        while (t < exitMaxWait && !AllLeft())
        {
            yield return null;
            t += Time.deltaTime;
        }
        yield return new WaitForSeconds(0.5f);   // 텅 빈 대청을 잠깐 보여 줌
    }

    private Vector3 ExitPosition()
    {
        if (exitPoint != null) return exitPoint.position;

        var named = GameObject.Find("MeetingExit") ?? GameObject.Find("HallExit");
        if (named != null) return named.transform.position;

        // 출구가 없으면 화면 아래 밖으로 (화면 높이 270px = 16.875칸, 반 + 여유)
        Vector3 c = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        return new Vector3(c.x, c.y - 10f, 0f);
    }

    private bool AllLeft()
    {
        foreach (var v in villagers)
            if (v != null && v.gameObject.activeInHierarchy && !v.HasLeft) return false;
        return true;
    }

    private IEnumerator PlayCrack()
    {
        Debug.Log("[FinalClap] 대청 애니메이션 시작");

        // 현재 대청 오브젝트를 다시 찾음
        GameObject hall = MapTransitionManager.I != null
            ? MapTransitionManager.I.CurrentArea
            : null;

        if (hall != null && hall.name == "ChiefHall")
        {
            hallRenderer = hall.GetComponent<SpriteRenderer>();
        }

        if (hallRenderer == null)
        {
            Debug.LogError("대청 SpriteRenderer 연결 실패");

            yield break;
        }

        if (crackFrames == null || crackFrames.Length < 13)
        {
            Debug.LogError("Crack Frames 연결 실패");

            yield break;
        }

        float frameTime = 2f / Mathf.Max(0.01f, crackFps);

        for (int i = 0; i < crackFrames.Length; i++)
        {
            if (crackFrames[i] != null)
            {
                hallRenderer.sprite = crackFrames[i];

                Debug.Log($"[FinalClap] 배경 변경: {crackFrames[i].name}");
            }

            if (i == 7 || i == 10)
            {
                AudioManager.I?.Play(Sfx.CandleOut);
            }

            yield return new WaitForSecondsRealtime(frameTime);
        }

        // 마지막 배경을 충분히 보여준 후 컷씬 전환
        yield return new WaitForSecondsRealtime(1f);

        Debug.Log("[FinalClap] 대청 애니메이션 완료");
    }

    private IEnumerator Finish(EndingType ending)
    {
        HideShout();
        Debug.Log($"[FinalClap] 끝 → {ending}");
        if (ending == EndingType.Sacrifice)
        {
            // 게이지만 종료하고, 대청 배우와 플레이어 잠금은 실제 컷씬 전환까지 유지.
            // IsRunning을 먼저 false로 만들면 DayMeetingController가 대청 주민을 숨긴다.
            if (root != null) root.SetActive(false);
            yield return EndingRouter.GoSacrificeFromVillage();
            yield break;
        }

        if (player != null) player.MovementLocked = false;
        IsRunning = false;
        EndingRouter.Go(ending);
    }

    // ── 게이지 UI ──────────────────────────────────────────

    private void RefreshGauge()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == null) continue;
            Sprite s = i < gauge ? slotFull : slotBroken;   // 왼쪽부터 차 있음, 오른쪽부터 깨짐
            slots[i].sprite = s;
            // full(41×28)과 broken(32×25) 크기가 달라서 그림 크기에 맞춤.
            // Canvas 480×270 + Reference PPU 16 + 스프라이트 PPU 16 → 1픽셀 = 1유닛
            if (s != null) slots[i].rectTransform.sizeDelta = s.rect.size;
        }
    }

    // ── "짝!" 글자 ─────────────────────────────────────────

    private Coroutine shoutShake;

    private void ShowShout(string s, int wave)
    {
        if (shoutText == null) return;
        shoutText.gameObject.SetActive(true);
        shoutText.text = s;
        shoutText.fontSize = shoutBaseSize * bigScale;                  // 웨이브 전부 big
        shoutText.color = wave == 2 ? redColor : shoutBaseColor;         // 3번째만 red
        if (wave == 2 && shoutShake == null) shoutShake = StartCoroutine(ShakeText());  // 3번째만 shake
    }

    private void HideShout()
    {
        if (shoutText == null) return;
        if (shoutShake != null) { StopCoroutine(shoutShake); shoutShake = null; }
        shoutText.rectTransform.anchoredPosition = shoutBasePos;
        shoutText.gameObject.SetActive(false);
    }

    private IEnumerator ShakeText()
    {
        // 글자 덩어리를 1~2픽셀씩 떨게 (글자별 진동은 A 대화창 shake 담당)
        while (true)
        {
            shoutText.rectTransform.anchoredPosition =
                shoutBasePos + new Vector2(UnityEngine.Random.Range(-2, 3), UnityEngine.Random.Range(-2, 3));
            yield return new WaitForSeconds(0.04f);
        }
    }

    // ── 대사 (A의 DialogueSystem 사용) ─────────────────────

    private IEnumerator Say(string key) => SayLines(DialogueData.getLines(key));

    private IEnumerator SayIndexed(string key, int index) => SayLines(DialogueData.getLines(key, index));

    private IEnumerator SayLines(DialogueLine[] lines)
    {
        var ds = DialogueSystem.I;
        if (ds == null || lines == null) yield break;

        // 다른 대화가 아직 닫히는 중이면 잠깐 기다림
        while (ds.IsPlaying) yield return null;

        bool done = false;
        if (!ds.PlayLines(lines, () => done = true)) yield break;
        while (!done) yield return null;
    }

    // ── 주민 찾기 ──────────────────────────────────────────

    private int NthAwakened(int n)
    {
        int seen = 0;
        for (int i = 0; i < VillagerOrder.Length; i++)
        {
            if (!IsAwake(VillagerOrder[i])) continue;
            if (seen == n) return i;
            seen++;
        }
        return -1;
    }

    /// <summary>
    /// 깨운 '이름 있는' 주민 수 (정·최·박·한).
    /// v5: 한 명 깨울 때 일반 주민 2명도 같이 깨어나서 Awakened.Count는 쓰면 안 됨.
    /// </summary>
    private static int NamedAwakeCount()
    {
        int n = 0;
        foreach (var id in VillagerOrder)
            if (IsAwake(id)) n++;
        return n;
    }

    private int FirstNotAwakened()
    {
        for (int i = 0; i < VillagerOrder.Length; i++)
            if (!IsAwake(VillagerOrder[i])) return i;
        return -1;
    }

    private static bool IsAwake(string id)
    {
        foreach (var a in GameState.I.Awakened)
            if (a == id) return true;
        return false;
    }

    private MeetingActor FindVillager(string id)
    {
        if (villagers == null) return null;
        foreach (var v in villagers)
            if (v != null && v.Id == id) return v;
        return null;
    }

    private IEnumerator SpeakAndTurnAwakened(int wave)
    {
        int persuadedCount = MeetingDebate.PersuadedCount;

        // 설득된 주민이 모두 대사를 했다면 종료
        if (wave >= persuadedCount)
        {
            yield break;
        }

        // 기본적으로 한 웨이브에 한 명
        int speakerCount = 1;

        // 4명을 설득한 경우 마지막 웨이브에는 두 명
        if (persuadedCount == 4 && wave == 2)
        {
            speakerCount = 2;
        }

        List<MeetingActor> turningActors =
            new List<MeetingActor>();

        for (int i = 0; i < speakerCount; i++)
        {
            // 설득된 주민만 대상으로 순서 결정
            int order = NthAwakened(wave + i);

            if (order < 0)
            {
                break;
            }

            string id = VillagerOrder[order];

            MeetingActor actor = FindVillager(id);

            // 해당 주민의 대사가 끝날 때까지 기다림
            yield return SayIndexed("final_break", order);

            if (actor != null)
            {
                turningActors.Add(actor);
            }
        }

        // 해당 웨이브의 모든 대사가 종료된 후
        // 이름 있는 주민들이 등을 돌림
        foreach (MeetingActor actor in turningActors)
        {
            actor.Face(Dir.Down);
        }

        // 설득된 일반 주민도 한 명당 두 명씩
        // 같이 등을 돌림
        if (HallCrowd.I != null)
        {
            List<MeetingActor> extras =
                HallCrowd.I.AwakeExtras();

            int start = wave * 2;
            int end = Mathf.Min(
                start + speakerCount * 2,
                extras.Count
            );

            for (int i = start; i < end; i++)
            {
                extras[i].Face(Dir.Down);
            }
        }
    }

    private IEnumerator PlayHallDamage()
    {
        int damage = Mathf.Clamp(
            MaxGauge - gauge,
            0,
            MaxGauge
        );

        // 기존 화면 어두워지는 효과 유지
        ScreenFx.SetDim(dimPerBreak * damage);

        if (damage == 0)
        {
            yield break;
        }

        if (hallRenderer == null ||
            crackFrames == null ||
            crackFrames.Length < 13)
        {
            Debug.LogWarning("대청 연출 스프라이트가 누락되었습니다.");

            yield break;
        }

        // 실제로 촛불이 꺼지는 두 번째,
        // 세 번째 파괴에서 효과음 출력
        if (damage >= 2)
        {
            AudioManager.I?.Play(Sfx.CandleOut);
        }

        int firstFrame = (damage - 1) * 4 + 1;
        int lastFrame = damage * 4;

        float frameTime = 1f / Mathf.Max(0.01f, crackFps);

        for (int i = firstFrame; i <= lastFrame; i++)
        {
            if (crackFrames[i] != null)
            {
                hallRenderer.sprite = crackFrames[i];
            }

            yield return new WaitForSeconds(frameTime);
        }
    }

    private void SetHallDamage()
    {
        int damage = Mathf.Clamp(
            MaxGauge - gauge,
            0,
            MaxGauge
        );

        ScreenFx.SetDim(dimPerBreak * damage);

        if (hallRenderer == null ||
            crackFrames == null ||
            crackFrames.Length < 13)
        {
            return;
        }

        int frameIndex = damage * 4;

        if (crackFrames[frameIndex] != null)
        {
            hallRenderer.sprite = crackFrames[frameIndex];
        }
    }
}
