using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 의심 단계 화면 색 연출 (URP 채도 + HUD 위 전체 화면 오버레이).
/// - 50~79: 채도 낮춤 + 살짝 붉은 기
/// - 80 이상: 채도 더 낮춤 + 붉은 비네트(화면 가장자리)
/// 오르내릴 때 모두 2초에 걸쳐 서서히 (AudioManager 의심 사운드와 같은 속도).
/// 게임 시작 시 자동 생성, 프리팹·에셋·씬 배치 필요 없음.
/// </summary>
public class SuspicionScreenFx : MonoBehaviour
{
    [Header("공통")]
    [SerializeField] float fadeTime = 2f;

    [Header("50~79 (불안)")]
    [SerializeField] float uneasySaturation = -35f;                       // -100 = 흑백
    [SerializeField] Color screenTint = new Color32(216, 72, 60, 255);
    [SerializeField, Range(0f, 1f)] float uneasyTintAlpha = 0.055f;

    [Header("80 이상 (위험)")]
    [SerializeField] float dangerSaturation = -55f;
    [SerializeField, Range(0f, 1f)] float dangerTintAlpha = 0.11f;
    [SerializeField] Color vignetteColor = new Color(0.45f, 0f, 0f);
    [SerializeField] float vignetteIntensity = 0.23f;
    [SerializeField] float vignetteSmoothness = 0.32f;

    [Header("테스트용")]
    [Tooltip("0 이상이면 GameState 대신 이 값을 의심 수치로 씀. 평소엔 -1")]
    [SerializeField] int debugSuspicion = -1;

    // 의심 연출을 끄는 씬 (씬 이름과 정확히 같아야 함). 테스트 씬은 여기 없으니 켜짐
    static readonly string[] OffScenes = { "Title", "Ending" };

    /// <summary>
    /// 지금 씬에서 의심 연출(화면·소리)을 보여 줄지. AudioManager도 같이 씀.
    /// 엔딩·타이틀에 붉은 화면·심장 박동이 남지 않게 하려고.
    /// </summary>
    public static bool IsSuspicionScene()
    {
        string current = SceneManager.GetActiveScene().name;
        foreach (var name in OffScenes)
            if (current == name) return false;
        return true;
    }

    static SuspicionScreenFx inst;
    float pulseLeft;     // 대사 fx vignette로 잠깐 켠 비네트 남은 시간

    /// <summary>
    /// 대사 fx vignette: 의심과 상관없이 붉은 비네트를 잠깐 켬 (DialogueFxBridge가 호출).
    /// 같은 전체 화면 오버레이를 쓰므로 의심 80+ 비네트와 겹쳐도 더 센 쪽 하나만 보임.
    /// </summary>
    public static void PulseVignette(float seconds = 1.5f)
    {
        if (inst != null) inst.pulseLeft = Mathf.Max(inst.pulseLeft, seconds);
    }

    ColorAdjustments color;
    VolumeProfile runtimeProfile;
    GameObject overlayRoot;
    RawImage screenWash;
    RawImage screenVignette;
    Texture2D edgeTexture;
    float uneasyWeight;  // 0~1
    float dangerWeight;  // 0~1

    /// <summary>게임 시작 시 자동으로 하나 만듦 (씬은 A 담당이라 직접 배치하지 않으려고).</summary>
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

        // 프로필 에셋을 따로 만들지 않고 코드에서 생성 → 머지할 파일이 스크립트 하나로 끝남
        runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        color = runtimeProfile.Add<ColorAdjustments>(true);
        // 붉은 기는 화면 전체 Canvas에서 한 번만 적용한다.
        color.colorFilter.value = Color.white;

        var volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10f; // 씬에 다른 Volume이 있어도 이쪽 값이 이기게
        volume.sharedProfile = runtimeProfile;
        CreateScreenOverlay();
    }

    void CreateScreenOverlay()
    {
        // 카메라 후처리가 ScreenSpaceOverlay UI에는 적용되지 않으므로,
        // HUD까지 포함한 전체 화면에 투명한 색과 비네트를 합성한다.
        // ScreenSpaceOverlay Canvas는 씬의 루트에 있어야 안정적으로 표시된다.
        overlayRoot = new GameObject("[SuspicionOverlay]", typeof(RectTransform), typeof(Canvas));
        DontDestroyOnLoad(overlayRoot);
        var canvas = overlayRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20000; // 게임 HUD 위, 인트로 컷신(30000) 아래

        screenWash = MakeOverlayImage(overlayRoot.transform, "RedTint", Texture2D.whiteTexture);
        edgeTexture = CreateEdgeTexture();
        screenVignette = MakeOverlayImage(overlayRoot.transform, "RedVignette", edgeTexture);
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
        if (overlayRoot != null) Destroy(overlayRoot);
        if (edgeTexture != null) Destroy(edgeTexture);
        if (runtimeProfile != null) Destroy(runtimeProfile);
    }

    void Update()
    {
        EnsureCameraPostProcessing();

        int s = debugSuspicion >= 0 ? debugSuspicion
              : GameState.I != null ? GameState.I.Suspicion : 0;
        int stage = (int)SuspicionHUD.StageOf(s); // HUD·사운드와 같은 단계 기준
        if (!IsSuspicionScene()) stage = 0;       // 타이틀·엔딩에선 2초에 걸쳐 빠짐

        float step = Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeTime);
        uneasyWeight = Mathf.MoveTowards(uneasyWeight, stage >= 1 ? 1f : 0f, step);
        dangerWeight = Mathf.MoveTowards(dangerWeight, stage >= 2 ? 1f : 0f, step);

        // 채도: 0 → 불안 값 → 위험 값 순서로 이어지게
        float sat = Mathf.Lerp(0f, uneasySaturation, uneasyWeight);
        sat = Mathf.Lerp(sat, dangerSaturation, dangerWeight);
        color.saturation.value = sat;
        float washAlpha = Mathf.Lerp(0f, uneasyTintAlpha, uneasyWeight);
        washAlpha = Mathf.Lerp(washAlpha, dangerTintAlpha, dangerWeight);
        ApplyOverlay(screenWash, screenTint, washAlpha);

        // 대사 비네트는 켤 땐 바로, 끌 땐 0.5초에 걸쳐
        pulseLeft = Mathf.Max(0f, pulseLeft - Time.unscaledDeltaTime);
        float pulse = Mathf.Clamp01(pulseLeft / 0.5f);
        ApplyOverlay(screenVignette, vignetteColor, vignetteIntensity * Mathf.Max(dangerWeight, pulse));
    }

    static void ApplyOverlay(RawImage image, Color tint, float strength)
    {
        tint.a = Mathf.Clamp01(strength);
        image.color = tint;
        image.enabled = tint.a > 0.0001f;
    }

    /// <summary>
    /// 카메라의 Post Processing 체크가 꺼져 있으면 효과가 안 보여서 코드로 켜 줌.
    /// 씬마다 카메라가 바뀌니 매 프레임 확인 (이미 켜져 있으면 아무것도 안 함).
    /// </summary>
    static void EnsureCameraPostProcessing()
    {
        var cam = Camera.main;
        if (cam == null) return;
        var data = cam.GetUniversalAdditionalCameraData();
        if (!data.renderPostProcessing) data.renderPostProcessing = true;
    }
}
