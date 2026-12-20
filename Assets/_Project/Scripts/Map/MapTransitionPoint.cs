using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class MapTransitionPoint : MonoBehaviour
{
    [Header("목적지 설정")]
    [SerializeField] private GameObject destinationArea;
    [SerializeField] private Vector2 destinationPosition;
    [SerializeField] private Transform spawnPoint;

    public GameObject DestinationArea => destinationArea;
    public bool HasSpawnPoint => spawnPoint != null;
    public Transform SpawnPoint => spawnPoint; // 이장님도 기존 방 입구 위치를 읽어 사용

    // 강제 퇴장 이벤트도 문에 이미 설정된 목적지와 스폰 위치를 그대로 사용한다.
    public bool TryMovePlayer(PlayerController player)
    {
        var map = MapTransitionManager.I;
        return map != null && map.TryMoveTo(player, destinationArea, destinationPosition, spawnPoint);
    }

    private void Awake()
    {
        GetComponent<BoxCollider2D>().isTrigger = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        PlayerController player = other.GetComponentInParent<PlayerController>();

        if (player == null)
        {
            return;
        }

        if (MapTransitionManager.I == null)
        {
            return;
        }

        TryMovePlayer(player);
    }
}