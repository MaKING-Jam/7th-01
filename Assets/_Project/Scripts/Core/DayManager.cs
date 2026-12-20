// 프리팹: Prefabs/DayManager.prefab → Village 씬에 하나 (A가 배치). Hall 씬에는 두지 않는다.

using System;
using UnityEngine;

/// <summary>
/// 하루 탐색 시간 관리 (1~3일차).
/// Village 씬이 열릴 때 하루를 시작하고, 남은 시간이 0이 되면 DayEnded를 쏜다.
/// 회의(Hall)로 넘어가는 건 DayEnded를 받은 A의 회의 쪽에서 처리.
/// </summary>
public class DayManager : MonoBehaviour
{
    /// <summary>현재 씬의 DayManager. HUD가 하루 길이를 읽을 때 사용.</summary>
    public static DayManager I { get; private set; }

    /// <summary>이장님 부재 시간 시작(true) / 끝(false). A가 듣고 chief_away / chief_return 대사 재생.</summary>
    public static event Action<bool> ChiefAwayChanged;

    [Header("하루")]
    [SerializeField]
    private int lastDay = 3;
    [SerializeField]
    private float daySeconds = 180f;

    [Header("이장님 부재 (2순위, 남은 시간 기준)")]
    [SerializeField]
    private bool useChiefAway = true;
    [SerializeField]
    private float chiefAwayFrom = 120f;   // 남은 시간이 120초가 되면 자리 비움
    [SerializeField]
    private float chiefAwayUntil = 60f;   // 남은 시간이 60초가 되면 복귀 → 하루 한가운데 60초

    /// <summary>하루 탐색 시간(초). 시계 HUD의 분모.</summary>
    public float DaySeconds => daySeconds;

    private bool dayEnded;
    private float chiefDepartureNotBefore;

    // 집에서 플레이어를 내보내는 연출과 이장님 정기 외출을 구분한다.
    public void DeferChiefDeparture(float seconds)
    {
        chiefDepartureNotBefore = Mathf.Max(chiefDepartureNotBefore, Time.unscaledTime + Mathf.Max(0f, seconds));
    }

    private void Awake()
    {
        I = this;
    }

    private void OnDestroy()
    {
        if (I == this) I = null;
    }

    private void Start()
    {
        // Village 씬 들어올 때 마을 BGM 시작 (씬 파일 말고 여기서 틂)
        AudioManager.I?.PlayBgm(Bgm.Village);

        var gs = GameState.I;
        if (gs == null) return;

        // 재시도는 DayStarted를 다시 발행하지 않는다. 저장된 동일 일차의 시작 상태를 사용.
        if (gs.DayRetryInProgress)
        {
            dayEnded = false;
            return;
        }

        // 새 게임이면 1일차, 회의 끝나고 돌아온 거면(시간 0) 다음 날
        // → Hall 쪽에서 "다음 날 시작해 줘"를 따로 부를 필요 없음
        if (gs.Day == 0)
            gs.StartDay(1, daySeconds);
        else if (gs.TimeLeft <= 0f && gs.Day < lastDay)
            gs.StartDay(gs.Day + 1, daySeconds);
        // 그 외(같은 날 씬을 다시 연 경우)는 남은 시간 그대로 이어서

        dayEnded = gs.TimeLeft <= 0f;
    }

    private void Update()
    {
        var gs = GameState.I;
        if (gs == null || gs.DayRetryInProgress) return;

        // 디버그: Shift+5 → 남은 시간 5초로 (하루 끝 → 회의 테스트용)
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        
        if (shift && Input.GetKeyDown(KeyCode.Alpha5) && GameState.I.TimeLeft > 5f)
            GameState.I.ConsumeTime(GameState.I.TimeLeft - 5f);

        if (dayEnded) return;

        // 대화 중·컷신·게임오버 화면에서는 시간 정지 (기획: 대화 중 정지)
        // 의식 중에는 계속 흐름 (사용자 결정) → RitualManager.IsActive는 안 봄
        // 오프닝의 정 씨 안내/연습 동안만 탐색 시간을 소비하지 않는다.
        bool openingTutorial = RitualManager.I != null && RitualManager.I.OpeningTutorialActive;
        if (!gs.InDialogue && !gs.InputLocked && !openingTutorial)
        {
            gs.CaptureDayStartLocation();
            gs.ConsumeTime(Time.deltaTime);
        }

        UpdateChiefAway(gs);

        // 이장님 대화 페널티(A의 ConsumeTime)로 0이 될 수도 있어서 정지 여부와 상관없이 검사
        if (gs.TimeLeft <= 0f)
        {
            dayEnded = true;
            if (gs.ChiefAway) SetChiefAway(gs, false);   // 다음 날로 넘어가지 않게 정리
            GameEvents.RaiseDayEnded(gs.Day);
            Debug.Log($"[Day] {gs.Day}일차 탐색 끝");
        }
    }

    /// <summary>남은 시간이 부재 구간 안이면 자리 비움, 밖이면 복귀.</summary>
    private void UpdateChiefAway(GameState gs)
    {
        if (!useChiefAway) return;

        bool shouldBeAway = gs.TimeLeft <= chiefAwayFrom && gs.TimeLeft > chiefAwayUntil;
        // 대화의 시간 차감으로 120초를 넘겨도 대화/맵 전환 도중 부재를 시작하지 않는다.
        // 이미 부재 중인 경우 60초 복귀 판정은 이전과 동일하다.
        if (shouldBeAway && !gs.ChiefAway &&
            (gs.InDialogue || gs.InputLocked || Time.unscaledTime < chiefDepartureNotBefore)) return;
        if (shouldBeAway != gs.ChiefAway) SetChiefAway(gs, shouldBeAway);
    }

    private void SetChiefAway(GameState gs, bool away)
    {
        gs.SetChiefAway(away);
        ChiefAwayChanged?.Invoke(away);
        Debug.Log(away ? "[Day] 이장님 자리 비움" : "[Day] 이장님 복귀");
    }

    public bool BeginNextDay()
    {
        GameState gs = GameState.I;

        if (gs == null || gs.DayRetryInProgress || !dayEnded || gs.Day >= lastDay)
        {
            return false;
        }

        dayEnded = false;

        gs.StartDay(gs.Day + 1, daySeconds);
        gs.CaptureDayStartLocation();

        return true;
    }
}
