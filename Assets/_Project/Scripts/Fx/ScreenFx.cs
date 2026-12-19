// 화면 효과(코더 B 담당) 공용 창구. 씬에 둘 필요 없음 (처음 호출할 때 자동 생성, 씬 바뀌어도 유지).
// 사용: ScreenFx.CamShake(ScreenFx.Shake.Weak);  ScreenFx.Fade(true);  ScreenFx.Zoom(true);
// 대사 fx(camshake·fadeout 등)는 DialogueFxBridge가 대신 불러 줌 → A는 따로 부를 필요 없음.

using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 카메라 흔들림·암전·확대 같은 화면 효과.
/// - 흔들림: 카메라 위치를 '그리는 순간에만' 살짝 옮겼다가 되돌림 → A의 카메라 따라가기 코드와 안 싸움
/// - 암전: 화면 전체 검은 판. HUD·대화창보다 아래(Sort Order -1)라 글자는 그대로 보임
/// - 확대: Pixel Perfect Camera 기준 해상도를 반으로 → 도트가 안 깨지는 2배 확대
/// </summary>
public class ScreenFx : MonoBehaviour
{
    public enum Shake { Weak, Normal, Strong }

    const float PixelSize = 1f / 16f;   // PPU 16 → 1픽셀 = 1/16 유닛. 픽셀 단위로 흔들어야 도트가 안 번짐

    static ScreenFx inst;

    // 흔들림
    Vector3 offset;          // 지금 프레임에 줄 흔들림
    Vector3 applied;         // 실제로 카메라에 더해 둔 값 (그리기 끝나면 빼려고 기억)
    Camera appliedCam;
    Coroutine shakeRoutine;

    // 암전
    Image fadeImage;
    Coroutine fadeRoutine;

    // 어둡게 (촛불 꺼짐) — 암전과 따로 쌓임
    Image dimImage;
    Coroutine dimRoutine;

    // 확대
    // Pixel Perfect Camera는 Unity·URP 버전마다 네임스페이스가 달라서 이름으로 찾고 값은 리플렉션으로 바꿈
    Component zoomedPpc;
    int baseRefX, baseRefY;

    /// <summary>지금 2배 확대 중인지.</summary>
    public static bool IsZoomed => inst != null && inst.zoomedPpc != null;

    static ScreenFx Inst
    {
        get
        {
            if (inst == null)
            {
                var go = new GameObject("[ScreenFx]");
                inst = go.AddComponent<ScreenFx>();
                DontDestroyOnLoad(go);
            }
            return inst;
        }
    }

    // ── 흔들림 ─────────────────────────────────────────────

    /// <summary>카메라 흔들림. 대사 fx camshake / camshake_strong, 마지막 박수 웨이브에서 사용.</summary>
    public static void CamShake(Shake power, float duration = 0.2f)
    {
        int px = power == Shake.Weak ? 1 : power == Shake.Normal ? 2 : 4;
        var fx = Inst;
        if (fx.shakeRoutine != null) fx.StopCoroutine(fx.shakeRoutine);
        fx.shakeRoutine = fx.StartCoroutine(fx.ShakeRoutine(px, duration));
    }

