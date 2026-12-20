// 씬에 둘 필요 없음: 게임 시작 시 자동 생성. 회의장(ChiefHall/MeetingActors)이 켜지면 그 주민들을 관리.
// 회의는 별도 Hall 씬이 아니라 Village 씬 안 이장님 집 대청에서 진행됨 (A의 DayMeetingController).
// v5 설득 연쇄: 이름 있는 주민 1명이 깨어날 때마다 일반 주민 2명도 같이 깨어남.

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 대청 주민 관리. MeetingActors 아래 그림 오브젝트마다 MeetingActor를 붙이고,
/// GameEvents.VillagerAwakened를 들어서 그 주민 + 일반 주민 2명을 주인공 쪽으로 고개 돌리게 함.
/// 일반 주민 깨어남은 GameState에 기록하지 않음 (계약 그대로, 탈출 조건은 이름 있는 주민만 셈).
/// </summary>
public class HallCrowd : MonoBehaviour
{
    const string ActorsName = "MeetingActors";
    const int ExtrasPerNamed = 2;

    /// <summary>항상 있음 (DontDestroyOnLoad). FinalClapController가 주민 목록을 가져갈 때 사용.</summary>
    public static HallCrowd I { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void AutoCreate()
    {
        var go = new GameObject("[HallCrowd]");
        DontDestroyOnLoad(go);
        go.AddComponent<HallCrowd>();
    }

    Transform actorsRoot;                 // 지금 씬의 MeetingActors (회의 때만 켜짐)
    readonly List<MeetingActor> actors = new List<MeetingActor>();
    bool wasActive;
    float findTimer;

    private void Awake() => I = this;
    private void OnDestroy() { if (I == this) I = null; }
    private void OnEnable()
    {
        GameEvents.VillagerAwakened += OnAwakened;
        RitualManager.Clapped += OnClapped;
    }

    private void OnDisable()
    {
        GameEvents.VillagerAwakened -= OnAwakened;
        RitualManager.Clapped -= OnClapped;
    }

    /// <summary>
    /// 대청 안 의식(1·2일차 삼박 마무리, 회의 중 의식)에서 "짝" 신호마다 이장님과 주민 전원이 같이 박수.
    /// 마지막 박수는 따라 치지 않는 게 핵심이라 FinalClapController가 직접 처리 (여기선 건너뜀).
    /// </summary>
    private void OnClapped(int index)
    {
        if (actorsRoot == null || !actorsRoot.gameObject.activeInHierarchy) return;   // 대청 밖(마을 의식)은 Villager가 처리
        if (FinalClapController.I != null && FinalClapController.I.IsRunning) return;

        foreach (var a in actors)
            if (a != null && a.isActiveAndEnabled && !a.HasLeft) a.PlayClapOnce();   // 이장님 포함
    }

    private void Update()
    {
        // 처음 켜진 회의장을 찾아 주민을 붙잡음 (씬이 바뀌면 actorsRoot가 사라져서 다시 찾음)
        if (actorsRoot == null)
        {
            findTimer -= Time.unscaledDeltaTime;
            if (findTimer > 0f) return;
            findTimer = 0.5f;   // 매 프레임 Find 하지 않게

            var go = GameObject.Find(ActorsName);   // 켜져 있을 때만 찾힘
            if (go == null) return;
            actorsRoot = go.transform;
            Collect();
            wasActive = false;
        }

        // 회의장이 켜지는 순간(회의 시작)마다 깨어난 상태를 맞춤
        bool active = actorsRoot.gameObject.activeInHierarchy;
        if (active && !wasActive) SyncFromState();
        wasActive = active;
    }

    /// <summary>MeetingActors 아래 그림 오브젝트마다 MeetingActor를 붙임 (이미 있으면 그대로).</summary>
    private void Collect()
    {
        actors.Clear();
        foreach (Transform child in actorsRoot)
        {
            if (child.GetComponent<SpriteRenderer>() == null) continue;
            var a = child.GetComponent<MeetingActor>() ?? child.gameObject.AddComponent<MeetingActor>();
            actors.Add(a);
        }
        Debug.Log($"[HallCrowd] 회의장 주민 {actors.Count}명 연결");
    }

    /// <summary>GameState에 이미 깨어난 주민이 있으면(다른 날 깨운 경우 등) 회의장 모습도 맞춤.</summary>
    private void SyncFromState()
    {
        if (GameState.I == null) return;
        int named = 0;
        foreach (var a in actors)
        {
            if (a == null || !a.IsNamed || !IsAwakeInState(a.Id)) continue;
            a.Awaken(PlayerPos(a));
            named++;
        }
        int already = 0;
        foreach (var a in actors) if (a != null && !a.IsNamed && !a.IsChief && a.IsAwake) already++;
        AwakenExtras(named * ExtrasPerNamed - already, 0f);
    }

    private void OnAwakened(string id)
    {
        if (actorsRoot == null || !actorsRoot.gameObject.activeInHierarchy) return;   // 회의장 밖이면 다음에 켜질 때 맞춤
        foreach (var a in actors)
            if (a != null && a.Id == id) a.Awaken(PlayerPos(a));

        if (id == "jeong" || id == "choi" || id == "park" || id == "han")
            AwakenExtras(ExtrasPerNamed, 0.4f);   // 일반 주민 2명이 조금 늦게 따라 고개를 듦
    }

    private void AwakenExtras(int count, float delayStep)
    {
        var sleeping = SleepingExtras();
        for (int i = 0; i < count && sleeping.Count > 0; i++)
        {
            int pick = Random.Range(0, sleeping.Count);
            sleeping[pick].Awaken(PlayerPos(sleeping[pick]), delayStep * (i + 1));
            sleeping.RemoveAt(pick);
        }
    }

    // ── FinalClapController가 쓰는 목록 ─────────────────────

    /// <summary>지금 회의장에 있는(켜진) 주민 전부. 이장님 제외.</summary>
    public List<MeetingActor> Present()
    {
        var list = new List<MeetingActor>();
        foreach (var a in actors)
            if (a != null && a.isActiveAndEnabled && !a.IsChief && !a.HasLeft) list.Add(a);
        list.Sort((x, y) => x.GetInstanceID().CompareTo(y.GetInstanceID()));   // 순서 고정 (2명씩 차례로 쓰니까)
        return list;
    }

    /// <summary>이름 있는 주민 찾기 (jeong/choi/park/han). 없거나 빠졌으면 null.</summary>
    public MeetingActor Find(string id)
    {
        foreach (var a in Present())
            if (a.Id == id) return a;
        return null;
    }

    /// <summary>아직 안 깨어난 일반 주민 (마지막 박수에서 따라 치는 쪽).</summary>
    public List<MeetingActor> SleepingExtras() => Present().FindAll(a => !a.IsNamed && !a.IsAwake);

    /// <summary>깨어난 일반 주민 (마지막 박수에서 이장님에게서 고개 돌리는 쪽).</summary>
    public List<MeetingActor> AwakeExtras() => Present().FindAll(a => !a.IsNamed && a.IsAwake);

    // ── 도우미 ───────────────────────────────────────────

    private Vector3 PlayerPos(MeetingActor a)
    {
        var pc = FindObjectOfType<PlayerController>();
        return pc != null ? pc.transform.position : a.transform.position + Vector3.down;
    }

    private static bool IsAwakeInState(string id)
    {
        foreach (var x in GameState.I.Awakened)
            if (x == id) return true;
        return false;
    }
}
