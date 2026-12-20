// 프리팹: Assets/_Project/Prefabs/Ritual/RitualManager.prefab → A가 Village 씬에 배치
// Hall 씬(회의)에는 같은 프리팹을 하나 더 두고 인스펙터에서 "회의 모드" 값으로 바꿔서 쓴다.

using System.Collections;
using UnityEngine;

/// <summary>
/// 박수 의식 진행과 판정.
/// 랜덤 간격으로 의식 시작 → 응답 창 안에 정답 방향 + Space → 짝·짝·짝 → 의심 증감.
/// </summary>
public class RitualManager : MonoBehaviour
{
    /// <summary>현재 씬의 RitualManager. 회의 진행(A)에서 TriggerRitual() 부를 때 사용.</summary>
    public static RitualManager I { get; private set; }

    /// <summary>짝 소리 타이밍 (0, 1, 2번째). AudioManager가 듣고 박수 소리 재생.</summary>
    public static event System.Action<int> Clapped;

    [Header("자동 의식 (탐색: 켬 / 회의: 끔)")]
    [SerializeField] 
    private bool autoSchedule = true;
    [SerializeField] 
    private Vector2 intervalRange = new Vector2(20f, 35f);
    [SerializeField] 
    private Vector2 demoIntervalRange = new Vector2(12f, 18f);
    [SerializeField] 
    private bool useDemoInterval = false;   // 시연 빌드용

    [Header("판정 (탐색 응답 3초 / 회의 삼박 6초)")]
    [SerializeField] 
    private float responseTime = 3f;
    [SerializeField] 
    private float clapInterval = 1f;        // 탐색 의식의 짝 사이 간격
    private const float MeetingClapIntervalMultiplier = 2f; // 회의 삼박은 2배 느리게
    [SerializeField] 
    private bool penalizeOffbeat = true;    // 의식 밖 Space +10 (회의 모드에선 끔: 소지품 검사가 Space 사용)

    [Header("의심 수치")]
    [SerializeField] 
    private int successDelta = -10;
    [SerializeField] 
    private int failDelta = 30;
    [SerializeField] 
    private int moveDelta = 20;
    [SerializeField] 
    private int offbeatDelta = 10;

    /// <summary>지금 의식 진행 중인지.</summary>
    public bool IsActive { get; private set; }

    // 오프닝 안내 중에는 자동 의식/엇박 페널티를 쉬고, 정 씨의 연습만 진행한다.
    public bool OpeningTutorialActive { get; private set; }
    private const float OpeningPracticeSeconds = 6f;

    public void SetOpeningTutorialMode(bool active)
    {
        OpeningTutorialActive = active;
        if (!active) ResetTimer();
    }

    /// <summary>기존 의식 이벤트와 판정을 사용하는 재시도 가능한 무벌점 연습.</summary>
    public bool TryTriggerOpeningTutorial(System.Action<bool> onEnded, out Dir direction)
    {
        direction = Dir.Up;
        if (!OpeningTutorialActive || IsActive || player == null || markers == null || markers.Length == 0 ||
            GameState.I == null || GameState.I.InputLocked || GameState.I.InDialogue ||
            (MapTransitionManager.I != null && MapTransitionManager.I.IsIndoors)) return false;
        var target = PickMarker(Landmark.ChiefHouse);
        if (target == null) return false;
        direction = SnapToDir(target.transform.position - player.transform.position);
        endedCallback = onEnded;
        StartCoroutine(RitualRoutine(target, true));
        return true;
    }

    private PlayerController player;
    private LandmarkMarker[] markers;
    private float timer;
    private bool tutorialDone;
    public bool TutorialCompleted => tutorialDone;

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
        // 씬 안에서 자동으로 찾음 → 인스펙터 연결 필요 없음 (A의 씬을 건드리지 않게)
        player = FindObjectOfType<PlayerController>();
        markers = FindObjectsOfType<LandmarkMarker>(true);