    IEnumerator ShakeRoutine(int px, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            // 픽셀 단위 정수 오프셋
            offset = new Vector3(Random.Range(-px, px + 1), Random.Range(-px, px + 1), 0f) * PixelSize;
            yield return null;
            t += Time.unscaledDeltaTime;
        }
        offset = Vector3.zero;
        shakeRoutine = null;
    }

    // ── 암전 ───────────────────────────────────────────────

    /// <summary>
    /// 화면을 검게(toBlack = true) 또는 다시 밝게. 대사 fx fadeout / fadein, 엔딩에서 사용.
    /// 씬이 바뀌면 자동으로 밝아짐 (게임오버 → 체크포인트 다시 불러올 때 검은 화면이 남지 않게).
    /// </summary>
    public static void Fade(bool toBlack, float duration = 0.5f)
    {
        var fx = Inst;
        fx.EnsureFadeImage();
        if (fx.fadeRoutine != null) fx.StopCoroutine(fx.fadeRoutine);
        fx.fadeRoutine = fx.StartCoroutine(fx.FadeRoutine(toBlack ? 1f : 0f, duration));
    }

    IEnumerator FadeRoutine(float target, float duration)
    {
        float start = fadeImage.color.a;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            SetFadeAlpha(Mathf.Lerp(start, target, t / duration));
            yield return null;
        }
        SetFadeAlpha(target);
        fadeRoutine = null;
    }

    void SetFadeAlpha(float a)
    {
        fadeImage.color = new Color(0f, 0f, 0f, a);
        fadeImage.enabled = a > 0f;   // 다 밝아지면 꺼서 클릭을 막지 않게
    }

    void EnsureFadeImage()
    {
        if (fadeImage != null) return;

        // 프리팹 없이 코드로 만듦 (씬마다 배치할 필요 없게)
        var canvasGo = new GameObject("FadeCanvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1;   // HUD(0)·대화창·게임오버(10)보다 아래 → 검은 화면 위에 글자가 보임

        var imgGo = new GameObject("Fade");
        imgGo.transform.SetParent(canvasGo.transform, false);
        fadeImage = imgGo.AddComponent<Image>();
        fadeImage.raycastTarget = false;
        var rt = fadeImage.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        SetFadeAlpha(0f);

        // 어둡게 판: 같은 Canvas에서 암전 판보다 먼저(아래에) 그림
        var dimGo = new GameObject("Dim");
        dimGo.transform.SetParent(canvasGo.transform, false);
        dimGo.transform.SetAsFirstSibling();
        dimImage = dimGo.AddComponent<Image>();
        dimImage.raycastTarget = false;
        var drt = dimImage.rectTransform;
        drt.anchorMin = Vector2.zero;
        drt.anchorMax = Vector2.one;
        drt.offsetMin = drt.offsetMax = Vector2.zero;
        SetDimAlpha(0f);
    }

    // ── 어둡게 (촛불) ──────────────────────────────────────

    /// <summary>
    /// 화면(게임 그림만, UI 제외)을 alpha만큼 어둡게. 0 = 원래 밝기. 마지막 박수에서 촛불이 꺼질 때마다 조금씩.
    /// 씬이 바뀌면 자동으로 0.
    /// </summary>
    public static void SetDim(float alpha, float duration = 0.4f)
    {
        var fx = Inst;
        fx.EnsureFadeImage();
        if (fx.dimRoutine != null) fx.StopCoroutine(fx.dimRoutine);
        fx.dimRoutine = fx.StartCoroutine(fx.DimRoutine(Mathf.Clamp01(alpha), duration));
    }

    IEnumerator DimRoutine(float target, float duration)
    {
        float start = dimImage.color.a;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            SetDimAlpha(Mathf.Lerp(start, target, t / duration));
            yield return null;
        }
        SetDimAlpha(target);
        dimRoutine = null;
    }

    void SetDimAlpha(float a)
    {
        dimImage.color = new Color(0f, 0f, 0f, a);
        dimImage.enabled = a > 0f;
    }

    // ── 확대 ───────────────────────────────────────────────

    /// <summary>
    /// 2배 확대 켜고 끄기. 대사 fx zoom_player / zoom_headline.
    /// 카메라가 이미 주인공을 따라가고 있어서 확대하면 주인공 중심이 됨.
    /// </summary>
    public static void Zoom(bool on)
    {
        var fx = Inst;
        if (on)
        {
            if (fx.zoomedPpc != null) return;
            var cam = Camera.main;
            var ppc = cam != null ? cam.GetComponent("PixelPerfectCamera") : null;
            if (ppc == null) { Debug.LogWarning("[ScreenFx] Pixel Perfect Camera 없음 → 확대 건너뜀"); return; }

            fx.zoomedPpc = ppc;
            fx.baseRefX = GetRef(ppc, "refResolutionX");
            fx.baseRefY = GetRef(ppc, "refResolutionY");
            SetRef(ppc, "refResolutionX", fx.baseRefX / 2);   // 480×270 → 240×135 = 정확히 2배
            SetRef(ppc, "refResolutionY", fx.baseRefY / 2);
        }
        else
        {
            if (fx.zoomedPpc == null) return;
            SetRef(fx.zoomedPpc, "refResolutionX", fx.baseRefX);
            SetRef(fx.zoomedPpc, "refResolutionY", fx.baseRefY);
            fx.zoomedPpc = null;
        }
    }

    static int GetRef(Component c, string prop)
    {
        var p = c.GetType().GetProperty(prop);
        return p != null ? (int)p.GetValue(c) : 0;
    }

    static void SetRef(Component c, string prop, int v)
    {
        var p = c.GetType().GetProperty(prop);
        if (p != null && p.CanWrite) p.SetValue(c, v);
        else Debug.LogWarning($"[ScreenFx] PixelPerfectCamera.{prop} 를 못 바꿈 → 확대 건너뜀");
    }

    // ── 공통 ───────────────────────────────────────────────

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBegin;
        RenderPipelineManager.endCameraRendering += OnEnd;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBegin;
        RenderPipelineManager.endCameraRendering -= OnEnd;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void OnSceneLoaded(Scene s, LoadSceneMode mode)
    {
        // 새 씬은 밝게, 확대 없이 시작 (카메라도 새것이라 확대 기록은 버림)
        if (fadeRoutine != null) { StopCoroutine(fadeRoutine); fadeRoutine = null; }
        if (fadeImage != null) SetFadeAlpha(0f);
        if (dimRoutine != null) { StopCoroutine(dimRoutine); dimRoutine = null; }
        if (dimImage != null) SetDimAlpha(0f);
        zoomedPpc = null;
    }

    void OnBegin(ScriptableRenderContext ctx, Camera cam)
    {
        // 메인 카메라만 흔듦 (UI 전용 카메라 등은 그대로)
        if (offset == Vector3.zero || cam != Camera.main) return;
        cam.transform.position += offset;
        applied = offset;
        appliedCam = cam;
    }

    void OnEnd(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != appliedCam) return;
        cam.transform.position -= applied;
        applied = Vector3.zero;
        appliedCam = null;
    }
}