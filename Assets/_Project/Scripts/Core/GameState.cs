// 게임 진행 상태 저장소. 씬이 바뀌어도 유지된다 (DontDestroyOnLoad).
// 씬에 직접 넣지 않아도 게임 시작 시 자동으로 하나 생성된다.
//
// 읽기:  int s = GameState.I.Suspicion;   bool has = GameState.I.Clues.Contains("diary");
// 쓰기:  GameState.I.AddSuspicion(30);     GameState.I.AddClue("diary");
// 값은 밖에서 직접 대입 못 함(private set). 반드시 메서드로 바꿔야 이벤트가 같이 나간다.

using System.Collections.Generic;
using UnityEngine;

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

    void Awake()
    {
        if (I != null && I != this) 
        { Destroy(gameObject); return; }  // 혹시 두 개 생기면 나중 것 삭제
        I = this;
        DontDestroyOnLoad(gameObject);
    }

    // ── 의심 ───────────────────────────────────────────────
    public int Suspicion { get; private set; }   // 0~100

    /// <summary>의심 증감. 0~100으로 자르고 SuspicionChanged 발생. 100에 처음 닿으면 Caught 발생.</summary>
    public void AddSuspicion(int v)
    {
        int before = Suspicion;
        Suspicion = Mathf.Clamp(Suspicion + v, 0, MaxSuspicion);

        if (Suspicion == before) return;                         // 안 바뀌었으면 조용히
        GameEvents.RaiseSuspicionChanged(Suspicion);
        
        if (Suspicion >= MaxSuspicion && before < MaxSuspicion)  // 100에 '처음' 닿았을 때만
            GameEvents.RaiseCaught();
    }

    /// <summary>의심 값 직접 지정 (체크포인트 복귀·디버그용). SuspicionChanged만 발생, Caught는 안 냄.</summary>
    public void SetSuspicion(int v)
    {
        Suspicion = Mathf.Clamp(v, 0, MaxSuspicion);
        GameEvents.RaiseSuspicionChanged(Suspicion);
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
        if (clues.Add(id)) GameEvents.RaiseClueCollected(id);
    }

    /// <summary>취재 단서 획득 (v2). 계약상 이벤트 없음.</summary>
    public void AddPressClue(string id)
    {
        pressClues.Add(id);
        collectedPressHistory.Add(id);
    }

    /// <summary>소지품 검사에서 압수 (v2).</summary>
    public void RemovePressClue(string id) => pressClues.Remove(id);

    /// <summary>주민 깨우기. 처음 깨웠을 때만 VillagerAwakened 발생.</summary>
    public void Awaken(string id)
    {
        if (awakened.Add(id)) GameEvents.RaiseVillagerAwakened(id);
    }

    // ── 플래그 (A가 켜고 끔) ───────────────────────────────
    public bool InDialogue;    // 대화 중. 대화 중이어도 의식은 들어옴
    public bool InputLocked;   // 컷신 등 전체 입력 잠금

    // ── v3: 날짜 / 시간 / 이장님 ───────────────────────────
    public int   Day       { get; private set; }  // 1~3
    public float TimeLeft  { get; private set; }  // 오늘 남은 탐색 시간(초)
    public bool  ChiefAway { get; private set; }  // 이장님 자리 비움 여부

    /// <summary>[계약 외 추가] 새 하루 시작. DayManager가 호출. DayStarted 발생.</summary>
    public void StartDay(int day, float exploreSeconds)
    {
        Day = day;
        TimeLeft = exploreSeconds;
        ChiefAway = false;
        RitualMissedToday = false;
        GameEvents.RaiseDayStarted(day);
    }

    /// <summary>남은 시간 깎기. 매 프레임 진행(DayManager)과 이장님 대화 페널티(A) 둘 다 이걸로.</summary>
    public void ConsumeTime(float sec)
    {
        TimeLeft = Mathf.Max(0f, TimeLeft - sec);
    }

    /// <summary>[계약 외 추가] 이장님 자리 비움 켜고 끄기. DayManager(이장님 스케줄)가 호출.</summary>
    public void SetChiefAway(bool away) => ChiefAway = away;

    // ── 새 게임 ────────────────────────────────────────────
    /// <summary>[계약 외 추가] 타이틀에서 새로 시작할 때 전부 초기화.</summary>
    public void ResetForNewGame()
    {
        Suspicion = 0;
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
        GameEvents.RaiseSuspicionChanged(Suspicion);
    }

    // ── v4: 오늘의 울림 리뷰 ───────────────────────────────
    /// <summary>v4: 오늘 의식을 한 번이라도 놓쳤는지. 마무리 회의 울림 리뷰(good/bad) 판정용. A가 읽음.</summary>
    public bool RitualMissedToday { get; private set; }

    /// <summary>v4: 의식 실패 시 RitualManager가 호출. 튜토리얼 의식은 호출하지 않음.</summary>
    public void MarkRitualMissed() => RitualMissedToday = true;

    private readonly HashSet<string> talkedNpcs = new HashSet<string>();

    public bool HasTalkedTo(string id)
    {
        return talkedNpcs.Contains(id);
    }

    public void MarkTalkedTo(string id)
    {
        talkedNpcs.Add(id);
    }
}