        if (player == null) Debug.LogWarning("[Ritual] PlayerController를 못 찾음");
        if (markers.Length == 0) Debug.LogWarning("[Ritual] LandmarkMarker가 씬에 없음");

        if (GameState.I != null && GameState.I.DayRetryInProgress)
            tutorialDone = GameState.I.DayStartTutorialCompleted;

        ResetTimer();
    }

    private void Update()
    {
        // 회의 중 Space는 소지품 검사와 명시적 의식만 읽는다.
        // 자동 마을 의식 및 엇박 페널티가 회의와 겹치지 않게 한다.
        if (IsActive || OpeningTutorialActive || GameState.I == null ||
            (DayMeetingController.I != null && DayMeetingController.I.IsRunning))
        {
            return;
        }

        bool locked = GameState.I.InputLocked;

        bool indoors = MapTransitionManager.I != null &&
                       MapTransitionManager.I.IsIndoors;

        // 디버그: 건물 외부에서만 의식 발생
        bool shift = Input.GetKey(KeyCode.LeftShift) ||
                     Input.GetKey(KeyCode.RightShift);

        if (!indoors && !locked &&
            shift && Input.GetKeyDown(KeyCode.Alpha1))
        {
            TriggerRitual();

            if (IsActive)
            {
                return;
            }
        }

        // 실내외 관계없이 의식 밖 박수 시 의심 증가
        if (penalizeOffbeat &&
            !locked &&
            Input.GetKeyDown(KeyCode.Space))
        {
            AudioManager.I?.Play(Sfx.ClapSingle);   // 엇박 박수도 소리는 남 (눈에 띄는 실수)
            if (player != null)
            {
                player.GetComponent<PlayerAnimation>()
                    ?.PlayClap();
            }

            GameState.I.AddSuspicion(offbeatDelta, "의식이 없을 때 박수를 침");
            // 의식 밖 박수도 의심을 올리는 실수이므로 근처 주민의 시선과 확대를 연출.
            ScreenFx.CrowdLookAtPlayer(player, nearbyOnly: true);

            Debug.Log($"[Ritual] 의식 밖 박수 +{offbeatDelta}");
        }

        // 건물 내부에서는 자동 의식 타이머만 정지
        if (indoors || !autoSchedule || locked)
        {
            return;
        }

        timer -= Time.deltaTime;

        if (timer <= 0f)
        {
            TriggerRitual();
        }
    }

    /// <summary>
    /// 의식을 지금 바로 시작. 회의 라운드 사이 의식, 삼박 마무리, 디버그 키에서 호출.
    /// forced를 주면 그 장소로, 안 주면 씬의 마커 중 랜덤.
    /// onEnded를 주면 의식이 끝날 때 성공 여부로 불러 줌 (의식을 못 시작해도 불러서 회의 진행이 멈추지 않게).
    /// </summary>
    public void TriggerRitual(Landmark? forced = null, System.Action<bool> onEnded = null)
    {
        if (OpeningTutorialActive || (MapTransitionManager.I != null && MapTransitionManager.I.IsIndoors))
        {
            onEnded?.Invoke(false);
            return;
        }

        if (IsActive || player == null || markers == null || markers.Length == 0 || GameState.I == null)
        {
            onEnded?.Invoke(false);
            return;
        }

        LandmarkMarker target = PickMarker(forced);
        if (target == null)
        {
            onEnded?.Invoke(false);
            return;
        }

        endedCallback = onEnded;
        StartCoroutine(RitualRoutine(target));
    }

    /// <summary>
    /// v4 삼박 마무리: 1·2일차 마무리 회의 끝 "이장님을 보고 박수". 의식 판정 그대로 (놓치면 의심 +30).
    /// Hall 씬 이장님 자리에 ChiefHouse 마커가 있어야 함.
    /// A 사용 예: RitualManager.I.TriggerClosingClap(ok => DialogueSystem.I.TryPlay("day_meeting_close_after", NextDay));
    /// </summary>
    public void TriggerClosingClap(System.Action<bool> onEnded)
    {
        Transform chief = DayMeetingController.I != null ? DayMeetingController.I.MeetingChief : null;
        if (chief == null && markers != null)
        {
            var marker = PickMarker(Landmark.ChiefHouse);
            if (marker != null && marker.gameObject.activeInHierarchy) chief = marker.transform;
        }
        TriggerClosingClap(chief, onEnded);
    }

    /// <summary>실내 회의의 실제 이장님을 보며 삼박. 기존 탐색 의식은 그대로 둔다.</summary>
    public void TriggerClosingClap(Transform chief, System.Action<bool> onEnded)
    {
        if (chief == null || player == null || GameState.I == null ||
            IsActive || OpeningTutorialActive || GameState.I.InputLocked || GameState.I.InDialogue)
        {
            Debug.LogWarning("[Ritual] 회의 삼박 의식을 시작할 수 없습니다.");
            // 회의 코루틴이 영원히 완료를 기다리지 않도록 실패도 전달.
            onEnded?.Invoke(false);
            return;
        }
        StartCoroutine(ClosingClapRoutine(chief, onEnded));
    }

    private IEnumerator ClosingClapRoutine(Transform chief, System.Action<bool> onEnded)
    {
        IsActive = true;
        var gs = GameState.I;
        Dir correct = SnapToDir(chief.position - player.transform.position);
        GameEvents.RaiseRitualStarted(Landmark.ChiefHouse);

        int presses = 0, nextClap = 0;
        bool wrongDirection = false, moved = false;
        float interval = Mathf.Max(0.1f, clapInterval) * MeetingClapIntervalMultiplier;
        float duration = interval * 3f;
        float elapsed = 0f;
        while (elapsed < duration && gs != null && player != null)
        {
            while (nextClap < 3 && elapsed >= nextClap * interval)
            {
                Clapped?.Invoke(nextClap);
                nextClap++;
            }
            if (Input.GetKeyDown(KeyCode.Space) && presses < 3)
            {
                player.GetComponent<PlayerAnimation>()?.PlayClap();
                AudioManager.I?.Play(Sfx.ClapSingle);
                presses++;
                if (player.Facing != correct) wrongDirection = true;
            }
            if (player.IsMoving) moved = true;
            yield return null;
            elapsed += Time.deltaTime;
        }

        bool success = gs != null && player != null && presses == 3 && !wrongDirection;
        if (gs != null)
        {
            string reason = success ? "삼박 성공" :
                wrongDirection && presses < 3 ? "삼박 방향 오류 및 횟수 부족" :
                wrongDirection ? "이장님이 아닌 방향으로 박수" : "삼박 횟수 부족";
            gs.AddSuspicion(success ? successDelta : failDelta, reason);
            if (moved) gs.AddSuspicion(moveDelta, "의식 중 이동함");
        }
        IsActive = false;
        GameEvents.RaiseRitualEnded(success);
        if (!success) ScreenFx.CrowdLookAtPlayer(player, clapPose: true);
        ResetTimer();
        onEnded?.Invoke(success);
    }

    private System.Action<bool> endedCallback;

    private IEnumerator RitualRoutine(LandmarkMarker target, bool guidedTutorial = false)
    {
        IsActive = true;

        // 첫 의식(1일차, 자동 의식)만 튜토리얼
        bool tutorial = guidedTutorial || (autoSchedule && !tutorialDone && GameState.I.Day <= 1);
        tutorialDone = true;

        Dir correct = SnapToDir(target.transform.position - player.transform.position);

        // BGM 정지·주민 시선·A의 대화창 멈춤은 전부 이 이벤트를 듣고 각자 처리
        GameEvents.RaiseRitualStarted(target.Landmark);

        bool judged = false;
        bool success = false;
        bool wrongDirection = false;
        bool moved = false;
        int nextClap = 0;
        float practiceWindow = guidedTutorial ? Mathf.Max(responseTime, OpeningPracticeSeconds) : responseTime;
        float normalDuration = clapInterval * 3f;
        float duration = guidedTutorial ? Mathf.Max(normalDuration, practiceWindow + 0.1f)
            : Mathf.Max(normalDuration, practiceWindow);
        float t = 0f;

        while (t < duration)
        {
            // 짝·짝·짝 (0 / 1 / 2초)
            if (nextClap < 3 && t >= nextClap * clapInterval)
            {
                Clapped?.Invoke(nextClap);
                nextClap++;
            }

            // 응답 시간 초과 → 실패 (Space보다 먼저 확인해야 늦은 박수가 성공으로 안 잡힘)
            if (!judged && t > practiceWindow)
            {
                judged = true;
                success = false;
            }

            // 첫 Space 한 번만 판정. 그 뒤 Space는 무시
            if (!judged && Input.GetKeyDown(KeyCode.Space))
            {
                player.GetComponent<PlayerAnimation>()?.PlayClap();
                AudioManager.I?.Play(Sfx.ClapSingle);   // 내 박수 소리

                judged = true;
                success = player.Facing == correct;
                wrongDirection = !success;
            }

            // 길게 눌러 실제로 움직였는지 (짧게 누르면 회전만 → A가 처리)
            if (player.IsMoving) moved = true;

            // 입력을 받으면 세 번의 박수 연출까지만 기다리고, 미입력은 6초까지 기다린다.
            if (guidedTutorial && judged && t >= normalDuration) break;

            yield return null;
            t += Time.deltaTime;
        }

        // 의심 반영 (RitualEnded보다 먼저 → 이벤트 받는 쪽이 갱신된 의심 값을 읽게)
        if (!tutorial)
        {
            if (success)
            {
                GameState.I.AddSuspicion(successDelta, "올바른 방향으로 박수 성공");
            }
            else
            {
                GameState.I.AddSuspicion(failDelta, wrongDirection ? "다른 방향으로 박수를 침" : "박수 타이밍을 놓침");
                GameState.I.MarkRitualMissed();
            }

            if (moved) GameState.I.AddSuspicion(moveDelta, "의식 중 이동함");
        }

        Debug.Log($"[Ritual] {target.Landmark} 정답 {correct} / 바라본 방향 {player.Facing} → " +
                  $"{(success ? "성공" : "실패")}{(moved ? " + 이동" : "")}{(tutorial ? " (튜토리얼)" : "")} " +
                  $"/ 의심 {GameState.I.Suspicion}");

        IsActive = false;
        GameEvents.RaiseRitualEnded(success);
        // 근처 주민의 기존 0.2~0.9초 순차 회전 + 2초 응시가 보이는 동안 확대.
        // 오프닝 무벌점 연습은 안내 흐름을 유지한다.
        if (!success && !guidedTutorial) ScreenFx.ZoomAtPlayerFor(player, 3.0f);

        // 부른 쪽에 결과 전달 (한 번만)
        var cb = endedCallback;
        endedCallback = null;
        cb?.Invoke(success);
        ResetTimer();
    }

    /// <summary>플레이어 → 장소 벡터를 4방향으로. 가로 거리가 세로보다 크면 좌우, 아니면 상하.</summary>
    private static Dir SnapToDir(Vector2 v)
    {
        if (Mathf.Abs(v.x) > Mathf.Abs(v.y))
            return v.x > 0f ? Dir.Right : Dir.Left;
        return v.y > 0f ? Dir.Up : Dir.Down;
    }

    private LandmarkMarker PickMarker(Landmark? forced)
    {
        if (forced == null) return markers[Random.Range(0, markers.Length)];

        foreach (var m in markers)
            if (m.Landmark == forced.Value) return m;

        Debug.LogWarning($"[Ritual] {forced.Value} 마커가 씬에 없음");
        return null;
    }

    private void ResetTimer()
    {
        Vector2 range = useDemoInterval ? demoIntervalRange : intervalRange;
        timer = Random.Range(range.x, range.y);
    }
}