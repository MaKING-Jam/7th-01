// Hall 씬 전용. 씬에 둘 필요 없음: Hall 씬이 열리면 자동으로 생김 (A 씬을 안 건드리려고).
// v5 설득 연쇄: 이름 있는 주민 1명이 깨어날 때마다 일반 주민 2명도 같이 깨어남 (4명 다 깨우면 12명 전원).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 대청 주민들의 깨어남 연출. GameEvents.VillagerAwakened(이름 있는 주민 ID)를 듣고
/// 그 주민 + 아직 안 깨어난 일반 주민 2명을 주인공 쪽으로 고개 돌리게 함.
/// 일반 주민은 GameState에 따로 기록하지 않음 (계약 그대로, 탈출 조건은 이름 있는 주민만 셈).
/// </summary>
public class HallCrowd : MonoBehaviour
{
    public const string HallScene = "Hall";
    const int ExtrasPerNamed = 2;

    /// <summary>현재 Hall의 주민 관리. FinalClapController가 일반 주민 목록을 가져갈 때 사용.</summary>
    public static HallCrowd I { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded += (scene, mode) =>
        {
            if (scene.name != HallScene) return;
            new GameObject("[HallCrowd]").AddComponent<HallCrowd>();   // 씬 오브젝트라 씬이 바뀌면 같이 사라짐
        };
    }

    Villager[] villagers;
    Transform player;

    private void Awake() => I = this;

    private void OnDestroy()
    {
        if (I == this) I = null;
    }

    private void OnEnable() => GameEvents.VillagerAwakened += OnAwakened;
    private void OnDisable() => GameEvents.VillagerAwakened -= OnAwakened;

    private void Start()
    {
        Refresh();

        // 이미 깨어난 주민이 있으면(회의 도중 씬을 다시 불러온 경우 등) 바로 맞춰 둠
        int named = 0;
        foreach (var v in villagers)
        {
            if (!v.IsNamed || !IsAwakeInState(v.VillagerId)) continue;
            v.Awaken(LookTarget(v));
            named++;
        }
        AwakenExtras(named * ExtrasPerNamed, 0f);
    }

    private void OnAwakened(string id)
    {
        Refresh();
        foreach (var v in villagers)
            if (v.VillagerId == id) v.Awaken(LookTarget(v));

        // 일반 주민 2명이 조금 늦게 따라 고개를 듦
        if (id == "jeong" || id == "choi" || id == "park" || id == "han")
            AwakenExtras(ExtrasPerNamed, 0.4f);
    }

    private void AwakenExtras(int count, float delayStep)
    {
        var sleeping = SleepingExtras();
        for (int i = 0; i < count && sleeping.Count > 0; i++)
        {
            int pick = Random.Range(0, sleeping.Count);
            sleeping[pick].Awaken(LookTarget(sleeping[pick]), delayStep * (i + 1));
            sleeping.RemoveAt(pick);
        }
    }

    /// <summary>아직 안 깨어난 일반 주민 (마지막 박수에서 따라 치는 쪽).</summary>
    public List<Villager> SleepingExtras()
    {
        Refresh();
        var list = new List<Villager>();
        foreach (var v in villagers)
            if (v != null && v.isActiveAndEnabled && !v.IsNamed && !v.IsAwake) list.Add(v);
        return list;
    }

    /// <summary>깨어난 일반 주민 (마지막 박수에서 이장님에게서 고개 돌리는 쪽).</summary>
    public List<Villager> AwakeExtras()
    {
        Refresh();
        var list = new List<Villager>();
        foreach (var v in villagers)
            if (v != null && v.isActiveAndEnabled && !v.IsNamed && v.IsAwake) list.Add(v);
        // 찾는 순서가 매번 달라질 수 있어서 고정 (마지막 박수에서 2명씩 차례로 쓰니까)
        list.Sort((x, y) => x.GetInstanceID().CompareTo(y.GetInstanceID()));
        return list;
    }

    private void Refresh()
    {
        // 빈 방석(빠진 주민)이 있어서 매번 새로 찾음
        villagers = FindObjectsOfType<Villager>();
        if (player == null)
        {
            var pc = FindObjectOfType<PlayerController>();
            if (pc != null) player = pc.transform;
        }
    }

    private Vector3 LookTarget(Villager v)
    {
        if (player != null) return player.position;
        // 플레이어가 없으면 화면 아래쪽(관객 쪽)을 봄
        return v.transform.position + Vector3.down;
    }

    private static bool IsAwakeInState(string id)
    {
        foreach (var a in GameState.I.Awakened)
            if (a == id) return true;
        return false;
    }
}
