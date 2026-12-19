using System.Runtime.CompilerServices;
using UnityEngine;

[RequireComponent(typeof(PlayerController))]
[RequireComponent(typeof(SpriteRenderer))]
public class PlayerAnimation : MonoBehaviour
{
    [Header("이동 스프라이트")]
    [SerializeField] private Sprite[] downFrames = new Sprite[3];
    [SerializeField] private Sprite[] upFrames = new Sprite[3];
    [SerializeField] private Sprite[] sideFrames = new Sprite[3];

    [Header("박수 스프라이트")]
    [SerializeField] private Sprite[] downClapFrames = new Sprite[2];
    [SerializeField] private Sprite[] upClapFrames = new Sprite[2];
    [SerializeField] private Sprite[] sideClapFrames = new Sprite[2];

    [Header("애니메이션 설정")]
    [SerializeField] private float walkFPS = 8f;
    [SerializeField] private float clapFrameTime = 0.12f;

    private PlayerController player;
    private SpriteRenderer spriteRenderer;

    private float walkTime;
    private float clapTime;
    private float lastMovedAt = float.NegativeInfinity;

    private bool wasWalking;
    private bool isClapping;

    private Dir lastFacing;

    private readonly int[] walkOrder = { 1, 0, 2, 0 };

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        spriteRenderer = GetComponent<SpriteRenderer>();

        lastFacing = player.Facing;
    }

    private void OnEnable()
    {
        GameEvents.RitualStarted += OnRitualStarted;
    }

    private void OnDisable()
    {
        GameEvents.RitualStarted -= OnRitualStarted;

        isClapping = false;
        wasWalking = false;
        walkTime = 0f;
        lastMovedAt = float.NegativeInfinity;
    }

    private void LateUpdate()
    {
        Dir facing = player.Facing;

        spriteRenderer.flipX = facing == Dir.Right;

        if (player.IsMoving)
        {
            lastMovedAt = Time.unscaledTime;
        }

        bool isWalking = Time.unscaledTime - lastMovedAt <= Time.fixedDeltaTime * 2f;

        if (isClapping)
        {
            int clapIndex = Mathf.FloorToInt(clapTime / Mathf.Max(0.01f, clapFrameTime));

            if(clapIndex < 2)
            {
                SetFrame(GetClapFrames(facing), clapIndex);

                clapTime += Time.deltaTime;

                return;
            }

            isClapping = false;
            walkTime = 0f;
        }

        if(facing != lastFacing || isWalking != wasWalking)
        {
            walkTime = 0f;
        }

        Sprite[] frames = GetWalkFrames(facing);

        if (isWalking)
        {
            int index = Mathf.FloorToInt(walkTime * walkFPS) % walkOrder.Length;

            SetFrame(frames, walkOrder[index]);

            walkTime += Time.deltaTime;
        }
        else
        {
            SetFrame(frames, 0);
            walkTime = 0f;
        }

        lastFacing = facing;
        wasWalking = isWalking;
    }

    private Sprite[] GetWalkFrames(Dir direction)
    {
        switch (direction)
        {
            case Dir.Up:
                return upFrames;
            case Dir.Down:
                return downFrames;
            case Dir.Left:
            case Dir.Right:
                return sideFrames;
            default:
                return downFrames;
        }
    }

    private Sprite[] GetClapFrames(Dir direction)
    {
        switch (direction)
        {
            case Dir.Up:
                return upClapFrames;
            case Dir.Down:
                return downClapFrames;
            case Dir.Left:
            case Dir.Right:
                return sideClapFrames;
            default:
                return downClapFrames;
        }
    }

    private void SetFrame(Sprite[] frames, int index)
    {
        if(frames == null || index < 0 || index >= frames.Length)
        {
            return;
        }

        if (frames[index] != null)
        {
            spriteRenderer.sprite = frames[index];
        }
    }

    public void PlayClap()
    {
        isClapping = true;
        clapTime = 0f;
    }

    private void OnRitualStarted(Landmark landmark)
    {
        lastMovedAt = float.NegativeInfinity;
        wasWalking = false;
        walkTime = 0f;
    }
}
