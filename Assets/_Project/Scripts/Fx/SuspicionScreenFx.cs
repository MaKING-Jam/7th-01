using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// 의심 단계 화면 색 연출 (URP 후처리).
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
    [SerializeField] Color uneasyTint = new Color(1f, 0.86f, 0.86f);       // 흰색이면 색 변화 없음

    [Header("80 이상 (위험)")]
    [SerializeField] float dangerSaturation = -55f;
    [SerializeField] Color vignetteColor = new Color(0.45f, 0f, 0f);
    [SerializeField] float vignetteIntensity = 0.45f;
    [SerializeField] float vignetteSmoothness = 0.45f;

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
    /// 같은 Volume을 쓰니 의심 80+ 비네트와 겹쳐도 더 센 쪽 하나만 보임.
    /// </summary>
    public static void PulseVignette(float seconds = 1.5f)
    {
        if (inst != null) inst.pulseLeft = Mathf.Max(inst.pulseLeft, seconds);
    }

    ColorAdjustments color;
    Vignette vignette;
    float uneasyWeight;  // 0~1
    float dangerWeight;  // 0~1

    /// <summary>게임 시작 시 자동으로 하나 만듦 (씬은 A 담당이라 직접 배치하지 않으려고).</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void AutoCreate()
    {
        var go = new GameObject("[SuspicionScreenFx]");
        DontDestroyOnLoad(go);
        go.AddComponent<SuspicionScreenFx>();
    }

    void Awake()
    {
        inst = this;

        // 프로필 에셋을 따로 만들지 않고 코드에서 생성 → 머지할 파일이 스크립트 하나로 끝남
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        color = profile.Add<ColorAdjustments>(true);
        vignette = profile.Add<Vignette>(true);
        vignette.color.value = vignetteColor;
        vignette.smoothness.value = vignetteSmoothness;
        vignette.intensity.value = 0f;

        var volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10f; // 씬에 다른 Volume이 있어도 이쪽 값이 이기게
        volume.sharedProfile = profile;
    }

    void Update()
    {
        EnsureCameraPostProcessing();

        int s = debugSuspicion >= 0 ? debugSuspicion
              : GameState.I != null ? GameState.I.Suspicion : 0;
        int stage = (int)SuspicionHUD.StageOf(s); // HUD·사운드와 같은 단계 기준
        if (!IsSuspicionScene()) stage = 0;       // 타이틀·엔딩에선 2초에 걸쳐 빠짐

        float step = Time.unscaledDeltaTime / fadeTime;
        uneasyWeight = Mathf.MoveTowards(uneasyWeight, stage >= 1 ? 1f : 0f, step);
        dangerWeight = Mathf.MoveTowards(dangerWeight, stage >= 2 ? 1f : 0f, step);

        // 채도: 0 → 불안 값 → 위험 값 순서로 이어지게
        float sat = Mathf.Lerp(0f, uneasySaturation, uneasyWeight);
        sat = Mathf.Lerp(sat, dangerSaturation, dangerWeight);
        color.saturation.value = sat;
        color.colorFilter.value = Color.Lerp(Color.white, uneasyTint, uneasyWeight);

        // 대사 비네트는 켤 땐 바로, 끌 땐 0.5초에 걸쳐
        pulseLeft = Mathf.Max(0f, pulseLeft - Time.unscaledDeltaTime);
        float pulse = Mathf.Clamp01(pulseLeft / 0.5f);
        vignette.intensity.value = vignetteIntensity * Mathf.Max(dangerWeight, pulse);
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