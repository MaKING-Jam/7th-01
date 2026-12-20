using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 의심도 화면 연출. 중앙은 그대로 읽을 수 있도록 가장자리만 붉게/어둡게 합성한다.
/// RGB 분리와 렌즈 왜곡은 URP 카메라 후처리로 월드에만 적용 (HUD·대사창을 왜곡하지 않음).
/// 기존 의심 단계(50/80), HUD·소리·게임오버 판정과 별개인 시각 연출이다.
/// </summary>
public class SuspicionScreenFx : MonoBehaviour
{
    [Header("공통")]
    [SerializeField] float fadeTime = 2f;

    [Header("채도 (기존 의심 단계)")]
    [SerializeField] float uneasySaturation = -35f;
    [SerializeField] float dangerSaturation = -55f;

    [Header("가장자리 비네트")]
    [SerializeField] Color vignetteColor = new Color32(120, 30, 26, 255); // RD2, 검붉은 팔레트
    [SerializeField, Range(0f, 1f)] float redEdgeMax = 0.27f;
    [SerializeField, Range(0f, 1f)] float darkEdgeMax = 0.25f;
    [SerializeField, Range(0.1f, 0.9f)] float vignetteSmoothness = 0.5f;

    [Header("70~99 RGB / 어지러움 (점진 강화)")]
    [SerializeField, Range(0f, 1f)] float rgbMax = 0.63f;
    [SerializeField, Range(0f, 0.6f)] float distortionMax = 0.36f;
    [SerializeField, Range(0f, 8f)] float swayMaxPixels = 4f;

    [Header("테스트용")]
    [Tooltip("0 이상이면 GameState 대신 이 값을 의심 수치로 씀. 평소엔 -1")]
    [SerializeField] int debugSuspicion = -1;

    static readonly string[] OffScenes = { "Title", "Ending" };

    /// <summary>AudioManager와 공유하는 기존 씬 판정.</summary>
    public static bool IsSuspicionScene()
    {
        string current = SceneManager.GetActiveScene().name;
        foreach (var name in OffScenes)
            if (current == name) return false;
        return true;
    }

    static SuspicionScreenFx inst;
    float pulseLeft;

    /// <summary>기존 대사 fx의 붉은 비네트. 의심도 비네트에 중첩 가산하지 않는다.</summary>
    public static void PulseVignette(float seconds = 1.5f)
    {
        if (inst != null) inst.pulseLeft = Mathf.Max(inst.pulseLeft, seconds);
    }

    ColorAdjustments color;
    ChromaticAberration rgb;
    LensDistortion distortion;
    VolumeProfile runtimeProfile;
    GameObject overlayRoot;
    RawImage redVignette;
    RawImage darkVignette;
    Texture2D edgeTexture;
    float uneasyWeight;
    float dangerWeight;
    float redWeight;
    float darkWeight;
    float motionWeight;
    float motionPhase;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void AutoCreate()
    {
        if (inst != null) return;
        var go = new GameObject("[SuspicionScreenFx]");
        DontDestroyOnLoad(go);
        go.AddComponent<SuspicionScreenFx>();
    }

    void Awake()
    {
        inst = this;

        // 기존 URP Volume을 런타임으로 생성하던 구조 유지 (씬·렌더러 에셋 변경 없음).
        runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        color = runtimeProfile.Add<ColorAdjustments>(true);
        color.colorFilter.value = Color.white;
        rgb = runtimeProfile.Add<ChromaticAberration>(false);
        rgb.intensity.Override(0f);
        distortion = runtimeProfile.Add<LensDistortion>(false);
        distortion.intensity.Override(0f);
        distortion.scale.Override(1f);
        distortion.center.Override(new Vector2(0.5f, 0.5f));

        var volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10f;
        volume.sharedProfile = runtimeProfile;
        CreateScreenOverlay();
    }

    void CreateScreenOverlay()
    {
        // HUD 포함 화면 전체에 가장자리 색을 합성. 중앙에는 빨간 필터를 올리지 않는다.
        overlayRoot = new GameObject("[SuspicionOverlay]", typeof(RectTransform), typeof(Canvas));
        DontDestroyOnLoad(overlayRoot);
        var canvas = overlayRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20000; // 기존 HUD 위, 컷씬·게임오버 아래

        edgeTexture = CreateEdgeTexture();
        redVignette = MakeOverlayImage(overlayRoot.transform, "RedEdge", edgeTexture);
        // 투명한 검정 레이어를 위에 합성: RGB 결과 = 기존 색 * (1 - alpha), 검정 Multiply와 동일.
        darkVignette = MakeOverlayImage(overlayRoot.transform, "MultiplyDarkEdge", edgeTexture);
    }

