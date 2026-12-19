// 위치: Assets/_Project/Scripts/UI/GameOverController.cs
// HUD 프리팹 최상위(Canvas)에 붙인다.

using UnityEngine;

/// <summary>
/// 의심 100 → "붙잡혔다…" 화면 → Z → 체크포인트에서 다시 (의심 50으로 리셋).
/// 체크포인트를 아직 안 밟았으면 씬 시작 위치에서 다시.
/// </summary>
// 다른 스크립트보다 늦게 실행 → Z를 누른 그 프레임에 A의 조사(Z)가 잠금 풀린 걸 보고 같이 실행되는 일 방지
[DefaultExecutionOrder(100)]
public class GameOverController : MonoBehaviour
{
    [SerializeField] private GameObject panel;          // 게임오버 화면 (평소엔 꺼 둠)
    [SerializeField] private int resetSuspicion = 50;   // 복귀 후 의심 값

    private PlayerController player;
    private Vector2 startPosition;
    private bool showing;

    private void Awake()
    {
        panel.SetActive(false);
    }

    private void Start()
    {
        player = FindObjectOfType<PlayerController>();
        if (player != null) startPosition = player.transform.position;
    }

    private void OnEnable()
    {
        GameEvents.Caught += OnCaught;
    }

    private void OnDisable()
    {
        GameEvents.Caught -= OnCaught;
    }

    private void OnCaught()
    {
        showing = true;
        panel.SetActive(true);
        GameState.I.InputLocked = true;   // 이동·조사·의식 타이머 전부 멈춤
    }

    private void Update()
    {
        if (!showing) return;

        // 게임오버 화면에서는 Z = 다시 하기 (평소 Z 입력은 InputLocked로 막혀 있음)
        if (Input.GetKeyDown(KeyCode.Z)) Retry();
    }

    private void Retry()
    {
        showing = false;
        panel.SetActive(false);

        // 3일차 토론 중 오답으로 붙잡혔을 때 대청 밖 체크포인트로 순간이동하지 않는다.
        bool inDebate = GameState.I.Day == 3 && DayMeetingController.I != null && DayMeetingController.I.IsRunning;
        if (player != null && !inDebate)
        {
            Vector2 pos = Checkpoint.HasPosition ? Checkpoint.LastPosition : startPosition;

            // Rigidbody2D가 있으면 transform만 바꾸면 물리가 다시 되돌릴 수 있어서 둘 다 옮김
            var rb = player.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.position = pos;
                rb.velocity = Vector2.zero;
            }
            player.transform.position = pos;
        }

        GameState.I.SetSuspicion(resetSuspicion);   // Caught는 다시 안 나감
        GameState.I.InputLocked = false;
    }
}