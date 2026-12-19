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

        fadePanel.alpha = 0f;
        fadePanel.blocksRaycasts = false;

        if (currentArea != null)
        {
            currentArea.SetActive(true);
        }
    }

    public void MoveTo(PlayerController player, GameObject destinationArea, Vector2 destinationPosition, Transform spawnPoint, bool meetingTransition = false, System.Action onBlack = null)
    {
        if (!meetingTransition && DayMeetingController.I != null && DayMeetingController.I.IsRunning)
        {
            return;
        }

        if (isTransitioning || player == null || destinationArea == null)
        {
            return;
        }

    // 이벤트에서 출입문 전환이 실제로 시작됐는지 확인할 수 있게 한다.
    public bool TryMoveTo(PlayerController player, GameObject destinationArea, Vector2 destinationPosition, Transform spawnPoint)
    {
        if (isTransitioning || player == null || destinationArea == null || !isActiveAndEnabled)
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

        StartCoroutine(TransitionRoutine(player, destinationArea, destinationPosition, spawnPoint, onBlack));
    }

    private IEnumerator TransitionRoutine(PlayerController player, GameObject destinationArea, Vector2 destinationPosition, Transform spawnPoint, System.Action onBlack)
    {
        isTransitioning = true;
        GameState.I.InputLocked = true;
        fadePanel.blocksRaycasts = true;

        yield return StartCoroutine(Fade(0f, 1f));

        onBlack?.Invoke();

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

        yield return StartCoroutine(Fade(1f, 0f));

        fadePanel.blocksRaycasts = false;
        GameState.I.InputLocked = false;
        isTransitioning = false;
    }

    private IEnumerator Fade(float start, float end)
    {
        float elapsed = 0f;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            fadePanel.alpha = Mathf.Lerp(start, end, Mathf.Clamp01(elapsed / fadeDuration));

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