// 기존 Village GameOver 프리팹을 그대로 사용한다. 480x270 원본 이미지는
// Resources/GameOver에서 로드하여 기존 패널 위에 표시한다.
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 의심 100 → 감은 눈 + 붙잡혔다 화면으로 페이드인 → 다시 하기 →
/// 뜬 눈으로 즉시 전환 → 2초 정지 → 암전 중 기존 체크포인트 복귀 → 페이드인.
/// </summary>
[DefaultExecutionOrder(100)]
public class GameOverController : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private int resetSuspicion = 50;
    [SerializeField] private float fadeSeconds = 0.65f;
    [SerializeField] private float openedEyesSeconds = 2f;

    private PlayerController player;
    private Vector2 startPosition;
    private bool showing;
    private bool ready;
    private CanvasGroup panelGroup;
    private GameObject artwork;
    private Image background;
    private Image caughtText;
    private Image black;
    private Button retryButton;
    private TMP_Text fallbackTitle;
    private Sprite closedEyes;
    private Sprite openedEyes;
    private GameState state;

    private void Awake()
    {
        if (panel == null)
        {
            Debug.LogError("[GameOver] 기존 GameOverPanel 연결 없음.", this);
            enabled = false;
            return;
        }

        PrepareArtwork();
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
        // 씬이나 패널이 종료되면 진행 중인 연출이 남지 않도록 정리.
        if (!showing) return;
        StopAllCoroutines();
        showing = ready = false;
        if (panel != null) panel.SetActive(false);
        if (state != null) state.InputLocked = false;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static Image CreateImage(string name, Transform parent, Sprite sprite)
    {
        var rect = CreateRect(name, parent);
        var img = rect.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = Color.white;
        img.raycastTarget = false;
        return img;
    }

    private static void Center(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private void PrepareArtwork()
    {
        closedEyes = Resources.Load<Sprite>("GameOver/BG_GameOver_transition");
        openedEyes = Resources.Load<Sprite>("GameOver/BG_GameOver");
        var titleArt = Resources.Load<Sprite>("GameOver/Text_GameOver");
        if (closedEyes == null || openedEyes == null || titleArt == null)
            Debug.LogWarning("[GameOver] 원본 이미지 일부 누락. 기존 텍스트를 대체 표시합니다.", this);

        // 기존 Canvas를 다른 HUD/붉은 효과 위에 둔다.
        var canvas = GetComponentInParent<Canvas>();
        if (canvas != null)
        {
            canvas.overrideSorting = true;
            canvas.sortingOrder = 32000;
        }

        panelGroup = panel.GetComponent<CanvasGroup>() ?? panel.AddComponent<CanvasGroup>();
        panelGroup.interactable = true;
        panelGroup.blocksRaycasts = true;
        var panelImage = panel.GetComponent<Image>();
        if (panelImage == null) panelImage = panel.AddComponent<Image>();
        panelImage.color = Color.black;
        panelImage.raycastTarget = true;

        // 프리팹의 갈무리 TMP 두 개를 재사용한다(임시 타이틀은 그림으로 교체).
        var oldLabels = panel.GetComponentsInChildren<TMP_Text>(true);
        foreach (var label in oldLabels) label.gameObject.SetActive(false);

        var artRect = CreateRect("GameOverArtwork", panel.transform);
        artwork = artRect.gameObject;
        var fitter = artwork.AddComponent<AspectRatioFitter>();
        fitter.aspectRatio = 480f / 270f;
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        background = CreateImage("Eyes", artRect, closedEyes);
        background.enabled = closedEyes != null;
        caughtText = CreateImage("CaughtText", artRect, titleArt);
        caughtText.enabled = titleArt != null;

        fallbackTitle = oldLabels.Length >= 2 ? oldLabels[0] : null;
        if (fallbackTitle != null)
        {
            fallbackTitle.transform.SetParent(artRect, false);
            Center(fallbackTitle.rectTransform, new Vector2(0f, 27f), new Vector2(120f, 30f));
            fallbackTitle.text = "붙잡혔다...";
            fallbackTitle.color = GameTextPalette.Red;
            fallbackTitle.gameObject.SetActive(titleArt == null);
        }

        TMP_Text retryLabel;
        if (oldLabels.Length > 0)
            retryLabel = oldLabels[oldLabels.Length - 1];
        else
            retryLabel = CreateRect("Retry", artRect).gameObject.AddComponent<TextMeshProUGUI>();

        retryLabel.transform.SetParent(artRect, false);
        Center(retryLabel.rectTransform, new Vector2(0f, -12f), new Vector2(84f, 24f));
        retryLabel.gameObject.name = "RetryButton";
        retryLabel.text = "Z 다시 하기";
        retryLabel.fontSize = 11f;
        retryLabel.enableAutoSizing = false;
        retryLabel.alignment = TextAlignmentOptions.Center;
        retryLabel.color = GameTextPalette.White;
        retryLabel.raycastTarget = true;
        retryLabel.gameObject.SetActive(true);

        retryButton = retryLabel.GetComponent<Button>() ?? retryLabel.gameObject.AddComponent<Button>();
        retryButton.targetGraphic = retryLabel;
        var colors = retryButton.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = GameTextPalette.LightBlueGray;
        colors.pressedColor = GameTextPalette.BlueGray;
        colors.selectedColor = Color.white;
        colors.disabledColor = Color.white;
        retryButton.colors = colors;
        retryButton.onClick.AddListener(Retry);
        retryButton.interactable = false;

        // 암전은 화면 전체에 적용한다(480x270 그림 바깥도 포함).
        black = CreateImage("ReturnFade", panel.transform, null);
        black.color = new Color(0f, 0f, 0f, 0f);
        black.transform.SetAsLastSibling();
    }

    private void OnCaught()
    {
        if (showing || panelGroup == null || GameState.I == null) return;
        state = GameState.I;
        showing = true;
        ready = false;
        state.InputLocked = true;

        artwork.SetActive(true);
        background.sprite = closedEyes != null ? closedEyes : openedEyes;
        background.enabled = background.sprite != null;
        caughtText.enabled = caughtText.sprite != null;
        if (fallbackTitle != null) fallbackTitle.gameObject.SetActive(caughtText.sprite == null);
        retryButton.gameObject.SetActive(true);
        retryButton.interactable = false;
        black.color = Color.clear;
        panelGroup.alpha = 0f;
        panel.SetActive(true);
        StartCoroutine(ShowCaught());
    }

    private IEnumerator ShowCaught()
    {
        yield return Fade(0f, 1f, value => panelGroup.alpha = value);
        ready = true;
        retryButton.interactable = true;
    }

    private void Update()
    {
        if (!ready) return;
        if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Return) ||
            Input.GetKeyDown(KeyCode.KeypadEnter))
            Retry();
    }

    private void Retry()
    {
        if (!showing || !ready) return;
        ready = false;   // 버튼 및 키 입력 중복 방지
        retryButton.interactable = false;
        retryButton.gameObject.SetActive(false);
        caughtText.enabled = false;
        if (fallbackTitle != null) fallbackTitle.gameObject.SetActive(false);

        // 페이드 없이 같은 프레임에 눈을 뜬 이미지로 전환한다.
        background.sprite = openedEyes != null ? openedEyes : closedEyes;
        background.enabled = background.sprite != null;
        StartCoroutine(ReturnAfterOpeningEyes());
    }

    private IEnumerator ReturnAfterOpeningEyes()
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0f, openedEyesSeconds));
        yield return Fade(0f, 1f, value => black.color = new Color(0f, 0f, 0f, value));

        // 완전히 암전된 시점에만 기존 복귀 위치/의심도를 갱신한다.
        RestoreCheckpoint();
        artwork.SetActive(false);
        // 패널 자체가 검정이므로 이 시점에 암전용 레이어를 지워도 번쩍이지 않는다.
        black.color = Color.clear;
        yield return Fade(1f, 0f, value => panelGroup.alpha = value);

        showing = false;
        panel.SetActive(false);
        if (state != null) state.InputLocked = false;
        state = null;
    }

    private IEnumerator Fade(float from, float to, System.Action<float> apply)
    {
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, fadeSeconds);
        apply(from);
        while (elapsed < duration)
        {
            yield return null;
            elapsed += Time.unscaledDeltaTime;
            apply(Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration)));
        }
        apply(to);
    }

    private void RestoreCheckpoint()
    {
        if (state == null) return;
        // 원래 토론 중 재시도는 대청 안에서 그대로 진행하는 규칙을 유지한다.
        bool inDebate = state.Day == 3 && DayMeetingController.I != null &&
            DayMeetingController.I.IsRunning;
        if (player != null && !inDebate)
        {
            Vector2 pos = Checkpoint.HasPosition ? Checkpoint.LastPosition : startPosition;
            var rb = player.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.position = pos;
                rb.velocity = Vector2.zero;
            }
            player.transform.position = pos;
        }
        state.SetSuspicion(resetSuspicion);
    }
}
