// 프리팹: Prefabs/Villager.prefab (SpriteRenderer + Villager) → A가 Village·Hall 씬에 배치.
// 대화·조사(Interactable, Collider)는 A가 같은 오브젝트에 추가.
// Rigidbody2D(Kinematic)는 배회용으로 실행 중에 자동으로 붙음 → 프리팹에 따로 안 넣어도 됨.

using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 주민 시선 연출 + 배회.
/// 의식 시작 → 장소 쪽으로 고개 돌림 → 짝마다 박수 모션 →
/// 실패하면 박수 친 자세 그대로 고개만 주인공 쪽으로 천천히 돌림 → 잠시 뒤 원래 방향.
/// 평소엔 씬에 놓인 자리(집)에서 반경 wanderRadius 칸 안을 상하좌우로 천천히 돌아다님.
/// 대화·의식·입력 잠금 중이거나 주인공이 가까이 오면 멈춤.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class Villager : MonoBehaviour
{
    [Header("주민")]
    [SerializeField]
    private string villagerId;          // jeong / choi / park / han / chief / extra (대화·깨우기 판정용)
    [SerializeField]
    private Dir idleFacing = Dir.Down;  // 평소 바라보는 방향
    [SerializeField]
    private string spriteKey;           // 그림 파일 이름 키 (Char_{키}_down_01). 비우면 villagerId. 엑스트라는 villager1 / villager2

    [Header("스프라이트 (side 하나만 넣으면 반대쪽은 좌우반전)")]
    [SerializeField] 
    private Sprite down;
    [SerializeField] 
    private Sprite up;
    [SerializeField] 
    private Sprite side;
    [SerializeField]
    private bool sideFacesRight = false;  // side 그림이 오른쪽을 보고 있으면 체크
    [SerializeField]
    private Sprite right;                 // 이장님처럼 오른쪽 그림이 따로 있으면 (비우면 side 반전)

    [Header("박수 스프라이트 (2장: 벌림·모음, 비우면 평소 그림)")]
    [SerializeField] 
    private Sprite[] downClap = new Sprite[2];
    [SerializeField] 
    private Sprite[] upClap = new Sprite[2];
    [SerializeField] 
    private Sprite[] sideClap = new Sprite[2];
    [SerializeField] 
    private Sprite[] rightClap = new Sprite[0];   // right를 넣었을 때만

    [Header("걷기 스프라이트 (2장: _02·_03, 비우면 서 있는 그림으로 미끄러지듯 이동)")]
    [SerializeField]
    private Sprite[] downWalk = new Sprite[2];
    [SerializeField]
    private Sprite[] upWalk = new Sprite[2];
    [SerializeField]
    private Sprite[] sideWalk = new Sprite[2];
    [SerializeField]
    private float walkFPS = 8f;                   // 플레이어와 같은 속도

    // 플레이어(PlayerAnimation)와 같은 순서: 걷기1 → 서기 → 걷기2 → 서기 (-1 = 서 있는 그림)
    private static readonly int[] WalkOrder = { 0, -1, 1, -1 };
    private float walkTime;

    [Header("연출 타이밍")]
    [SerializeField]
    private Vector2 turnDelay = new Vector2(0f, 0.15f);     // 의식 시작 후 고개 돌리기까지 (다 같이 돌되 살짝 엇갈리게)
    [SerializeField]
    private Vector2 stareDelay = new Vector2(0.2f, 0.9f);   // 실패 후 주인공 쪽으로 돌기까지 (한 명씩 천천히)
    [SerializeField]
    private float stareHold = 2f;                           // 주인공을 쳐다보는 시간 (v5: 2초)
    [SerializeField]
    private float stareRadius = 5.625f;                     // v5: 이 거리(칸) 안의 주민만 쳐다봄 (약 90px)
    [SerializeField]
    private float clapFrameTime = 0.12f;

    [Header("배회 (1칸 = 16px = 1유닛)")]
    [SerializeField]
    private float wanderRadius = 0f;                        // 집에서 몇 칸까지. v5: 이름 있는 주민 0(자기 장소 고정), 엑스트라 6. 0이면 안 움직임
    [SerializeField]
    private float moveSpeed = 1.125f;                       // 초당 칸 수. v5: 약 18px/s = 1.125칸
    [SerializeField]
    private Vector2Int stepRange = new Vector2Int(1, 3);    // 한 번에 걷는 칸 수
    [SerializeField]
    private Vector2 pauseRange = new Vector2(1.5f, 4f);     // 멈춰 서 있는 시간
    [SerializeField]
    private float stopNearPlayer = 1.5f;                    // 주인공이 이 거리 안이면 멈춤 (말 걸 수 있게)

    /// <summary>
    /// 배회 켜기/끄기. 마지막 박수·컷신 등에서 주민을 세워 둘 때 false.
    /// (wanderRadius 0이면 이 값과 상관없이 안 움직임)
    /// </summary>
    public bool WanderEnabled { get; set; } = true;

    /// <summary>지금 걷는 중인지.</summary>
    public bool IsWalking { get; private set; }

    /// <summary>주민 ID.</summary>
    public string VillagerId => villagerId;

    /// <summary>지금 바라보는 방향.</summary>
    public Dir Facing { get; private set; }

    private SpriteRenderer sr;
    private Transform player;
    private LandmarkMarker[] markers;
    private Coroutine routine;
    private bool clapPose;   // 박수 친 자세(손 모음)로 고정할지
    private bool busy;       // 의식 연출 중 (고개 돌리기 ~ 원래 방향으로 돌아올 때까지)
    private bool storyLookActive;
    private Dir storyLookPreviousFacing;

    private Rigidbody2D rb;
    private Vector2 home;
    private Vector2 walkTarget;
    private float waitLeft;
    private readonly RaycastHit2D[] castHits = new RaycastHit2D[4];
    private ContactFilter2D castFilter;

    private void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        Facing = idleFacing;
        Show();

        // 프리팹을 다시 저장하지 않아도 되게 실행 중에 붙임.
        // Kinematic: 밀려나지 않고, 코드로만 움직임 (플레이어는 막힘)
        rb = GetComponent<Rigidbody2D>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        // 모든 레이어 검사, 트리거(조사 범위 등)는 무시
        castFilter = new ContactFilter2D();
        castFilter.NoFilter();
        castFilter.useTriggers = false;
    }

    private void Start()
    {
        // 씬에서 자동으로 찾음 → 인스펙터 연결 필요 없음 (A의 씬을 건드리지 않게)
        var pc = FindObjectOfType<PlayerController>();
        if (pc != null) player = pc.transform;
        markers = FindObjectsOfType<LandmarkMarker>();

        // A가 씬에 놓은 자리 = 집. 좌표를 따로 알 필요 없음
        home = rb.position;
        waitLeft = Random.Range(pauseRange.x, pauseRange.y);   // 다 같이 동시에 출발하지 않게
    }

    private void OnEnable()
    {
        GameEvents.RitualStarted += OnRitualStarted;
        GameEvents.RitualEnded += OnRitualEnded;
        RitualManager.Clapped += OnClapped;
    }

    private void OnDisable()
    {
        GameEvents.RitualStarted -= OnRitualStarted;
        GameEvents.RitualEnded -= OnRitualEnded;
        RitualManager.Clapped -= OnClapped;

        // 소집 방송 중 방 전환으로 비활성화돼도 다음 방문 시 시선·배회가 멈춰 있지 않게.
        if (storyLookActive)
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
            EndStoryLook();
        }
        else if (busy && !leaving)
        {
            // 박수 실패 직후 건물 이동으로 응시 코루틴이 끊겨도 배회가 복구되게.
            if (routine != null) StopCoroutine(routine);
            routine = null;
            busy = false;
            if (sr != null) ResetToIdle();
        }
    }

    // ── 의식 ───────────────────────────────────────────────

    private void OnRitualStarted(Landmark landmark)
    {
        // 걷던 중이면 그 자리에 멈추고 고개부터 돌림
        busy = true;
        StopWalking();

        clapPose = false;
        LandmarkMarker target = FindMarker(landmark);
        if (target == null) return;

        Run(TurnAfter(Random.Range(turnDelay.x, turnDelay.y), target.transform.position));
    }

    private void OnClapped(int index)
    {
        // 짝 소리마다 박수 모션. 진행 중인 고개 돌리기 코루틴과 별개로 그림만 바꿈
        StartCoroutine(ClapMotion());
    }

    private void OnRitualEnded(bool success)
    {
        if (success)
        {
            Run(ReturnAfter(0.3f));
        }
        else
        {
            // 기획: 틀리면 박수 친 채 고개만 주인공 쪽으로 천천히. v5: 근처 주민만
            if (IsNearForStare(player))
            {
                clapPose = true;
                Run(StareAtPlayer());
            }
            else
            {
                Run(ReturnAfter(0.3f));
            }
        }
    }

    private IEnumerator TurnAfter(float delay, Vector3 target)
    {
        yield return new WaitForSeconds(delay);
        FaceTo(target);
    }

    private IEnumerator ReturnAfter(float delay)
    {
        yield return new WaitForSeconds(delay);
        ResetToIdle();
        busy = false;
    }

    public bool IsNearForStare(Transform target)
    {
        return target != null && isActiveAndEnabled && !leaving &&
            Vector2.Distance(target.position, transform.position) <= stareRadius;
    }

    private IEnumerator StareAtPlayer()
    {
        yield return new WaitForSeconds(Random.Range(stareDelay.x, stareDelay.y));
        if (player != null) FaceTo(player.position);

        // 실패 후에도 플레이어 이동은 가능하므로 응시하는 동안 방향을 계속 갱신한다.
        float elapsed = 0f;
        while (elapsed < stareHold && player != null)
        {
            Dir next = SnapToDir(player.position - transform.position);
            if (next != Facing) FaceTo(player.position);
            yield return null;
            elapsed += Time.deltaTime;
        }
        ResetToIdle();
        busy = false;
    }

    // ── 배회 ───────────────────────────────────────────────

    private void Update()
    {
        if (!IsWalking) return;

        Sprite[] frames = WalkFrames(Facing);
        if (frames == null || frames.Length < 2 || frames[0] == null) return;   // 걷기 그림 없으면 서 있는 그림 유지

        walkTime += Time.deltaTime;
        int step = Mathf.FloorToInt(walkTime * walkFPS) % WalkOrder.Length;
        int index = WalkOrder[step];
        if (index < 0) Show();
        else sr.sprite = frames[index];
    }

    private void FixedUpdate()
    {
        if (leaving) return;   // 퇴장 중엔 LeaveRoutine이 직접 움직임

        if (!CanWander())
        {
            if (IsWalking) StopWalking();
            return;
        }

        if (!IsWalking)
        {
            waitLeft -= Time.fixedDeltaTime;
            if (waitLeft <= 0f) StartWalking();
            return;
        }

        Vector2 pos = rb.position;
        Vector2 toTarget = walkTarget - pos;
        float step = moveSpeed * Time.fixedDeltaTime;

        if (toTarget.magnitude <= step)
        {
            rb.MovePosition(walkTarget);
            StopWalking();
            return;
        }

        Vector2 dir = toTarget.normalized;

        // 앞에 벽·플레이어·다른 주민이 있으면 멈춤 (콜라이더가 있을 때만 검사됨)
        if (rb.Cast(dir, castFilter, castHits, step + 0.05f) > 0)
        {
            StopWalking();
            return;
        }

        rb.MovePosition(pos + dir * step);
    }

    /// <summary>지금 돌아다녀도 되는 상황인지.</summary>
    private bool CanWander()
    {
        if (!WanderEnabled || wanderRadius <= 0f || busy || clapPose) return false;

        // 회의장(Hall)에선 자리에 앉아 있어야 해서 코드로 막음 → A가 씬에서 따로 설정할 필요 없음
        if (SceneManager.GetActiveScene().name == "Hall") return false;
        // 회의는 Village 안 대청에서 진행 → 회의·마지막 박수 중엔 마을 주민도 멈춤
        if (DayMeetingController.I != null && DayMeetingController.I.IsRunning) return false;
        if (FinalClapController.I != null && FinalClapController.I.IsRunning) return false;

        var gs = GameState.I;
        if (gs != null && (gs.InDialogue || gs.InputLocked)) return false;
        if (RitualManager.I != null && RitualManager.I.IsActive) return false;

        if (player != null && Vector2.Distance(player.position, rb.position) < stopNearPlayer) return false;
        return true;
    }

    /// <summary>상하좌우 중 하나로 1~3칸. 집에서 너무 멀어지는 방향이면 집 쪽으로.</summary>
    private void StartWalking()
    {
        Dir d = (Dir)Random.Range(0, 4);
        int tiles = Random.Range(stepRange.x, stepRange.y + 1);
        Vector2 target = rb.position + DirToVector(d) * tiles;

        if (Vector2.Distance(target, home) > wanderRadius)
        {
            // 범위 밖이면 집 쪽 방향으로 바꿔서 걸음 (집을 넘어가지 않게 거리도 제한)
            Vector2 toHome = home - rb.position;
            d = SnapToDir(toHome);
            float dist = Mathf.Min(tiles, Mathf.Abs(d == Dir.Left || d == Dir.Right ? toHome.x : toHome.y));
            if (dist < 0.1f) { waitLeft = Random.Range(pauseRange.x, pauseRange.y); return; }
            target = rb.position + DirToVector(d) * dist;
        }

        walkTarget = target;
        Facing = d;
        Show();
        IsWalking = true;
    }

    private void StopWalking()
    {
        // 멈추면 서 있는 그림으로 (걷기 프레임 중간에 멈춘 채로 남지 않게)
        if (IsWalking) { IsWalking = false; Show(); }
        walkTime = 0f;
        waitLeft = Random.Range(pauseRange.x, pauseRange.y);
    }

    private static Vector2 DirToVector(Dir d)
    {
        switch (d)
        {
            case Dir.Up: return Vector2.up;
            case Dir.Down: return Vector2.down;
            case Dir.Left: return Vector2.left;
            default: return Vector2.right;
        }
    }

    private IEnumerator ClapMotion()
    {
        Sprite[] frames = ClapFrames(Facing);
        if (frames == null || frames.Length < 2 || frames[0] == null) yield break;

        sr.sprite = frames[0];
        yield return new WaitForSeconds(clapFrameTime);
        sr.sprite = frames[1];
        yield return new WaitForSeconds(clapFrameTime);
        Show();
    }

    // ── 공용 (A도 사용 가능) ───────────────────────────────

    /// <summary>
    /// 해당 위치 쪽으로 4방향 스냅해서 바라봄.
    /// A: 대화 시작할 때 villager.FaceTo(player.position) 하면 주인공 쪽을 봄.
    /// </summary>
    public void FaceTo(Vector3 worldPos)
    {
        Facing = SnapToDir(worldPos - transform.position);
        Show();
    }

    /// <summary>회의 소집 방송 때 주민이 잠시 멈추고 주인공을 바라본다.</summary>
    public void LookAtPlayerFor(Transform target, float delay, float hold)
    {
        if (target == null || !isActiveAndEnabled || leaving) return;
        Dir before = storyLookActive ? storyLookPreviousFacing :
            busy ? (IsAwake ? awakeFacing : idleFacing) : Facing;
        StopWalking();
        busy = true;
        clapPose = false;
        Show();
        Run(StoryLookRoutine(target, delay, hold));
        storyLookPreviousFacing = before;
        storyLookActive = true;
    }

    private IEnumerator StoryLookRoutine(Transform target, float delay, float hold)
    {
        // 확대가 먼저 보인 직후 다 같이 고개를 돌리고, 잠깐 고정한다.
        yield return new WaitForSecondsRealtime(delay);
        if (target != null) FaceTo(target.position);
        float elapsed = 0f;
        while (elapsed < hold && target != null)
        {
            if (SnapToDir(target.position - transform.position) != Facing)
                FaceTo(target.position);
            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }
        EndStoryLook();
    }

    private void EndStoryLook()
    {
        storyLookActive = false;
        clapPose = false;
        Facing = storyLookPreviousFacing;
        Show();
        busy = false;
    }

    /// <summary>평소 방향·평소 그림으로 되돌림. A: 대화 끝날 때 호출.</summary>
    public void ResetToIdle()
    {
        clapPose = false;
        Facing = IsAwake ? awakeFacing : idleFacing;   // 깨어난 주민은 평소에도 주인공 쪽을 봄
        Show();
    }

    // ── 깨어남 (v5 설득 연쇄) ──────────────────────────────

    /// <summary>회의에서 깨어났는지. 이름 있는 주민은 반박 성공, 일반 주민은 설득 연쇄(1명당 2명)로.</summary>
    public bool IsAwake { get; private set; }

    /// <summary>이름 있는 주민(정·최·박·한)인지. 아니면 일반 주민 (villagerId extra 등).</summary>
    public bool IsNamed => villagerId == "jeong" || villagerId == "choi" || villagerId == "park" || villagerId == "han";

    private Dir awakeFacing;

    /// <summary>깨어남: 이장님 대신 주인공 쪽으로 고개를 돌리고, 그 뒤로도 그 방향 유지. HallCrowd가 호출.</summary>
    public void Awaken(Vector3 lookAt, float delay = 0f)
    {
        if (IsAwake) return;
        IsAwake = true;
        awakeFacing = SnapToDir(lookAt - transform.position);
        StartCoroutine(AwakenRoutine(delay));
    }

    private IEnumerator AwakenRoutine(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        clapPose = false;
        Facing = awakeFacing;
        Show();
    }

    /// <summary>박수 한 번 (손 모았다 펴기). 마지막 박수에서 못 깨운 주민이 따라 칠 때 사용.</summary>
    public void PlayClapOnce()
    {
        clapPose = false;
        StartCoroutine(ClapMotion());
    }

    /// <summary>
    /// 퇴장: delay초 뒤 exit 쪽으로 걸어가서 사라짐 (SetActive false).
    /// 마지막 박수에서 이장님이 무너진 뒤 FinalClapController가 호출. 가로 먼저, 그다음 세로로 걸음 (도트 게임답게 대각선 없이).
    /// </summary>
    public void WalkOut(Vector3 exit, float delay)
    {
        if (leaving) return;
        leaving = true;
        busy = true;
        clapPose = false;
        WanderEnabled = false;
        Run(LeaveRoutine(exit, delay));
    }

    /// <summary>퇴장이 끝나 사라졌는지.</summary>
    public bool HasLeft { get; private set; }

    private bool leaving;

    private IEnumerator LeaveRoutine(Vector3 exit, float delay)
    {
        yield return new WaitForSeconds(delay);

        // 꺾이는 지점: 출구와 같은 높이까지 가로로 먼저
        Vector2 corner = new Vector2(exit.x, rb.position.y);
        yield return WalkTo(corner);
        yield return WalkTo(exit);

        IsWalking = false;
        HasLeft = true;
        gameObject.SetActive(false);
    }

    private IEnumerator WalkTo(Vector2 target)
    {
        while (true)
        {
            Vector2 pos = rb.position;
            Vector2 to = target - pos;
            float step = moveSpeed * 1.5f * Time.deltaTime;   // 나갈 땐 평소보다 조금 빠르게
            if (to.magnitude <= step) { rb.MovePosition(target); yield break; }

            Dir d = SnapToDir(to);
            if (d != Facing || !IsWalking) { Facing = d; Show(); }
            IsWalking = true;   // Update가 걷기 프레임을 돌림
            rb.MovePosition(pos + to.normalized * step);
            yield return null;
        }
    }

    /// <summary>해당 위치의 반대쪽으로 고개를 돌림. 마지막 박수에서 게이지가 깨질 때 이장님에게서 등 돌리기.</summary>
    public void LookAwayFrom(Vector3 worldPos)
    {
        clapPose = false;
        FaceTo(transform.position + (transform.position - worldPos));
    }

    // ── 내부 ───────────────────────────────────────────────

    /// <summary>현재 방향에 맞는 그림 표시. 박수 자세면 손 모은 그림.</summary>
    private void Show()
    {
        // 오른쪽 전용 그림이 있으면 반전 없이 그걸 씀
        bool useRight = Facing == Dir.Right && right != null;

        // side 그림이 바라보는 방향과 반대쪽을 볼 때만 반전
        bool isSide = Facing == Dir.Left || Facing == Dir.Right;
        bool wantRight = Facing == Dir.Right;
        sr.flipX = isSide && !useRight && (wantRight != sideFacesRight);

        Sprite[] clap = ClapFrames(Facing);
        if (clapPose && clap != null && clap.Length >= 2 && clap[1] != null)
        {
            sr.sprite = clap[1];
            return;
        }

        Sprite s = useRight ? right : Facing == Dir.Up ? up : Facing == Dir.Down ? down : side;
        if (s != null) sr.sprite = s;
    }

    private Sprite[] WalkFrames(Dir d)
    {
        // 이장님처럼 오른쪽 전용 그림이 있는 경우는 걷기 생략 (이장님은 Villager 안 씀)
        if (d == Dir.Right && right != null) return null;
        return d == Dir.Up ? upWalk : d == Dir.Down ? downWalk : sideWalk;
    }

    private Sprite[] ClapFrames(Dir d)
    {
        if (d == Dir.Right && right != null && rightClap != null && rightClap.Length >= 2) return rightClap;
        return d == Dir.Up ? upClap : d == Dir.Down ? downClap : sideClap;
    }

    /// <summary>앞의 연출을 끊고 새 연출 시작 (의식이 연달아 와도 꼬이지 않게).</summary>
    private void Run(IEnumerator r)
    {
        if (routine != null) StopCoroutine(routine);
        storyLookActive = false;
        routine = StartCoroutine(r);
    }

    private LandmarkMarker FindMarker(Landmark landmark)
    {
        if (markers == null) return null;
        foreach (var m in markers)
            if (m.Landmark == landmark) return m;
        return null;
    }

    /// <summary>RitualManager와 같은 규칙: 가로가 더 멀면 좌우, 아니면 상하.</summary>
    private static Dir SnapToDir(Vector2 v)
    {
        if (Mathf.Abs(v.x) > Mathf.Abs(v.y))
            return v.x > 0f ? Dir.Right : Dir.Left;
        return v.y > 0f ? Dir.Up : Dir.Down;
    }

