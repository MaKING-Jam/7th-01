// 프리팹: Prefabs/Villager.prefab (SpriteRenderer + Villager) → A가 Village·Hall 씬에 배치.
// 대화·조사(Interactable, Collider)는 A가 같은 오브젝트에 추가.

using System.Collections;
using UnityEngine;

/// <summary>
/// 주민 시선 연출.
/// 의식 시작 → 장소 쪽으로 고개 돌림 → 짝마다 박수 모션 →
/// 실패하면 박수 친 자세 그대로 고개만 주인공 쪽으로 천천히 돌림 → 잠시 뒤 원래 방향.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class Villager : MonoBehaviour
{
    [Header("주민")]
    [SerializeField]
    private string villagerId;          // jeong / choi / park / han / chief / extra (대화·깨우기 판정용)
    [SerializeField]
    private Dir idleFacing = Dir.Down;  // 평소 바라보는 방향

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

    [Header("연출 타이밍")]
    [SerializeField]
    private Vector2 turnDelay = new Vector2(0f, 0.15f);     // 의식 시작 후 고개 돌리기까지 (다 같이 돌되 살짝 엇갈리게)
    [SerializeField]
    private Vector2 stareDelay = new Vector2(0.2f, 0.9f);   // 실패 후 주인공 쪽으로 돌기까지 (한 명씩 천천히)
    [SerializeField]
    private float stareHold = 1.5f;                         // 주인공을 쳐다보는 시간
    [SerializeField]
    private float clapFrameTime = 0.12f;

    /// <summary>주민 ID.</summary>
    public string VillagerId => villagerId;

    /// <summary>지금 바라보는 방향.</summary>
    public Dir Facing { get; private set; }

    private SpriteRenderer sr;
    private Transform player;
    private LandmarkMarker[] markers;
    private Coroutine routine;
    private bool clapPose;   // 박수 친 자세(손 모음)로 고정할지

    private void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        Facing = idleFacing;
        Show();
    }

    private void Start()
    {
        // 씬에서 자동으로 찾음 → 인스펙터 연결 필요 없음 (A의 씬을 건드리지 않게)
        var pc = FindObjectOfType<PlayerController>();
        if (pc != null) player = pc.transform;
        markers = FindObjectsOfType<LandmarkMarker>();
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
    }

    // ── 의식 ───────────────────────────────────────────────

    private void OnRitualStarted(Landmark landmark)
    {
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
            // 기획: 틀리면 박수 친 채 고개만 주인공 쪽으로 천천히
            clapPose = true;
            Run(StareAtPlayer());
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
    }

    private IEnumerator StareAtPlayer()
    {
        yield return new WaitForSeconds(Random.Range(stareDelay.x, stareDelay.y));
        if (player != null) FaceTo(player.position);

        yield return new WaitForSeconds(stareHold);
        ResetToIdle();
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

    /// <summary>평소 방향·평소 그림으로 되돌림. A: 대화 끝날 때 호출.</summary>
    public void ResetToIdle()
    {
        clapPose = false;
        Facing = idleFacing;
        Show();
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

    private Sprite[] ClapFrames(Dir d)
    {
        if (d == Dir.Right && right != null && rightClap != null && rightClap.Length >= 2) return rightClap;
        return d == Dir.Up ? upClap : d == Dir.Down ? downClap : sideClap;
    }

    /// <summary>앞의 연출을 끊고 새 연출 시작 (의식이 연달아 와도 꼬이지 않게).</summary>
    private void Run(IEnumerator r)
    {
        if (routine != null) StopCoroutine(routine);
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
}