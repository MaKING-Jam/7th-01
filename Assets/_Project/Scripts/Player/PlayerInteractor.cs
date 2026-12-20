using UnityEngine;

[RequireComponent(typeof(PlayerController))]
public class PlayerInteractor : MonoBehaviour
{
    [SerializeField] private float interactDistance = 1.2f;
    [SerializeField] private LayerMask interactionMask;
    [SerializeField] private float interactRadius = 0.25f;

    private PlayerController player;
    private bool ritualActive;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
    }

    private void OnEnable()
    {
        GameEvents.RitualStarted += OnRitualStarted;
        GameEvents.RitualEnded += OnRitualEnded;
    }

    private void OnDisable()
    {
        GameEvents.RitualStarted -= OnRitualStarted;
        GameEvents.RitualEnded -= OnRitualEnded;
    }

    void Update()
    {
        // 3일차 회의의 Z는 토론/대사 전용. 근처 조사 대상을 열지 않는다.
        if (GameState.I != null && GameState.I.Day == 3 &&
            DayMeetingController.I != null && DayMeetingController.I.IsRunning) return;

        if (ClueInventoryUI.I != null && ClueInventoryUI.I.IsSelecting)
        {
            return;
        }

        if (ritualActive)
        {
            return;
        }

        if(GameState.I != null && (GameState.I.InDialogue || GameState.I.InputLocked))
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.Z))
        {
            TryInteract();
        }
    }

    private void TryInteract()
    {
        Vector2 direction = GetFacingVector();

        RaycastHit2D hit = Physics2D.CircleCast(transform.position, interactRadius, direction, interactDistance, interactionMask);

        if (hit.collider == null)
        {
            return;
        }

        Interactable target = hit.collider.GetComponentInParent<Interactable>();

        if (target != null)
        {
            target.Interact();
        }
    }

    private Vector2 GetFacingVector()
    {
        switch (player.Facing)
        {
            case Dir.Up:
                return Vector2.up;
            case Dir.Down:
                return Vector2.down;
            case Dir.Left:
                return Vector2.left;
            case Dir.Right:
                return Vector2.right;
            default:
                return Vector2.down;
        }
    }

    private void OnRitualStarted(Landmark landmark)
    {
        ritualActive = true;
    }

    private void OnRitualEnded(bool success)
    {
        ritualActive = false;
    }
}
