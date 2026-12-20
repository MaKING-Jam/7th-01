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
    private bool initializationFailed;
    private bool initializing;
    private bool emergencyMode;
    private Texture2D emergencyClosed, emergencyOpened, emergencyTitle;
    private float emergencyAlpha, emergencyBlack;
    private bool emergencyEyesOpened;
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
                existing.TryInitialize()) return existing;

        // 원본 프리팹은 기존 Prefabs 폴더에 유지. Resources에는 참조 에셋만 둔다.
        GameObject instance = null;
        try
        {
            var prefab = GameOverPrefabReference.LoadPrefab();
            if (prefab != null)
            {
                instance = Instantiate(prefab);
                instance.name = "[GameOver]";
                if (instance.scene != scene) SceneManager.MoveGameObjectToScene(instance, scene);
                var existing = instance.GetComponent<GameOverController>();
                // Awake 실행 타이밍에만 의존하지 않고 여기서도 직접 초기화한다.
                if (existing != null && existing.isActiveAndEnabled && existing.TryInitialize())
                    return existing;
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
        }
        if (instance != null)
        {
            instance.SetActive(false);
            Destroy(instance);
        }

        Debug.LogWarning("[GameOver] 원본 프리팹을 사용할 수 없음 → 독립 Canvas 준비.");
        GameObject root = null;
        try
        {
            root = new GameObject("[GameOver]", typeof(RectTransform), typeof(Canvas),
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

            var panelRect = CreateRect("GameOverPanel", root.transform);
            // 필수 UI 컴포넌트를 실제 생성하고 연결해 둔다.
            panelRect.gameObject.AddComponent<CanvasGroup>();
            panelRect.gameObject.AddComponent<Image>();
            var font = DialogueSystem.I != null ? DialogueSystem.I.BodyFont : null;
            foreach (string name in new[] { "FallbackTitle", "RetryLabel" })
            {
                var label = CreateRect(name, panelRect).gameObject.AddComponent<TextMeshProUGUI>();
                if (font != null) label.font = font;
            }

            var controller = root.AddComponent<GameOverController>();
            controller.panel = panelRect.gameObject;
            root.SetActive(true);
            if (controller.TryInitialize() && controller.isActiveAndEnabled) return controller;
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
        }
        if (root != null)
        {
            root.SetActive(false);
            Destroy(root);
        }

        // Canvas/TMP 문제 때문에 플레이어가 100에서 멈춘 채 화면이 없는 상황을 방지한다.
        // 원본 그림을 그대로 사용하는 IMGUI 긴급 표시 경로는 CanvasGroup/TMP/Button이 필요 없다.
        var emergency = new GameObject("[GameOver Emergency]");
        if (emergency.scene != scene) SceneManager.MoveGameObjectToScene(emergency, scene);
        var fallback = emergency.AddComponent<GameOverController>();
        fallback.InitializeEmergency();
        Debug.LogWarning("[GameOver] Canvas 초기화 실패 → 긴급 게임오버 그림 및 재시도 UI 사용.");
        return fallback;
    }

    private void Awake()
    {
        // 런타임 AddComponent 직후에는 panel이 아직 없을 수 있다.
        if (panel != null) TryInitialize();
    }

    private bool TryInitialize()
    {
        if (initialized) return true;
        if (initializing || initializationFailed || panel == null) return false;
        initializing = true;
        try
        {
            PrepareArtwork();
            panel.SetActive(false);
            initialized = panelGroup != null && artwork != null && background != null &&
                caughtText != null && retryButton != null && black != null;
            if (!initialized) Debug.LogWarning("[GameOver] Canvas 필수 컴포넌트 누락.", this);
            initializationFailed = !initialized;
            return initialized;
        }
        catch (System.Exception ex)
        {
            initializationFailed = true;
            if (panel != null) panel.SetActive(false);
            Debug.LogError("[GameOver] Canvas 초기화 중 예외 발생.", this);
            Debug.LogException(ex, this);
            return false;
        }
        finally { initializing = false; }
    }

    private static Texture2D LoadEmergencyTexture(string path)
    {
        try
        {
            var texture = Resources.Load<Texture2D>(path);
            if (texture != null) return texture;
            var sprite = Resources.Load<Sprite>(path);
            return sprite != null ? sprite.texture : null;
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            return null;
        }
    }

    private void InitializeEmergency()
    {
        emergencyMode = true;
        emergencyClosed = LoadEmergencyTexture("GameOver/BG_GameOver_transition");
        emergencyOpened = LoadEmergencyTexture("GameOver/BG_GameOver");
        emergencyTitle = LoadEmergencyTexture("GameOver/Text_GameOver");
        initialized = true;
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

        // Unity 오브젝트의 fake-null은 C# ??로 검사하면 실제 누락을 처리하지 못할 수 있다.
        panelGroup = panel.GetComponent<CanvasGroup>();
        if (panelGroup == null) panelGroup = panel.AddComponent<CanvasGroup>();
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

        retryButton = retryLabel.GetComponent<Button>();
        if (retryButton == null) retryButton = retryLabel.gameObject.AddComponent<Button>();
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

        if (!emergencyMode)
        {
            try
            {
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
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[GameOver] Canvas 표시 중 오류 → 긴급 표시로 전환.", this);
                Debug.LogException(ex, this);
                if (panel != null) panel.SetActive(false);
                InitializeEmergency();
            }
        }
        if (emergencyMode)
        {
            emergencyAlpha = 0f;
            emergencyBlack = 0f;
            emergencyEyesOpened = false;
        }
        // UI 활성화가 끝난 뒤에만 재시도 상태를 켠다. 초기화 오류가 입력 잠금만 남기지 않게.
        showing = true;
        state.BeginDayRetry();
        Debug.Log($"[GameOver] {state.Day}일차 의심도 {state.Suspicion}: 게임오버 화면 표시.");
        StartCoroutine(ShowCaught());
    }

    private IEnumerator ShowCaught()
    {
        yield return Fade(0f, 1f, value =>
        {
            if (emergencyMode) emergencyAlpha = value;
            else panelGroup.alpha = value;
        });
        ready = true;
        if (!emergencyMode && retryButton != null) retryButton.interactable = true;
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

    // 마지막 안전망: 기본 Unity GUI로 원본 480×270 그림을 비율 유지해 표시한다.
    // Z 키/클릭 모두 기존 Retry()를 사용하므로 감은 눈→뜬 눈→일차 복귀 순서는 동일하다.
    private void OnGUI()
    {
        if (!emergencyMode || !showing) return;

        var previousColor = GUI.color;
        var previousDepth = GUI.depth;
        GUI.depth = -10000;
        var screen = new Rect(0f, 0f, Screen.width, Screen.height);
        float scale = Mathf.Min(Screen.width / 480f, Screen.height / 270f);
        var rect = new Rect((Screen.width - 480f * scale) * 0.5f,
            (Screen.height - 270f * scale) * 0.5f, 480f * scale, 270f * scale);
        GUI.color = new Color(1f, 1f, 1f, emergencyAlpha);
        GUI.DrawTexture(screen, Texture2D.blackTexture);
        var eyes = emergencyEyesOpened
            ? (emergencyOpened != null ? emergencyOpened : emergencyClosed)
            : (emergencyClosed != null ? emergencyClosed : emergencyOpened);
        if (eyes != null) GUI.DrawTexture(rect, eyes, ScaleMode.StretchToFill, true);

        if (!emergencyEyesOpened)
        {
            if (emergencyTitle != null) GUI.DrawTexture(rect, emergencyTitle, ScaleMode.StretchToFill, true);
            else
            {
                var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter,
                    fontSize = Mathf.Max(16, Mathf.RoundToInt(16f * scale)) };
                GUI.Label(new Rect(rect.x, rect.y + 80f * scale, rect.width, 34f * scale), "CAUGHT", style);
            }

            if (ready)
            {
                var style = new GUIStyle(GUI.skin.button) { fontSize = Mathf.Max(12, Mathf.RoundToInt(11f * scale)) };
                var retryRect = new Rect(rect.center.x - 54f * scale,
                    rect.center.y, 108f * scale, 24f * scale);
                if (GUI.Button(retryRect, "Z / RETRY", style)) Retry();
            }
        }

        if (emergencyBlack > 0f)
        {
            GUI.color = new Color(1f, 1f, 1f, emergencyBlack);
            GUI.DrawTexture(screen, Texture2D.blackTexture);
        }
        GUI.color = previousColor;
        GUI.depth = previousDepth;
    }

    private void Retry()
    {
        if (!showing || !ready) return;
        ready = false;   // 버튼 및 키 입력 중복 방지
        if (emergencyMode)
            emergencyEyesOpened = true;
        else
        {
            retryButton.interactable = false;
            retryButton.gameObject.SetActive(false);
            caughtText.enabled = false;
            if (fallbackTitle != null) fallbackTitle.gameObject.SetActive(false);

            // 페이드 없이 같은 프레임에 눈을 뜬 이미지로 전환한다.
            background.sprite = openedEyes != null ? openedEyes : closedEyes;
            background.enabled = background.sprite != null;
        }
        StartCoroutine(ReturnAfterOpeningEyes());
    }

    private IEnumerator ReturnAfterOpeningEyes()
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0f, openedEyesSeconds));
        yield return Fade(0f, 1f, value =>
        {
            if (emergencyMode) emergencyBlack = value;
            else black.color = new Color(0f, 0f, 0f, value);
        });

        // 대화/회의/토론/의식의 코루틴과 맵/NPC 상태를 전부 초기화하려고
        // Village를 새로 로드한다. GameState는 씬을 넘겨 유지되는 체크포인트를 복구한다.
        if (state == null || !state.RestoreDayStart())
        {
            Debug.LogError("[DayRetry] 일차 시작 상태가 저장되지 않았습니다.");
            if (state != null) state.EndDayRetry();
            showing = false;
            if (panel != null) panel.SetActive(false);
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
