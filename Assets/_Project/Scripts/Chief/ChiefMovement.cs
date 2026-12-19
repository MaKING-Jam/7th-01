using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Village에서만 쓰는 이장님 이동 프리팹.
/// DayManager가 ChiefAway를 관리하고, 이 컴포넌트는 그 상태를 읽기만 한다.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(SpriteRenderer))]
public sealed class ChiefMovement : MonoBehaviour
{
    private enum Phase { Home, GoingOut, Plaza, Returning }
    private const string PrefabPath = "Chief/Chief";
    private const float ArrivalEpsilon = 0.001f;
    private const int HouseTalkGroups = 3;
    private const float HouseTalkPenaltySeconds = 15f;
    private const float PostEjectionStaySeconds = 3f;

    [Header("맵 루트 기준 월드 단위 오프셋 (맵 이동과 함께 보정)")]
    [SerializeField] private Vector2 homeOffset = new Vector2(0f, 2f);
    [SerializeField] private Vector2[] outsideOffsets =
    {
        new Vector2(-1.9f, 6.5f),
        new Vector2(-1.9f, 2.5f),
        new Vector2(-1.9f, -0.8f),
        new Vector2(-1.9f, -3.3f)
    };

    [Header("이동")]
    [SerializeField, Min(0.01f)] private float pixelsPerSecond = 30f;
    [SerializeField, Min(1f)] private float pixelsPerUnit = 16f;
    [SerializeField] private LayerMask blockingLayers = ~0;
    [SerializeField, Min(0f)] private float collisionSkin = 0.02f;

    [Header("걷기: 정지 / 발1 / 발2")]
    [SerializeField] private Sprite[] downFrames = new Sprite[3];
    [SerializeField] private Sprite[] upFrames = new Sprite[3];
    [SerializeField] private Sprite[] leftFrames = new Sprite[3];
    [SerializeField] private Sprite[] rightFrames = new Sprite[3];
    [SerializeField, Min(0.1f)] private float walkFPS = 8f;

    [Header("박수: 각 방향 2프레임")]
    [SerializeField] private Sprite[] downClapFrames = new Sprite[2];
    [SerializeField] private Sprite[] upClapFrames = new Sprite[2];
    [SerializeField] private Sprite[] leftClapFrames = new Sprite[2];
    [SerializeField] private Sprite[] rightClapFrames = new Sprite[2];
    [SerializeField, Min(0.01f)] private float clapFrameTime = 0.12f;

    private GameObject outsideArea;
    private GameObject homeArea;
    private Rigidbody2D body;
    private BoxCollider2D solidCollider;
    private SpriteRenderer spriteRenderer;
    private readonly RaycastHit2D[] hits = new RaycastHit2D[32];
    private readonly Collider2D[] overlaps = new Collider2D[16];
    private static readonly int[] WalkOrder = { 1, 0, 2, 0 };

    private Phase phase;
    private Dir facing = Dir.Down;
    private Vector2 lastMapOrigin;
    private int targetIndex;
    private int observedDay = -1;
    private bool ready;
    private bool walking;
    private bool ritualActive;
    private bool clapping;
    private float walkTime;
    private float clapTime;

    // 한 번의 동시 재실(플레이어가 집 안 + 이장님이 실제로 집에 있음)마다
    // 기존 chief_talk의 세 그룹을 순서대로 재생하고 각 그룹 종료 시 시간을 차감.
    private int houseTalkCompleted;
    private bool houseTalkPlaying;
    private int houseEncounterVersion;
    private bool houseEjectPending;
    private float holdHomeUntil;
    private MapTransitionPoint homeExit;
    private PlayerController player;

