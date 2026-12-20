using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

public class DayMeetingController : MonoBehaviour
{
    public static DayMeetingController I { get; private set; }

    public bool IsRunning { get; private set; }
    public Transform MeetingChief => meetingChief;

    [Header("회의 장소")]
    [SerializeField] private GameObject chiefHall;
    [SerializeField] private Transform meetingPlayerSpawn;
    [SerializeField] private Transform meetingExit;

    [Header("다음 날 이동")]
    [SerializeField] private GameObject outsideArea;
    [SerializeField] private Transform mainSpawn;

    [Header("회의 참석자")]
    [SerializeField] private GameObject meetingActors;
    [SerializeField] private Transform meetingChief;
    [SerializeField] private GameObject meetingVillager1;
    [SerializeField] private GameObject meetingVillager2;

    [Header("기존 마을 주민")]
    [SerializeField] private GameObject outsideVillager1;
    [SerializeField] private GameObject outsideVillager2;

    [Header("회의 설정")]
    [SerializeField] private int sacrificeThreshold = 70;
    [SerializeField] private float exitSpeed = 3f;

    [Header("소지품 검사 연동")]
    [SerializeField] private bool useBagCheck = true;
    [SerializeField] private UnityEvent startBagCheck;

    private PlayerController player;

    private bool bagCheckFinished;
    private bool moveSucceeded;
    private bool referencesReady;
    private bool autoInstalled;

    // 팀원이 배치한 MeetingActors 등의 기존 오브젝트를 사용한다.
    // 컴포넌트만 누락된 현재 Village에서도 별도 씬 수정 없이 회의를 시작할 수 있다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneLoader()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CheckInitialScene()
    {
        EnsureController(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureController(scene);

    private static void EnsureController(Scene scene)
    {
        if (!scene.IsValid() || scene.name != "Village" || scene != SceneManager.GetActiveScene()) return;
        if (I != null) return;
        GameObject hall = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<DayMeetingController>(true) != null) return;
            if (root.name == "ChiefHall") hall = root;
        }
        // 회의용 배치가 아직 없는 구버전 씬은 건드리지 않는다.
        if (hall == null || hall.transform.Find("MeetingActors") == null ||
            hall.transform.Find("MeetingPlayerSpawn") == null) return;
        var controller = new GameObject("[DayMeetingController]").AddComponent<DayMeetingController>();
        controller.autoInstalled = true;
    }

    private static GameObject FindChild(Transform parent, string childName)
    {
        if (parent == null) return null;
        foreach (var t in parent.GetComponentsInChildren<Transform>(true))
            if (t.name == childName) return t.gameObject;
        return null;
    }

    private bool ResolveReferences()
    {
        if (player == null) player = FindObjectOfType<PlayerController>();
        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            if (chiefHall == null && root.name == "ChiefHall") chiefHall = root;
            if (outsideArea == null && root.name == "Outside") outsideArea = root;
        }

