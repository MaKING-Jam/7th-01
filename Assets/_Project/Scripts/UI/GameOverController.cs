// 기존 Village GameOver 프리팹을 그대로 사용한다. 480x270 원본 이미지는
// Resources/GameOver에서 로드하여 기존 패널 위에 표시한다.
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// 의심 100 → 감은 눈 + 붙잡혔다 화면으로 페이드인 → 다시 하기 →
/// 뜬 눈으로 즉시 전환 → 2초 정지 → 암전 중 해당 일차 시작 상태 복귀 → 페이드인.
/// </summary>
[DefaultExecutionOrder(100)]
public class GameOverController : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private float fadeSeconds = 0.65f;
    [SerializeField] private float openedEyesSeconds = 2f;

    private bool initialized;
    private bool reloadStarted;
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

    // Village를 합치는 과정에서 GameOver 프리팹 배치가 빠져도 동일한 게임오버를 보장한다.
    // 기존 정상 프리팹이 있으면 그대로 사용하고, 없을 때만 런타임 Canvas를 생성한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneFallback()
    {
        SceneManager.sceneLoaded -= EnsureVillageController;
        SceneManager.sceneLoaded += EnsureVillageController;
    }

    private static void EnsureVillageController(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Village") return;
        EnsureAvailable(scene);
    }

    // GameState의 100 판정에서 직접 호출한다. sceneLoaded나 Caught 구독 누락에 의존하지 않는다.
    public static void ShowForCaught()
    {
        var gs = GameState.I;
        var scene = SceneManager.GetActiveScene();
        if (gs == null || gs.DayRetryInProgress || gs.Suspicion < GameState.MaxSuspicion ||
            scene.name != "Village" || !scene.isLoaded) return;
        var controller = EnsureAvailable(scene);
        if (controller != null) controller.OnCaught();
    }

    private static GameOverController EnsureAvailable(Scene scene)
    {
        foreach (var existing in FindObjectsOfType<GameOverController>(true))
            if (existing.gameObject.scene == scene && existing.isActiveAndEnabled &&
                existing.initialized) return existing;

        // 원본 프리팹은 기존 Prefabs 폴더에 유지. Resources에는 참조 에셋만 둔다.
        var prefab = GameOverPrefabReference.LoadPrefab();
        if (prefab != null)
        {
            var instance = Instantiate(prefab);
            instance.name = "[GameOver]";
            if (instance.scene != scene) SceneManager.MoveGameObjectToScene(instance, scene);
            var existing = instance.GetComponent<GameOverController>();
            if (existing != null && existing.isActiveAndEnabled && existing.initialized)
                return existing;

            Debug.LogWarning("[GameOver] 원본 프리팹 초기화 실패 → 임시 Canvas로 복구.");
            instance.SetActive(false);
            Destroy(instance);
        }

        // 원본 레퍼런스나 프리팹이 끊긴 경우에도 이미지와 재시도 UI를 생성한다.
        var root = new GameObject("[GameOver]", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        if (root.scene != scene) SceneManager.MoveGameObjectToScene(root, scene);
        root.SetActive(false);
        root.layer = 5;
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480f, 270f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

        var panel = CreateRect("GameOverPanel", root.transform);
        var font = DialogueSystem.I != null ? DialogueSystem.I.BodyFont : null;
        // PrepareArtwork에서 프리팹의 라벨처럼 재사용 (그림 누락 시 제목 대체 + 다시 하기).
        foreach (string name in new[] { "FallbackTitle", "RetryLabel" })
        {
            var label = CreateRect(name, panel).gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
        }

        var controller = root.AddComponent<GameOverController>();
        controller.panel = panel.gameObject;
        root.SetActive(true);  // panel 연결을 마친 뒤 Awake/OnEnable 실행
        if (controller.initialized && controller.isActiveAndEnabled) return controller;

        root.SetActive(false);
        Destroy(root);
        Debug.LogError("[GameOver] 게임오버 UI 초기화 실패.");
        return null;
    }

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
        initialized = panelGroup != null && artwork != null && background != null &&
            caughtText != null && retryButton != null && black != null;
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
        if (state != null && !reloadStarted) state.EndDayRetry();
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
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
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
        if (showing || !initialized || GameState.I == null || GameState.I.DayRetryInProgress ||
            GameState.I.Suspicion < GameState.MaxSuspicion) return;
        state = GameState.I;
        ready = false;
        reloadStarted = false;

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
        // UI 활성화가 끝난 뒤에만 재시도 상태를 켠다. 초기화 오류가 입력 잠금만 남기지 않게.
        showing = true;
        state.BeginDayRetry();
        Debug.Log($"[GameOver] {state.Day}일차 의심도 {state.Suspicion}: 게임오버 화면 표시.");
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
        // Caught 이벤트가 구독 전 발생했거나 의심도가 직접 100으로 설정됐어도
        // 게임오버를 놓치지 않도록 현재 값도 검사한다.
        var current = GameState.I;
        if (!showing && current != null && !current.DayRetryInProgress &&
            current.Suspicion >= GameState.MaxSuspicion)
            OnCaught();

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

        // 대화/회의/토론/의식의 코루틴과 맵/NPC 상태를 전부 초기화하려고
        // Village를 새로 로드한다. GameState는 씬을 넘겨 유지되는 체크포인트를 복구한다.
        if (state == null || !state.RestoreDayStart())
        {
            Debug.LogError("[DayRetry] 일차 시작 상태가 저장되지 않았습니다.");
            if (state != null) state.EndDayRetry();
            showing = false;
            panel.SetActive(false);
            yield break;
        }

        reloadStarted = true;
        // 이 컴포넌트는 씬과 함께 제거된다. 별도 검은 화면과 코루틴은
        // DontDestroyOnLoad인 GameState에 맡겨 로딩 전후 페이드가 끊기지 않도록 한다.
        state.StartCoroutine(ReloadDay(state, Mathf.Max(0.01f, fadeSeconds)));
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

    private static IEnumerator ReloadDay(GameState gs, float seconds)
    {
        var root = new GameObject("[DayRetryFade]", typeof(RectTransform), typeof(Canvas));
        root.layer = 5;
        DontDestroyOnLoad(root);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32767;
        var overlay = CreateImage("Black", root.transform, null);
        overlay.color = Color.black;
        overlay.raycastTarget = true;

        AudioManager.I?.SetWalking(false);
        AudioManager.I?.StopAmbience(0f);
        AudioManager.I?.StopBgm();

        // sceneLoaded는 Awake/OnEnable 이후, Start 이전에 호출된다. 주민의 배회 기준점도
        // 복원된 맵 좌표를 기준으로 초기화하도록 이 시점에 플레이어/맵을 배치한다.
        void RestoreSpawn(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "Village") gs.RestoreDayStartLocation();
        }
        SceneManager.sceneLoaded += RestoreSpawn;
        var load = SceneManager.LoadSceneAsync("Village", LoadSceneMode.Single);
        yield return load;
        SceneManager.sceneLoaded -= RestoreSpawn;
        // 새 씬의 Start에서 맵, 플레이어, 주민 수, HUD 등을 초기화할 때까지 암전.
        yield return null;

        float elapsed = 0f;
        while (elapsed < seconds)
        {
            yield return null;
            elapsed += Time.unscaledDeltaTime;
            overlay.color = new Color(0f, 0f, 0f, 1f - Mathf.Clamp01(elapsed / seconds));
        }

        gs.EndDayRetry();
        Destroy(root);
    }
}
