// 게임 진행 상태 저장소. 씬이 바뀌어도 유지된다 (DontDestroyOnLoad).
// 씬에 직접 넣지 않아도 게임 시작 시 자동으로 하나 생성된다.
//
// 읽기:  int s = GameState.I.Suspicion;   bool has = GameState.I.Clues.Contains("diary");
// 쓰기:  GameState.I.AddSuspicion(30);     GameState.I.AddClue("diary");
// 값은 밖에서 직접 대입 못 함(private set). 반드시 메서드로 바꿔야 이벤트가 같이 나간다.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameState : MonoBehaviour
{
    public const int MaxSuspicion = 100;

    // ── 싱글톤 ─────────────────────────────────────────────
    public static GameState I { get; private set; }

    // 첫 씬이 로드되기 직전에 Unity가 자동으로 호출 → 어느 씬에서 Play 눌러도 GameState가 있음
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        if (I != null) return;
        var go = new GameObject("[GameState]");
        go.AddComponent<GameState>();   // AddComponent 순간 Awake가 실행되어 I가 채워짐
    }

    public static GameState EnsureInstance()
    {
        if (I == null) Bootstrap();
        return I;
    }

    void Awake()
    {
        if (I != null && I != this) 
        { Destroy(gameObject); return; }  // 혹시 두 개 생기면 나중 것 삭제
        I = this;
        DontDestroyOnLoad(gameObject);
    }

    // ── 의심 ───────────────────────────────────────────────
    public int Suspicion { get; private set; }   // 0~100
    private bool caughtNotified;
    private float nextCaughtCheck;

    /// <summary>의심 증감. 0~100으로 자르고 SuspicionChanged 발생. 100에 처음 닿으면 Caught 발생.</summary>
    public void AddSuspicion(int v) => AddSuspicion(v, null);

    // 기존 호출 계약 유지. 의식/검사/토론에서는 어떤 행동 때문에 변했는지 같이 전달.
    public void AddSuspicion(int v, string reason)
    {
        if (DayRetryInProgress || Suspicion >= MaxSuspicion) return;
        int before = Suspicion;
        Suspicion = Mathf.Clamp(Suspicion + v, 0, MaxSuspicion);

        if (Suspicion == before) return;                         // 안 바뀌었으면 조용히
        try
        {
            GameEvents.RaiseSuspicionChanged(Suspicion);
            int delta = Suspicion - before;
            string value = delta > 0 ? $"의심도 +{delta}" : $"의심도 {delta}";
            GameEvents.RaiseStatusNotice(value,
                string.IsNullOrEmpty(reason) ? (delta > 0 ? "의심이 높아짐" : "의심이 낮아짐") : reason,
                delta > 0);
        }
        finally
        {
            // HUD 또는 다른 이벤트 구독자에 문제가 있어도 100 판정만은 반드시 실행.
            if (Suspicion >= MaxSuspicion) TryShowGameOver();
        }
    }

    /// <summary>의심 값 직접 지정 (디버그용). 100이면 일반 플레이와 동일하게 게임오버.</summary>
    public void SetSuspicion(int v)
    {
        if (DayRetryInProgress) return;
        Suspicion = Mathf.Clamp(v, 0, MaxSuspicion);
        if (Suspicion < MaxSuspicion)
        {
            caughtNotified = false;
            nextCaughtCheck = 0f;
        }
        try { GameEvents.RaiseSuspicionChanged(Suspicion); }
        finally { if (Suspicion >= MaxSuspicion) TryShowGameOver(); }
    }

    // 씬에서 UI가 누락돼 이벤트를 놓쳤거나 생성에 실패한 경우 GameState가 다시 검사한다.
    private void Update()
    {
        if (I == this && !DayRetryInProgress && Suspicion >= MaxSuspicion &&
            Time.unscaledTime >= nextCaughtCheck)
            TryShowGameOver();
    }

    private void TryShowGameOver()
    {
        if (DayRetryInProgress || Suspicion < MaxSuspicion ||
            SceneManager.GetActiveScene().name != "Village") return;

        nextCaughtCheck = Time.unscaledTime + 0.5f;
        try { GameOverController.ShowForCaught(); }
        finally
        {
            // 기존 Caught 이벤트 계약 유지: 같은 사망에서 한 번만 발생.
            if (!caughtNotified)
            {
                caughtNotified = true;
                Debug.Log($"[GameOver] {Day}일차 의심도 {Suspicion}: Caught 판정.");
                GameEvents.RaiseCaught();
            }
        }
    }

    // ── 단서 / 주민 ─────────────────────────────────────────
    // HashSet: 같은 ID가 두 번 들어가지 않는 모음. 밖에는 읽기 전용으로만 보여줌.
    readonly HashSet<string> clues      = new HashSet<string>();
    readonly HashSet<string> pressClues = new HashSet<string>();
    readonly HashSet<string> awakened   = new HashSet<string>();
    private readonly HashSet<string> collectedPressHistory = new HashSet<string>();

    public IReadOnlyCollection<string> Clues      => clues;       // 설득 단서 ID
    public IReadOnlyCollection<string> PressClues => pressClues;  // 취재 단서 ID (v2)
    public IReadOnlyCollection<string> Awakened   => awakened;    // 깨운 주민 ID

    public bool HasEverCollectedPressClue(string id)
    {
        return collectedPressHistory.Contains(id);
    }

    /// <summary>설득 단서 획득. 처음 얻었을 때만 ClueCollected 발생.</summary>
    public void AddClue(string id)
    {
        if (DayRetryInProgress) return;
        if (clues.Add(id)) GameEvents.RaiseClueCollected(id);
    }

    /// <summary>취재 단서 획득 (v2). 계약상 이벤트 없음.</summary>
    public void AddPressClue(string id)
    {
        if (DayRetryInProgress) return;
        pressClues.Add(id);
        collectedPressHistory.Add(id);
    }

    /// <summary>소지품 검사에서 압수 (v2).</summary>
    public void RemovePressClue(string id) { if (!DayRetryInProgress) pressClues.Remove(id); }

    /// <summary>주민 깨우기. 처음 깨웠을 때만 VillagerAwakened 발생.</summary>
    public void Awaken(string id)
    {
        if (DayRetryInProgress) return;
        if (awakened.Add(id)) GameEvents.RaiseVillagerAwakened(id);
    }

    // ── 플래그 (A가 켜고 끔) ───────────────────────────────
    public bool InDialogue;    // 대화 중. 대화 중이어도 의식은 들어옴
    private bool inputLocked;
    // 게임오버/일차 복귀 중에는 기존 대화·미니게임이 잠금을 해제해도 입력 금지.
    public bool InputLocked
    {
        // UI가 없는 상황에서도 100에 닿는 즉시 이동·대화·의식 입력을 차단한다.
        get => inputLocked || DayRetryInProgress || Suspicion >= MaxSuspicion;
        set => inputLocked = value;
    }

    public bool DayRetryInProgress { get; private set; }

    private sealed class DayStartSnapshot
    {
        public int Day, Suspicion;
        public float Seconds;
        public HashSet<string> Clues, PressClues, PressHistory, Awakened, TalkedNpcs;
        public bool HasLocation, TutorialDone;
        public string AreaName;
        public Vector3 AreaPosition, PlayerPosition;
    }

    private DayStartSnapshot dayStart;
    public bool DayStartTutorialCompleted => dayStart != null && dayStart.TutorialDone;

    private void SaveDayStart()
    {
        dayStart = new DayStartSnapshot
        {
            Day = Day,
            Seconds = TimeLeft,
            Suspicion = Suspicion,
            Clues = new HashSet<string>(clues),
            PressClues = new HashSet<string>(pressClues),
            PressHistory = new HashSet<string>(collectedPressHistory),
            Awakened = new HashSet<string>(awakened),
            TalkedNpcs = new HashSet<string>(talkedNpcs)
        };
    }

    // 1일차는 오프닝/안내 종료 직후, 2·3일차는 다음 날 이동 직후 저장한다.
    public void CaptureDayStartLocation()
    {
        if (DayRetryInProgress || dayStart == null || dayStart.Day != Day || dayStart.HasLocation) return;
        var map = MapTransitionManager.I;
        var player = FindObjectOfType<PlayerController>();
        if (map == null || map.CurrentArea == null || player == null || map.IsTransitioning) return;

        dayStart.AreaName = map.CurrentArea.name;
        dayStart.AreaPosition = map.CurrentArea.transform.position;
        dayStart.PlayerPosition = player.transform.position;
        dayStart.TutorialDone = RitualManager.I != null && RitualManager.I.TutorialCompleted;
        dayStart.HasLocation = true;
    }

    public void BeginDayRetry()
    {
        DayRetryInProgress = true;
    }

    public bool RestoreDayStart()
    {
        if (dayStart == null || dayStart.Day != Day) return false;

        Day = dayStart.Day;
        TimeLeft = dayStart.Seconds;
        Suspicion = dayStart.Suspicion;
        caughtNotified = false;
        nextCaughtCheck = 0f;
        ChiefAway = false;
        RitualMissedToday = false;
        clues.Clear(); clues.UnionWith(dayStart.Clues);
        pressClues.Clear(); pressClues.UnionWith(dayStart.PressClues);
        collectedPressHistory.Clear(); collectedPressHistory.UnionWith(dayStart.PressHistory);
        awakened.Clear(); awakened.UnionWith(dayStart.Awakened);
        talkedNpcs.Clear(); talkedNpcs.UnionWith(dayStart.TalkedNpcs);
        InDialogue = false;
        inputLocked = false;
        GameEvents.RaiseSuspicionChanged(Suspicion);
        return true;
    }

    // 새 Village의 Awake 이후, 탐색 타이머가 시작되기 전에 실제 맵과 좌표 복구.
    public void RestoreDayStartLocation()
    {
        if (!DayRetryInProgress || dayStart == null || !dayStart.HasLocation) return;
        var map = MapTransitionManager.I;
        var player = FindObjectOfType<PlayerController>();
        if (map == null || player == null ||
            !map.RestoreDayStart(player, dayStart.AreaName, dayStart.AreaPosition, dayStart.PlayerPosition))
            Debug.LogWarning("[DayRetry] 시작 위치 복원 실패. Village 기본 스폰으로 시작합니다.");
    }

    public void EndDayRetry()
    {
        InDialogue = false;
        inputLocked = false;
        DayRetryInProgress = false;
    }

    // ── v3: 날짜 / 시간 / 이장님 ───────────────────────────
    public int   Day       { get; private set; }  // 1~3
    public float TimeLeft  { get; private set; }  // 오늘 남은 탐색 시간(초)
    public bool  ChiefAway { get; private set; }  // 이장님 자리 비움 여부

    /// <summary>[계약 외 추가] 새 하루 시작. DayManager가 호출. DayStarted 발생.</summary>
    public void StartDay(int day, float exploreSeconds)
    {
        if (DayRetryInProgress) return;
        Day = day;
        TimeLeft = exploreSeconds;
        ChiefAway = false;
        RitualMissedToday = false;
        SaveDayStart();
        GameEvents.RaiseDayStarted(day);
    }

    /// <summary>남은 시간 깎기. 매 프레임 진행(DayManager)과 이장님 대화 페널티(A) 둘 다 이걸로.</summary>
    public void ConsumeTime(float sec)
    {
        if (!DayRetryInProgress) TimeLeft = Mathf.Max(0f, TimeLeft - sec);
    }

    /// <summary>이장님 대화 한 묶음 종료 시 실제로 차감된 시간만 안내한다.</summary>
    public void DelayForChiefTalk(float seconds)
    {
        float before = TimeLeft;
        ConsumeTime(seconds);
        float elapsed = before - TimeLeft;
        if (elapsed > 0f)
            GameEvents.RaiseStatusNotice($"시간 -{Mathf.Max(1, Mathf.CeilToInt(elapsed - 0.001f))}초",
                "이장님과 대화로 시간이 지체됨", true);
    }

    /// <summary>[계약 외 추가] 이장님 자리 비움 켜고 끄기. DayManager(이장님 스케줄)가 호출.</summary>
    public void SetChiefAway(bool away) { if (!DayRetryInProgress) ChiefAway = away; }

    // ── 새 게임 ────────────────────────────────────────────
    /// <summary>[계약 외 추가] 타이틀에서 새로 시작할 때 전부 초기화.</summary>
    public void ResetForNewGame()
    {
        // 타이틀 재진입은 Play 세션을 다시 시작하지 않으므로 정적 연출 상태도 명시적으로 초기화.
        Time.timeScale = 1f;
        IntroCutscene.ResetForNewGame();
        EndingRouter.ResetForNewGame();
        DayRetryInProgress = false;
        dayStart = null;
        Suspicion = 0;
        caughtNotified = false;
        nextCaughtCheck = 0f;
        clues.Clear(); 
        collectedPressHistory.Clear();
        pressClues.Clear(); 
        awakened.Clear();
        InDialogue = false;
        talkedNpcs.Clear();
        InputLocked = false;
        Day = 0; 
        TimeLeft = 0f; 
        ChiefAway = false;
        RitualMissedToday = false;
        // 기존 씬의 HUD 알림에서 예외가 나도 이미 초기화된 상태로 새 씬에 진입한다.
        try { GameEvents.RaiseSuspicionChanged(Suspicion); }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[GameState] 새 게임 초기화 후 HUD 알림 실패: " + ex);
        }
    }

    // ── v4: 오늘의 울림 리뷰 ───────────────────────────────
    /// <summary>v4: 오늘 의식을 한 번이라도 놓쳤는지. 마무리 회의 울림 리뷰(good/bad) 판정용. A가 읽음.</summary>
    public bool RitualMissedToday { get; private set; }

    /// <summary>v4: 의식 실패 시 RitualManager가 호출. 튜토리얼 의식은 호출하지 않음.</summary>
    public void MarkRitualMissed() { if (!DayRetryInProgress) RitualMissedToday = true; }

    private readonly HashSet<string> talkedNpcs = new HashSet<string>();

    public bool HasTalkedTo(string id)
    {
        return talkedNpcs.Contains(id);
    }

    public void MarkTalkedTo(string id)
    {
        if (!DayRetryInProgress) talkedNpcs.Add(id);
    }
}