    static RawImage MakeOverlayImage(Transform parent, string name, Texture texture)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
        image.maskable = false;
        var rect = image.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        image.enabled = false;
        return image;
    }

    Texture2D CreateEdgeTexture()
    {
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "SuspicionVignetteMask";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        var pixels = new Color32[size * size];
        float inner = 1f - Mathf.Clamp01(vignetteSmoothness);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = x / (size - 1f) * 2f - 1f;
                float ny = y / (size - 1f) * 2f - 1f;
                float distance = Mathf.Sqrt(nx * nx + ny * ny);
                float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inner, 1.2f, distance));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    void OnDestroy()
    {
        if (inst == this) inst = null;
        ScreenFx.SetSuspicionSway(Vector2.zero);
        if (overlayRoot != null) Destroy(overlayRoot);
        if (edgeTexture != null) Destroy(edgeTexture);
        if (runtimeProfile != null) Destroy(runtimeProfile);
    }

    void Update()
    {
        var state = GameState.I;
        int s = Mathf.Clamp(debugSuspicion >= 0 ? debugSuspicion : state != null ? state.Suspicion : 0, 0, 100);

        // 타이틀/엔딩/일차 재시작에 연출이 남지 않도록 즉시 초기화.
        if (!IsSuspicionScene() || (state != null && state.DayRetryInProgress))
        {
            ResetEffects();
            return;
        }

        EnsureCameraPostProcessing();
        float dt = Time.unscaledDeltaTime;
        float step = dt / Mathf.Max(0.01f, fadeTime);

        int stage = (int)SuspicionHUD.StageOf(s);
        uneasyWeight = Mathf.MoveTowards(uneasyWeight, stage >= 1 ? 1f : 0f, step);
        dangerWeight = Mathf.MoveTowards(dangerWeight, stage >= 2 ? 1f : 0f, step);
        color.saturation.value = Mathf.Lerp(Mathf.Lerp(0f, uneasySaturation, uneasyWeight),
            dangerSaturation, dangerWeight);

        // 30부터 붉은 테두리, 50부터 검정 Multiply가 합쳐지고 수치에 따라 연속적으로 강화.
        float redTarget = 0.3f * Mathf.InverseLerp(29f, 49f, s)
                        + 0.45f * Mathf.InverseLerp(49f, 79f, s)
                        + 0.25f * Mathf.InverseLerp(79f, 99f, s);
        float darkTarget = 0.55f * Mathf.InverseLerp(49f, 79f, s)
                         + 0.45f * Mathf.InverseLerp(79f, 99f, s);
        redWeight = Mathf.MoveTowards(redWeight, redTarget, step);
        darkWeight = Mathf.MoveTowards(darkWeight, darkTarget, step);

        pulseLeft = Mathf.Max(0f, pulseLeft - dt);
        float pulse = Mathf.Clamp01(pulseLeft / 0.5f);
        ApplyOverlay(redVignette, vignetteColor, Mathf.Max(redEdgeMax * redWeight, 0.20f * pulse));
        ApplyOverlay(darkVignette, Color.black, Mathf.Max(darkEdgeMax * darkWeight, 0.10f * pulse));

        UpdateMotionEffects(s, dt);
    }

    void UpdateMotionEffects(int suspicion, float dt)
    {
        // 70부터 약하게 지속되며 99까지 점진적으로 강화. 100에서는 게임오버가 우선.
        if (suspicion < 70 || suspicion >= 100)
        {
            ClearMotionEffects();
            return;
        }

        float severity = Mathf.InverseLerp(70f, 99f, suspicion);
        float targetWeight = Mathf.Lerp(0.24f, 1f, severity);
        motionWeight = Mathf.MoveTowards(motionWeight, targetWeight, dt / 0.65f);

        // 천천히 강약이 반복되는 연속 효과. 이전처럼 대부분의 시간에 완전히 꺼지지 않는다.
        // 위상은 적분해서 의심도가 올라갈 때에도 갑자기 화면이 튀지 않게 한다.
        motionPhase = Mathf.Repeat(motionPhase + dt * Mathf.Lerp(1.8f, 2.9f, severity), Mathf.PI * 2f);
        float wave = 0.70f + 0.30f * (0.5f + 0.5f * Mathf.Sin(motionPhase));
        float strength = motionWeight * wave;

        rgb.intensity.value = rgbMax * strength;
        distortion.intensity.value = -distortionMax * strength;
        distortion.scale.value = 1f + 0.025f * strength;
        distortion.center.value = new Vector2(
            0.5f + Mathf.Sin(motionPhase) * 0.045f * motionWeight,
            0.5f + Mathf.Cos(motionPhase) * 0.025f * motionWeight);

        // 렌즈 효과가 작은 도트에서도 체감되도록 느린 픽셀 단위 시야 흔들림을 함께 합성.
        // ScreenFx 렌더링 콜백에서만 움직이고 즉시 원위치시키므로 캐릭터/입력/충돌 판정은 유지.
        float sway = swayMaxPixels * motionWeight;
        ScreenFx.SetSuspicionSway(new Vector2(Mathf.Sin(motionPhase), Mathf.Cos(motionPhase) * 0.55f) * sway);
    }

    void ClearMotionEffects()
    {
        rgb.intensity.value = 0f;
        distortion.intensity.value = 0f;
        distortion.scale.value = 1f;
        distortion.center.value = new Vector2(0.5f, 0.5f);
        motionWeight = motionPhase = 0f;
        ScreenFx.SetSuspicionSway(Vector2.zero);
    }

    void ResetEffects()
    {
        uneasyWeight = dangerWeight = redWeight = darkWeight = pulseLeft = 0f;
        color.saturation.value = 0f;
        ApplyOverlay(redVignette, vignetteColor, 0f);
        ApplyOverlay(darkVignette, Color.black, 0f);
        ClearMotionEffects();
    }

    static void ApplyOverlay(RawImage image, Color tint, float strength)
    {
        tint.a = Mathf.Clamp01(strength);
        image.color = tint;
        image.enabled = tint.a > 0.0001f;
    }

    static void EnsureCameraPostProcessing()
    {
        var cam = Camera.main;
        if (cam == null) return;
        var data = cam.GetUniversalAdditionalCameraData();
        if (!data.renderPostProcessing) data.renderPostProcessing = true;
    }
}