        if (chiefHall != null)
        {
            if (meetingActors == null) meetingActors = FindChild(chiefHall.transform, "MeetingActors");
            if (meetingPlayerSpawn == null) meetingPlayerSpawn = chiefHall.transform.Find("MeetingPlayerSpawn");
            if (meetingExit == null) meetingExit = chiefHall.transform.Find("MeetingExit");
        }
        if (meetingActors != null)
        {
            if (meetingChief == null) meetingChief = meetingActors.transform.Find("Chief");
            if (meetingVillager1 == null) meetingVillager1 = FindChild(meetingActors.transform, "Villager1");
            if (meetingVillager2 == null) meetingVillager2 = FindChild(meetingActors.transform, "Villager2");
        }
        if (outsideArea != null)
        {
            if (mainSpawn == null) mainSpawn = outsideArea.transform.Find("SpawnPoints/Main");
            // 수동 연결이 있으면 그대로. 누락된 경우 원래 회의의 일반 주민 2명만 연결.
            if (outsideVillager1 == null) outsideVillager1 = FindChild(outsideArea.transform, "Villager_villager1");
            if (outsideVillager2 == null) outsideVillager2 = FindChild(outsideArea.transform, "Villager_villager2");
        }
        bool valid = player != null && chiefHall != null && outsideArea != null &&
            meetingPlayerSpawn != null && meetingExit != null && mainSpawn != null &&
            meetingActors != null && meetingChief != null && meetingVillager1 != null && meetingVillager2 != null;
        if (!valid)
            Debug.LogError("[Meeting] 기존 대청, 회의 배우/스폰/출구 또는 마을 스폰 연결 누락.", this);
        return valid;
    }

    private void Awake()
    {
        I = this;

        player = FindObjectOfType<PlayerController>();
    }

    private void Start()
    {
        referencesReady = ResolveReferences();
        if (meetingActors != null) meetingActors.SetActive(false);
        if (referencesReady && GameState.I != null) RefreshResidents(GameState.I.Day);
    }

    private void OnEnable()
    {
        GameEvents.DayEnded += OnDayEnded;
        GameEvents.DayStarted += RefreshResidents;
    }

    private void OnDisable()
    {
        GameEvents.DayEnded -= OnDayEnded;
        GameEvents.DayStarted -= RefreshResidents;
    }

    private void OnDestroy()
    {
        if (I == this)
        {
            I = null;
        }
    }

    // 하루 탐색 종료
    private void OnDayEnded(int day)
    {
        if (IsRunning || day < 1 || day > 3)
        {
            return;
        }

        if (!referencesReady) referencesReady = ResolveReferences();
        if (!referencesReady || GameState.I == null ||
            MapTransitionManager.I == null ||
            DialogueSystem.I == null ||
            DayManager.I == null ||
            RitualManager.I == null)
        {
            Debug.LogError("회의에 필요한 시스템이 없습니다.");
            return;
        }

        IsRunning = true;

        StartCoroutine(MeetingRoutine(day));
    }

    private IEnumerator MeetingRoutine(int day)
    {
        player.MovementLocked = true;

        try
        {
            // 기존 대화, 화면 전환, 의식 종료 대기
            while (GameState.I.InDialogue ||
                   GameState.I.InputLocked ||
                   MapTransitionManager.I.IsTransitioning ||
                   RitualManager.I.IsActive)
            {
                yield return null;
            }

            // 1. 회의 시작
            AudioManager.I?.Play(Sfx.Bell);

            DialogueLine[] opening =
                DialogueData.getLines(day == 3 ? "meeting_call" : "day_meeting_open");

            if (opening != null && opening.Length > 0)
            {
                yield return SayLines(
                    day == 3 ? opening : new DialogueLine[] { opening[0] }
                );
            }

            // 2. FadePanel을 이용하여 대청으로 이동
            yield return MoveArea(
                chiefHall,
                new Vector2(0f, 1.4f),
                meetingPlayerSpawn,
                () =>
                {
                    meetingVillager1.SetActive(day == 1);
                    meetingVillager2.SetActive(day <= 2);

                    meetingActors.SetActive(true);
                }
            );

            if (!moveSucceeded)
            {
                yield break;
            }

            AudioManager.I?.PlayBgm(Bgm.Meeting);

            // 회의 시작 나머지 대사
            if (day == 3)
            {
                yield return Say("hall_intro");
            }
            else if (opening != null)
            {
                DialogueLine[] remaining =
                    opening.Skip(1).ToArray();

                // FadePanel과 기존 대사 암전 효과의 중복 방지
                foreach (DialogueLine line in remaining)
                {
                    if (line.fx != null)
                    {
                        line.fx = line.fx.Where(fx =>
                            fx != "fadeout" &&
                            fx != "fadein"
                        ).ToArray();
                    }
                }

                yield return SayLines(remaining);
            }

            // 3. 오늘의 울림 리뷰
            string reviewKey =
                GameState.I.RitualMissedToday
                ? "day_review_bad"
                : "day_review_good";

            if (day < 3) yield return Say(reviewKey);

            // 4. 소지품 검사: 자동 연결된 회의도 반드시 검사 단계로 들어간다.
            // 기존 UnityEvent 대신 원본 검사 컨트롤러의 완료 콜백으로 연동한다.
            if (day == 3 || useBagCheck || autoInstalled)
            {
                var bag = MeetingBagCheckReference.EnsureAvailable();
                bagCheckFinished = false;
                if (bag != null)
                {
                    while (bag != null && bag.isActiveAndEnabled && bag.IsRunning) yield return null;
                    if (bag != null && bag.isActiveAndEnabled)
                    {
                        bag.Run(CompleteBagCheck);
                        // 미니게임/결과 대사가 모두 종료된 후에만 취업 성공 발표로 진행.
                        while (bag != null && bag.isActiveAndEnabled && bag.IsRunning) yield return null;
                        if (!bagCheckFinished)
                            Debug.LogWarning("[Meeting] 소지품 검사 종료 콜백이 누락되었습니다.");
                    }
                }
                else if (startBagCheck != null && startBagCheck.GetPersistentEventCount() > 0)
                {
                    // 과거 수동 연결은 참조를 불러오지 못했을 때만 호환 경로로 사용.
                    startBagCheck.Invoke();
                    var manual = BagCheckController.I;
                    while (!bagCheckFinished && manual != null && manual.IsRunning) yield return null;
                }
                else
                {
                    Debug.LogError("[Meeting] 소지품 검사 시작 실패. 회의가 멈추지 않도록 다음 단계로 진행합니다.");
                }
            }

            while (GameState.I.InputLocked ||
                   GameState.I.InDialogue)
            {
                yield return null;
            }

            // 3일차는 탐색 종료 → 소지품 검사 → 토론 → 마지막 박수.
            // 회의 상태와 배우들을 마지막 박수가 끝날 때까지 유지한다.
            if (day == 3)
            {
                var debate = new MeetingDebate(meetingChief);
                yield return debate.Run();
                // 100 게임오버가 발생했다면 마지막 박수/엔딩으로 진행하지 않는다.
                if (!debate.Completed || GameState.I.DayRetryInProgress ||
                    GameState.I.Suspicion >= GameState.MaxSuspicion) yield break;

                FinalClapController.StartFinal();
                while (FinalClapController.I != null && FinalClapController.I.IsRunning)
                    yield return null;
                yield break;
            }

            // 5. 제물 지목
            if (day < 3 && GameState.I.Suspicion >= sacrificeThreshold)
            {
                yield return Say(
                    "day_meeting_sacrifice_player"
                );

                yield return EndingRouter.GoSacrificeFromVillage();

                yield break;
            }

            string sacrificeKey =
                day == 1
                ? "day1_sacrifice"
                : "day2_sacrifice";

            yield return Say(sacrificeKey);

            // 지목된 일반 주민 퇴장
            yield return RemoveVillager(day);

            // 6. 회의 마무리 삼박 의식
            yield return Say("day_meeting_close");

            bool clapFinished = false;

            RitualManager.I.TriggerClosingClap(
                meetingChief,
                success =>
                {
                    clapFinished = true;
                }
            );

            while (!clapFinished)
            {
                yield return null;
            }

            yield return Say("day_meeting_close_after");

            // 7. FadePanel을 이용하여 Main으로 자동 이동
            yield return MoveArea(
                outsideArea,
                new Vector2(0.89f, 6.77f),
                mainSpawn,
                () =>
                {
                    meetingActors.SetActive(false);
                }
            );

            if (!moveSucceeded)
            {
                yield break;
            }

            AudioManager.I?.PlayBgm(Bgm.Village);
            AudioManager.I?.Play(Sfx.Morning);

            // 8. 다음 날 아침 대사 및 날짜 변경
            string morningKey =
                day == 1
                ? "day2_morning"
                : "day3_morning";

            DialogueSystem ds = DialogueSystem.I;

            // 먼저 대화를 시작해 탐색 시간 흐름을 막음
            bool morningPlaying = ds.TryPlay(morningKey);

            if (!DayManager.I.BeginNextDay())
            {
                Debug.LogError("다음 날 시작 실패");
            }

            if (morningPlaying)
            {
                while (ds.IsPlaying)
                {
                    yield return null;
                }
            }
        }
        finally
        {
            // 게임오버 화면이 페이드되는 동안 대청의 배우들이 먼저 사라지지 않게 유지.
            bool caught = GameState.I != null && (GameState.I.DayRetryInProgress ||
                GameState.I.Suspicion >= GameState.MaxSuspicion);
            if (meetingActors != null && !caught)
            {
                meetingActors.SetActive(false);
            }

            if (player != null)
            {
                player.MovementLocked = false;
            }

            IsRunning = false;
        }
    }

    // 소지품 검사 종료 시 다른 담당자가 호출
    public void CompleteBagCheck()
    {
        bagCheckFinished = true;
    }

    // 대사 출력
    private IEnumerator Say(string key)
    {
        return SayLines(DialogueData.getLines(key));
    }

    private IEnumerator SayLines(DialogueLine[] lines)
    {
        DialogueSystem ds = DialogueSystem.I;

        if (ds == null || lines == null || lines.Length == 0)
        {
            yield break;
        }

        while (ds.IsPlaying || GameState.I.InputLocked)
        {
            yield return null;
        }

        if (!ds.PlayLines(lines))
        {
            Debug.LogWarning("회의 대사를 시작하지 못했습니다.");

            yield break;
        }

        while (ds.IsPlaying)
        {
            yield return null;
        }
    }

    // 기존 MapTransitionManager 호출
    private IEnumerator MoveArea(
        GameObject area,
        Vector2 position,
        Transform spawn,
        Action onBlack)
    {
        MapTransitionManager map = MapTransitionManager.I;

        moveSucceeded = false;

        if (map == null || !map.TryMoveTo(
            player,
            area,
            position,
            spawn,
            true,
            onBlack
        ))
        {
            Debug.LogError("회의 장소 이동 실패");

            yield break;
        }

        while (map.IsTransitioning)
        {
            yield return null;
        }

        moveSucceeded = map.CurrentArea == area;
    }

    // 일반 주민 퇴장
    private IEnumerator RemoveVillager(int day)
    {
        GameObject victim =
            day == 1
            ? meetingVillager1
            : meetingVillager2;

        GameObject outsideVictim =
            day == 1
            ? outsideVillager1
            : outsideVillager2;

        if (victim != null)
        {
            // 별도의 이동 스크립트 없이
            // 퇴장 위치까지 스프라이트 이동
            while (Vector3.Distance(
                victim.transform.position,
                meetingExit.position) > 0.05f)
            {
                victim.transform.position =
                    Vector3.MoveTowards(
                        victim.transform.position,
                        meetingExit.position,
                        Mathf.Max(0.01f, exitSpeed)
                        * Time.unscaledDeltaTime
                    );

                yield return null;
            }

            victim.SetActive(false);
        }

        // 다음 날 마을에서도 사라지게 처리
        if (outsideVictim != null)
        {
            outsideVictim.SetActive(false);
        }
    }

    private void RefreshResidents(int day)
    {
        if (outsideVillager1 != null)
        {
            outsideVillager1.SetActive(day <= 1);
        }

        if (outsideVillager2 != null)
        {
            outsideVillager2.SetActive(day <= 2);
        }
    }
}