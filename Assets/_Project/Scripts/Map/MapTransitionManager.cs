using System.Collections;
using UnityEngine;

public class MapTransitionManager : MonoBehaviour
{
    public static MapTransitionManager I { get; private set; }

    [SerializeField] private GameObject outsideArea;

    [Header("전환 설정")]
    [SerializeField] private CanvasGroup fadePanel;
    [SerializeField] private GameObject currentArea;
    [SerializeField] private float fadeDuration = 0.2f;

    public GameObject CurrentArea => currentArea;

    public bool IsIndoors => currentArea != null && (outsideArea != null ? currentArea != outsideArea : currentArea.name != "Outside");

    private bool isTransitioning;
    public bool IsTransitioning => isTransitioning;

    private void Awake()
    {
        I = this;

        if (fadePanel != null)
        {
            fadePanel.alpha = 0f;
            fadePanel.blocksRaycasts = false;
        }
        else Debug.LogError("[Map] FadePanel 연결 누락.");

        if (currentArea != null)
        {
            currentArea.SetActive(true);
        }
    }

    // 기존 출입문/오프닝의 4인자 호출과 회의의 6인자 호출을 모두 지원.
    public void MoveTo(PlayerController player, GameObject destinationArea, Vector2 destinationPosition,
        Transform spawnPoint, bool meetingTransition = false, System.Action onBlack = null)
    {
        TryMoveTo(player, destinationArea, destinationPosition, spawnPoint, meetingTransition, onBlack);
    }

    // 이장님 퇴장 및 회의 전환이 실제로 시작됐는지 확인.
    public bool TryMoveTo(PlayerController player, GameObject destinationArea, Vector2 destinationPosition,
        Transform spawnPoint, bool meetingTransition = false, System.Action onBlack = null)
    {
        if (!meetingTransition && DayMeetingController.I != null && DayMeetingController.I.IsRunning)
            return false;

        if (isTransitioning || player == null || destinationArea == null || !isActiveAndEnabled || fadePanel == null)
            return false;

        if (GameState.I == null || GameState.I.InputLocked || GameState.I.InDialogue)
            return false;

        if (RitualManager.I != null && RitualManager.I.IsActive)
            return false;

        if (destinationArea != currentArea && spawnPoint == null)
        {
            Debug.LogWarning("SpawnPoint를 설정해주세요.");
            return false;
        }

        if (player.GetComponent<Rigidbody2D>() == null)
            return false;

        StartCoroutine(TransitionRoutine(player, destinationArea, destinationPosition, spawnPoint, onBlack, meetingTransition));
        return true;
    }

    // 새 씬을 불러온 직후 완전 암전 상태에서만 사용. 페이드/회의/의식 잠금과 무관하게 복구한다.
    public bool RestoreDayStart(PlayerController player, string areaName, Vector3 areaPosition, Vector3 playerPosition)
    {
        if (player == null || string.IsNullOrEmpty(areaName) || isTransitioning) return false;
        GameObject area = null;
        foreach (var root in gameObject.scene.GetRootGameObjects())
            if (root.name == areaName) { area = root; break; }

        if (area == null) return false;
        var rb = player.GetComponent<Rigidbody2D>();
        if (rb == null) return false;

        if (currentArea != null && currentArea != area) currentArea.SetActive(false);
        area.transform.position = areaPosition;
        area.SetActive(true);
        currentArea = area;
        rb.velocity = Vector2.zero;
        rb.position = playerPosition;
        player.transform.position = playerPosition;
        Physics2D.SyncTransforms();
        return true;
    }

    private IEnumerator TransitionRoutine(PlayerController player, GameObject destinationArea, Vector2 destinationPosition, Transform spawnPoint, System.Action onBlack, bool meetingTransition)
    {
        isTransitioning = true;
        GameState.I.InputLocked = true;
        fadePanel.blocksRaycasts = true;

        // 대청 회의 전환만 길게: 일반 문 출입의 빠른 페이드는 그대로 유지.
        float duration = meetingTransition ? Mathf.Max(fadeDuration, 0.85f) : fadeDuration;
        yield return StartCoroutine(Fade(0f, 1f, duration, meetingTransition));

        // 콜백 쪽의 연출 오류 때문에 입력/암전 잠금이 영구히 남지 않게 처리.
        try { onBlack?.Invoke(); }
        catch (System.Exception e) { Debug.LogException(e); }

        bool sameArea = currentArea == destinationArea;

        Vector2 oldPosition = destinationArea.transform.position;

        destinationArea.transform.position = new Vector3(destinationPosition.x, destinationPosition.y, destinationArea.transform.position.z);

        if (!sameArea)
        {
            if (currentArea != null)
            {
                currentArea.SetActive(false);
            }

            destinationArea.SetActive(true);
            currentArea = destinationArea;
        }

        Rigidbody2D rb = player.GetComponent<Rigidbody2D>();

        rb.velocity = Vector2.zero;

        if (spawnPoint != null)
        {
            rb.position = spawnPoint.position;
        }
        else if (sameArea)
        {
            Vector2 offset = destinationPosition - oldPosition;

            rb.position += offset;
        }

        Physics2D.SyncTransforms();

        // 이동 직후 카메라가 목적지에 정착할 시간을 확보하고 밝아지게 한다.
        if (meetingTransition) yield return new WaitForSecondsRealtime(0.25f);
        yield return StartCoroutine(Fade(1f, 0f, duration, meetingTransition));

        fadePanel.blocksRaycasts = false;
        GameState.I.InputLocked = false;
        isTransitioning = false;
    }

    private IEnumerator Fade(float start, float end, float duration, bool smooth)
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;

            float progress = Mathf.Clamp01(elapsed / duration);
            if (smooth) progress = Mathf.SmoothStep(0f, 1f, progress);
            fadePanel.alpha = Mathf.Lerp(start, end, progress);

            yield return null;
        }

        fadePanel.alpha = end;
    }

    private void OnDestroy()
    {
        if (I == this)
        {
            if (isTransitioning && GameState.I != null)
            {
                GameState.I.InputLocked = false;
            }

            I = null;
        }
    }

    
}