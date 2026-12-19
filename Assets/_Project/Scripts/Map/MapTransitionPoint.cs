using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class MapTransitionPoint : MonoBehaviour
{
    [Header("목적지 설정")]
    [SerializeField] private GameObject destinationArea;
    [SerializeField] private Vector2 destinationPosition;
    [SerializeField] private Transform spawnPoint;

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

        MapTransitionManager.I.MoveTo(player, destinationArea, destinationPosition, spawnPoint);
    }
}