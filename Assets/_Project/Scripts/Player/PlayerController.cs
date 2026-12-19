using UnityEngine;
using UnityEngine.UIElements;

[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(Rigidbody2D))] //필수 컴포넌트
public class PlayerController : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 3.75f;
    [SerializeField] private float holdThreshold = 0.3f; //방향키 짧게 누르는 것과 길게 누르는 것 구분 기준 시간

    private Rigidbody2D rb;
    private Vector2 moveDirection; //이동 방향
    private Vector2 lastPosition; //이전 프레임의 플레이어 위치

    private bool ritualActive; //박수 의식 여부
    private bool wasHeld; //직전까지 방향키를 누르고 있었는지 여부
    private Dir heldDirection; //현재 누른 방향키
    private float heldSince; //방향키를 누르기 시작한 시간

    //코드 계약 부분
    public Dir Facing { get; private set; } = Dir.Down;
    public bool IsMoving { get; private set; }
    public bool MovementLocked { get; set; }

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        lastPosition = rb.position;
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

        moveDirection = Vector2.zero;
        IsMoving = false;
        rb.velocity = Vector2.zero;
    }

    void Update()
    {
        IsMoving = (rb.position - lastPosition).sqrMagnitude > 0.000001f;
        lastPosition = rb.position;
        moveDirection = Vector2.zero;

        if(GameState.I != null && GameState.I.InputLocked)
        {
            wasHeld = false;

            return;
        }

        if (!ritualActive && (MovementLocked || (GameState.I != null && GameState.I.InDialogue) || (ClueInventoryUI.I != null && ClueInventoryUI.I.IsSelecting)))
        {
            wasHeld = false;

            return;
        }

        if (!TryGetDirection(out Dir direction))
        {
            wasHeld = false;

            return;
        }

        Facing = direction;

        if(!wasHeld || heldDirection != direction)
        {
            wasHeld = true;
            heldDirection = direction;
            heldSince = Time.unscaledTime;
        }

        if(ritualActive && Time.unscaledTime - heldSince < holdThreshold)
        {
            return;
        }

        moveDirection = GetDirectionVector(direction);
    }

    private void FixedUpdate()
    {
        rb.velocity = moveDirection * moveSpeed;
    }

    private bool TryGetDirection(out Dir direction)
    {
        if (Input.GetKeyDown(KeyCode.UpArrow))
        {
            direction = Dir.Up;
        }
        else if (Input.GetKeyDown(KeyCode.DownArrow))
        {
            direction = Dir.Down;
        }
        else if (Input.GetKeyDown(KeyCode.LeftArrow))
        {
            direction = Dir.Left;
        }
        else if (Input.GetKeyDown(KeyCode.RightArrow))
        {
            direction = Dir.Right;
        }
        else if(Facing == Dir.Up && Input.GetKey(KeyCode.UpArrow))
        {
            direction = Dir.Up;
        }
        else if(Facing == Dir.Down && Input.GetKey(KeyCode.DownArrow))
        {
            direction = Dir.Down;
        }
        else if(Facing == Dir.Left && Input.GetKey(KeyCode.LeftArrow))
        {
            direction = Dir.Left;
        }
        else if(Facing == Dir.Right && Input.GetKey(KeyCode.RightArrow))
        {
            direction = Dir.Right;
        }
        else if (Input.GetKey(KeyCode.UpArrow))
        {
            direction = Dir.Up;
        }
        else if (Input.GetKey(KeyCode.DownArrow))
        {
            direction = Dir.Down;
        }
        else if (Input.GetKey(KeyCode.LeftArrow))
        {
            direction = Dir.Left;
        }
        else if (Input.GetKey(KeyCode.RightArrow))
        {
            direction= Dir.Right;
        }
        else
        {
            direction = Facing;

            return false;
        }

        return true;
    }

    private Vector2 GetDirectionVector(Dir direction)
    {
        switch (direction)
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
                return Vector2.zero;
        }
    }

    private void OnRitualStarted(Landmark landmark)
    {
        ritualActive = true;
        wasHeld = false;
        moveDirection = Vector2.zero;
        rb.velocity = Vector2.zero;
        lastPosition = rb.position;
        IsMoving = false;
    }

    private void OnRitualEnded(bool success)
    {
        ritualActive = false;
        wasHeld = false;
    }
}