#if UNITY_EDITOR
    /// <summary>
    /// 에디터 전용: Art/Characters에서 Char_{키}_방향_번호 그림을 찾아 전부 채움.
    /// _01 = 서 있기, _02·_03 = 걷기, _clap_01·02 = 박수. 없는 그림은 비워 둠.
    /// </summary>
    [ContextMenu("스프라이트 자동 채우기 (spriteKey 기준)")]
    private void AutoFillSprites()
    {
        string key = string.IsNullOrEmpty(spriteKey) ? villagerId : spriteKey;
        if (string.IsNullOrEmpty(key)) { Debug.LogWarning("[Villager] spriteKey 또는 villagerId를 먼저 입력"); return; }

        Sprite Find(string suffix)
        {
            string name = $"Char_{key}_{suffix}";
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets($"{name} t:Sprite", new[] { "Assets/_Project/Art/Characters" }))
            {
                var sp = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (sp != null && sp.name == name) return sp;   // 이름이 정확히 같은 것만 (down_01 검색에 down_clap_01이 걸리지 않게)
            }
            return null;
        }

        UnityEditor.Undo.RecordObject(this, "Villager 스프라이트 자동 채우기");
        down = Find("down_01");  up = Find("up_01");  side = Find("side_01");
        downWalk = new[] { Find("down_02"), Find("down_03") };
        upWalk = new[] { Find("up_02"), Find("up_03") };
        sideWalk = new[] { Find("side_02"), Find("side_03") };
        downClap = new[] { Find("down_clap_01"), Find("down_clap_02") };
        upClap = new[] { Find("up_clap_01"), Find("up_clap_02") };
        sideClap = new[] { Find("side_clap_01"), Find("side_clap_02") };
        if (down != null) GetComponent<SpriteRenderer>().sprite = down;   // 씬에서 바로 보이게
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[Villager] {key} 스프라이트 채움 (빈 칸은 그림 파일 없음)");
    }
#endif
}