    // 씬 파일을 수정하지 않고 Village가 로드될 때 프리팹을 생성한다.
    // 이미 올바르게 설정된 수동 배치가 있으면 중복 생성하지 않는다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneLoader()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Village" || scene != SceneManager.GetActiveScene()) return;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (ChiefMovement existing in root.GetComponentsInChildren<ChiefMovement>(true))
            {
                if (existing.ready && existing.isActiveAndEnabled) return;
            }
        }

        GameObject prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[Chief] Resources/Chief/Chief.prefab을 찾지 못했습니다.");
            return;
        }

        // 기존 게임은 Single 씬 로드 방식이다.
        GameObject instance = Instantiate(prefab);
        instance.name = "Chief";
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        solidCollider = GetComponent<BoxCollider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.gravityScale = 0f;
        body.constraints = RigidbodyConstraints2D.FreezeRotation;
        solidCollider.isTrigger = false;
        SetVisible(false);

        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            if (root.name == "Outside") outsideArea = root;
            else if (root.name == "ChiefHall") homeArea = root;
        }

        if (outsideArea == null || homeArea == null ||
            transform.parent != null || outsideOffsets == null || outsideOffsets.Length < 2 ||
            !HasFrames(downFrames, 3) || !HasFrames(upFrames, 3) ||
            !HasFrames(leftFrames, 3) || !HasFrames(rightFrames, 3))
        {
            // 구버전 스크립트로 만든 빈 오브젝트는 자동 프리팹 생성에 방해되지 않게 비활성화.
            Debug.LogWarning("[Chief] 씬 루트/스프라이트 설정이 없는 이장님을 비활성화했습니다. 자동 프리팹을 사용하세요.", this);
            enabled = false;
            return;
        }

        // 대청의 기존 출입문 설정을 가져온다. 방이 비활성화되어 있어도 검색 가능.
        foreach (var door in homeArea.GetComponentsInChildren<MapTransitionPoint>(true))
        {
            if (door.name == "To_ChiefHouseOut" && door.DestinationArea == outsideArea && door.HasSpawnPoint)
            {
                homeExit = door;
                break;
            }
        }

        // 기존 원본은 발 중앙 피벗. 실제 임포트된 pivot 값에 맞춰 발 충돌체를 보정한다.
        float feetY = -downFrames[0].pivot.y / downFrames[0].pixelsPerUnit;
        solidCollider.offset = new Vector2(0f, feetY + 0.2f);
        ready = true;
        SetHome();
        SetFrame(downFrames, 0);
    }

    private void OnEnable()
    {
        if (!ready) return;
        GameEvents.RitualStarted += OnRitualStarted;
        GameEvents.RitualEnded += OnRitualEnded;
        GameEvents.DayEnded += OnDayEnded;
        RitualManager.Clapped += OnClapped;
        ritualActive = RitualManager.I != null && RitualManager.I.IsActive;
    }

    private void OnDisable()
    {
        GameEvents.RitualStarted -= OnRitualStarted;
        GameEvents.RitualEnded -= OnRitualEnded;
        GameEvents.DayEnded -= OnDayEnded;
        RitualManager.Clapped -= OnClapped;
        ResetHouseEncounter();
        walking = false;
        clapping = false;
        if (spriteRenderer != null) spriteRenderer.enabled = false;
        if (solidCollider != null) solidCollider.enabled = false;
    }

    private void FixedUpdate()
    {
        if (!ready) return;
        GameState gs = GameState.I;
        if (gs == null || gs.Day <= 0 || gs.TimeLeft <= 0f)
        {
            SetVisible(false);
            walking = false;
            return;
        }

        if (observedDay != gs.Day)
        {
            observedDay = gs.Day;
            ResetHouseEncounter();
            holdHomeUntil = 0f;
            SetHome();
        }

        // MapTransitionManager는 맵 전체의 위치를 바꾼다.
        // 현재 이장님 위치를 맵의 이동량만큼 옮긴 후 기존 경로를 계속 따라간다.
        RebaseToMap();
        RefreshVisibility();
        walking = false;

        if (ritualActive || gs.InDialogue || gs.InputLocked) return;

        // 마지막 대사 뒤 플레이어가 나가는 것이 우선. 정기 외출은 잠시 뒤 재개.
        if (phase != Phase.Home || (!houseEjectPending && Time.unscaledTime >= holdHomeUntil))
            ApplySchedule(gs.ChiefAway);
        RefreshVisibility();

        if (phase == Phase.GoingOut || phase == Phase.Returning)
            MoveToWaypoint();
    }

    private void Update()
    {
        if (!ready) return;

        GameState gs = GameState.I;
        if (gs == null || gs.Day <= 0 || gs.TimeLeft <= 0f || observedDay != gs.Day)
            return;

        // 입장 트리거만 감시하면 플레이어가 먼저 들어와 탐색 중일 때
        // 이장님이 돌아오는 경우를 놓친다. 실제 재실 상태를 두 방향 모두 확인한다.
        // ChiefAway가 60초에 false가 되어도, 이동을 끝낸 Phase.Home일 때만 시작한다.
        if (!BothInChiefHouse())
        {
            if (houseTalkCompleted != 0 || houseTalkPlaying || houseEjectPending)
                ResetHouseEncounter();
            return;
        }

        if (houseEjectPending)
        {
            TryEjectPlayer(gs);
            return;
        }

        var dialogue = DialogueSystem.I;
        if (dialogue == null) return;

        // 씬/대화 UI가 강제 중단되면 완료 처리나 페널티 없이 같은 그룹을 재시도한다.
        if (houseTalkPlaying && !dialogue.IsPlaying && !gs.InDialogue)
            houseTalkPlaying = false;

        TryStartHouseTalk(gs, dialogue);
    }

    private bool BothInChiefHouse()
    {
        if (phase != Phase.Home || MapTransitionManager.I == null) return false;

        // 대청은 물론 부재 중 탐색하던 서재·뒷방·보관실에서도 복귀를 감지한다.
        GameObject area = MapTransitionManager.I.CurrentArea;
        if (area == null) return false;
        return area == homeArea || area.name == "ChiefStudy" ||
            area.name == "ChiefBackRoom" || area.name == "ChiefPhoneRoom";
    }

    private void TryStartHouseTalk(GameState gs, DialogueSystem dialogue)
    {
        if (!ready || !isActiveAndEnabled || gs == null || dialogue == null ||
            gs.Day != observedDay || gs.TimeLeft <= 0f || !BothInChiefHouse() ||
            houseTalkPlaying || houseTalkCompleted >= HouseTalkGroups ||
            ritualActive || (RitualManager.I != null && RitualManager.I.IsActive) ||
            gs.InDialogue || gs.InputLocked || dialogue.IsPlaying)
            return;

        int group = houseTalkCompleted;
        int version = houseEncounterVersion;
        houseTalkPlaying = true;
        bool started = dialogue.TryPlayIndexed("chief_talk", group, () =>
        {
            // 완료 콜백만 카운트하고 15초 차감. 재시작/씬 전환의 오래된 콜백은 무시.
            if (this == null || version != houseEncounterVersion ||
                GameState.I != gs || gs.Day != observedDay || !houseTalkPlaying)
                return;

            houseTalkPlaying = false;
            houseTalkCompleted++;
            gs.ConsumeTime(HouseTalkPenaltySeconds);
            Debug.Log($"[Chief] 집 안 대화 {houseTalkCompleted}/{HouseTalkGroups} 완료 (-15초)");

            if (houseTalkCompleted == HouseTalkGroups)
            {
                // 세 번째 대사의 "이제 가 봐요" 직후 플레이어만 집 밖으로 내보낸다.
                // 새 대화/정기 외출보다 먼저 기존 문 전환을 시작한다.
                if (gs.TimeLeft > 0f)
                {
                    houseEjectPending = true;
                    TryEjectPlayer(gs);
                }
                return;
            }

            // 빈 프레임 없이 바로 다음 묶음을 시작하여 3회가 끝날 때까지
            // 플레이어가 이동·조사할 틈이 없게 한다. 하루가 끝나면 정상 종료한다.
            TryStartHouseTalk(gs, dialogue);
        });

        if (!started) houseTalkPlaying = false;
    }

    private void TryEjectPlayer(GameState gs)
    {
        if (!houseEjectPending || gs == null || gs.TimeLeft <= 0f || !BothInChiefHouse())
            return;
        if (gs.InputLocked || gs.InDialogue || ritualActive ||
            (RitualManager.I != null && RitualManager.I.IsActive))
            return;

        if (player == null) player = FindObjectOfType<PlayerController>();
        if (homeExit == null || homeExit.DestinationArea != outsideArea || !homeExit.HasSpawnPoint || player == null)
        {
            // 씬 설정이 바뀌었을 때도 플레이어가 직접 나갈 수 있도록 실패를 해제.
            Debug.LogWarning("[Chief] 집 퇴장에 사용할 기존 출입문/플레이어를 찾지 못했습니다.");
            houseEjectPending = false;
            return;
        }

        // 기존 대청 출입문은 비활성화된 서재/뒷방에서도 같은 바깥 목적지로 이동한다.
        if (!homeExit.TryMovePlayer(player)) return;
        houseEjectPending = false;
        holdHomeUntil = Time.unscaledTime + PostEjectionStaySeconds;
        DayManager.I?.DeferChiefDeparture(PostEjectionStaySeconds);
        Debug.Log("[Chief] 세 번째 대화 후 플레이어를 집 밖으로 퇴장시켰습니다.");
    }

    private void ResetHouseEncounter()
    {
        houseEncounterVersion++;
        houseTalkCompleted = 0;
        houseTalkPlaying = false;
        houseEjectPending = false;
    }

    private void ApplySchedule(bool away)
    {
        if (away)
        {
            if (phase == Phase.Home)
            {
                if (PlayerBlocksArrival(OutsidePoint(0), outsideArea)) return;
                phase = Phase.GoingOut;
                targetIndex = 1;
                Teleport(OutsidePoint(0), outsideArea);
            }
            else if (phase == Phase.Returning)
            {
                phase = Phase.GoingOut;
                targetIndex = Mathf.Min(outsideOffsets.Length - 1, targetIndex + 1);
            }
        }
        else
        {
            if (phase == Phase.Plaza)
            {
                phase = Phase.Returning;
                targetIndex = outsideOffsets.Length - 2;
            }
            else if (phase == Phase.GoingOut)
            {
                phase = Phase.Returning;
                targetIndex = Mathf.Max(0, targetIndex - 1);
            }
        }
    }

    private void MoveToWaypoint()
    {
        Vector2 target = OutsidePoint(targetIndex);
        Vector2 current = body.position;
        Vector2 delta = target - current;
        if (delta.sqrMagnitude <= ArrivalEpsilon * ArrivalEpsilon)
        {
            if (phase == Phase.GoingOut)
            {
                if (targetIndex == outsideOffsets.Length - 1)
                {
                    phase = Phase.Plaza;
                    facing = Dir.Down;
                }
                else targetIndex++;
            }
            else if (targetIndex == 0)
            {
                if (!PlayerBlocksArrival(HomePoint(), homeArea)) SetHome();
            }
            else targetIndex--;

            RefreshVisibility();
            return;
        }

        SetFacing(delta);
        Vector2 next = Vector2.MoveTowards(current, target,
            pixelsPerSecond / pixelsPerUnit * Time.fixedDeltaTime);
        Vector2 movement = next - current;
        float distance = movement.magnitude;
        if (distance <= 0f) return;
        Vector2 direction = movement / distance;
        float allowed = distance;

        // Kinematic 이동은 자체 Cast로 벽/NPC/플레이어를 확인하고 정지한다.
        // MapTransitionPoint는 Awake에서 Trigger로 설정되어 통과 가능하다.
        if (solidCollider.enabled)
        {
            ContactFilter2D filter = SolidFilter();
            int count = body.Cast(direction, filter, hits, distance + collisionSkin);
            if (count == hits.Length) return;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider == null || hits[i].collider == solidCollider) continue;
                if (hits[i].collider.GetComponentInParent<MapTransitionPoint>() != null) continue;
                // 접촉한 벽에서 멀어지는 이동은 막지 않는다.
                if (Vector2.Dot(direction, hits[i].normal) >= -0.001f) continue;
                allowed = Mathf.Min(allowed, Mathf.Max(0f, hits[i].distance - collisionSkin));
            }
        }

        if (allowed <= 0.000001f) return;
        body.MovePosition(current + direction * allowed);
        walking = true;
    }

    private ContactFilter2D SolidFilter()
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        filter.SetLayerMask(blockingLayers);
        return filter;
    }

    private bool PlayerBlocksArrival(Vector2 position, GameObject area)
    {
        if (!AreaVisible(area)) return false;
        Vector2 center = position + solidCollider.offset;
        int count = Physics2D.OverlapBox(center, solidCollider.size, 0f, SolidFilter(), overlaps);
        if (count == overlaps.Length) return true;
        for (int i = 0; i < count; i++)
            if (overlaps[i] != null && overlaps[i].GetComponentInParent<PlayerController>() != null)
                return true;
        return false;
    }

    private Vector2 HomePoint() => (Vector2)homeArea.transform.position + homeOffset;
    private Vector2 OutsidePoint(int i) => (Vector2)outsideArea.transform.position + outsideOffsets[i];
    private GameObject CurrentArea => phase == Phase.Home ? homeArea : outsideArea;

    private void SetHome()
    {
        phase = Phase.Home;
        targetIndex = 0;
        facing = Dir.Down;
        walking = false;
        walkTime = 0f;
        Teleport(HomePoint(), homeArea);
    }

    private void Teleport(Vector2 position, GameObject area)
    {
        SetVisible(false);
        body.position = position;
        transform.position = new Vector3(position.x, position.y, transform.position.z);
        lastMapOrigin = area.transform.position;
        Physics2D.SyncTransforms();
    }

    private void RebaseToMap()
    {
        Vector2 origin = CurrentArea.transform.position;
        Vector2 shift = origin - lastMapOrigin;
        if (shift.sqrMagnitude <= 0.00000001f) return;
        Teleport(body.position + shift, CurrentArea);
    }

    private bool AreaVisible(GameObject area)
    {
        if (area == null || !area.activeInHierarchy) return false;
        return MapTransitionManager.I == null || MapTransitionManager.I.CurrentArea == area;
    }

    private void RefreshVisibility()
    {
        GameState gs = GameState.I;
        SetVisible(gs != null && gs.Day > 0 && gs.TimeLeft > 0f && AreaVisible(CurrentArea));
    }

    private void SetVisible(bool visible)
    {
        spriteRenderer.enabled = visible;
        solidCollider.enabled = visible;
    }

    private void SetFacing(Vector2 direction)
    {
        Dir newFacing = Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
            ? (direction.x > 0f ? Dir.Right : Dir.Left)
            : (direction.y > 0f ? Dir.Up : Dir.Down);
        if (newFacing != facing) walkTime = 0f;
        facing = newFacing;
    }

    private void LateUpdate()
    {
        if (!ready) return;
        // 페이드 중 Update에서 맵 위치가 바뀌어도 다음 렌더 전에 보정.
        RebaseToMap();
        RefreshVisibility();

        if (clapping)
        {
            int index = Mathf.FloorToInt(clapTime / Mathf.Max(0.01f, clapFrameTime));
            if (index < 2)
            {
                if (!SetFrame(GetClapFrames(), index)) SetFrame(GetWalkFrames(), 0);
                clapTime += Time.deltaTime;
                return;
            }
            clapping = false;
        }

        Sprite[] walk = GetWalkFrames();
        if (walking)
        {
            int index = Mathf.FloorToInt(walkTime * walkFPS) % WalkOrder.Length;
            if (!SetFrame(walk, WalkOrder[index])) SetFrame(walk, 0);
            walkTime += Time.deltaTime;
        }
        else
        {
            SetFrame(walk, 0);
            walkTime = 0f;
        }
    }

    private Sprite[] GetWalkFrames()
    {
        switch (facing)
        {
            case Dir.Up: return upFrames;
            case Dir.Left: return leftFrames;
            case Dir.Right: return rightFrames;
            default: return downFrames;
        }
    }

    private Sprite[] GetClapFrames()
    {
        switch (facing)
        {
            case Dir.Up: return upClapFrames;
            case Dir.Left: return leftClapFrames;
            case Dir.Right: return rightClapFrames;
            default: return downClapFrames;
        }
    }

    private static bool HasFrames(Sprite[] frames, int count)
    {
        if (frames == null || frames.Length < count) return false;
        for (int i = 0; i < count; i++)
            if (frames[i] == null) return false;
        return true;
    }

    private bool SetFrame(Sprite[] frames, int index)
    {
        if (frames == null || index < 0 || index >= frames.Length || frames[index] == null)
            return false;
        spriteRenderer.sprite = frames[index];
        return true;
    }

    private void OnRitualStarted(Landmark landmark)
    {
        ritualActive = true;
        walking = false;
        walkTime = 0f;
    }

    private void OnClapped(int index)
    {
        // 첫째, 둘째 박수는 이장님 / 셋째 박수는 주민.
        if (!ritualActive || index < 0 || index > 1) return;
        clapping = true;
        clapTime = 0f;
    }

    private void OnRitualEnded(bool success)
    {
        ritualActive = false;
        clapping = false;
    }

    private void OnDayEnded(int day)
    {
        if (!ready) return;
        ResetHouseEncounter();
        ritualActive = false;
        clapping = false;
        SetHome();
        SetVisible(false);
    }
}
