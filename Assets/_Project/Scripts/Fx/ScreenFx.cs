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
[DefaultExecutionOrder(1000)]
public class ScreenFx : MonoBehaviour
{
    public enum Shake { Weak, Normal, Strong }

    const float PixelSize = 1f / 16f;   // PPU 16 → 1픽셀 = 1/16 유닛. 픽셀 단위로 흔들어야 도트가 안 번짐

    static ScreenFx inst;

    // 흔들림
    Vector3 offset;          // 지금 프레임에 줄 흔들림
    Vector3 suspicionSway;   // 의심 70+의 저주파 시야 흔들림 (기존 박수/대사 흔들림과 별개)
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
    Camera zoomCamera;
    Transform zoomTarget;
    SpriteRenderer zoomTargetSprite;
    Coroutine timedZoomRoutine;
    bool trackingPlayer;
    Vector3 baseCameraPosition;
    Transform fixedBoundary;
    Vector3 boundaryWorldPosition;
    Vector3 boundaryLocalPosition;
    GameObject zoomArea;

    // Village HUD를 제외한 실제 게임 영역 중심 (화면 전체의 약 49%, 63%).
    static readonly Vector2 PlayfieldCenter = new Vector2(0.49f, 0.63f);

    /// <summary>지금 확대 중인지.</summary>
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

    /// <summary>의심도용 시야 흔들림 (단위: 원본 도트 픽셀). 기존 카메라 셰이크를 덮어쓰지 않는다.</summary>
    public static void SetSuspicionSway(Vector2 pixels)
    {
        var pixelOffset = new Vector3(Mathf.Round(pixels.x), Mathf.Round(pixels.y), 0f);
        if (inst == null && pixelOffset == Vector3.zero) return;
        Inst.suspicionSway = pixelOffset * PixelSize;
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

    /// <summary>기존 2배 장면 확대(기사·엔딩 등). 주인공을 추적하지 않는다.</summary>
    public static void Zoom(bool on)
    {
        var fx = Inst;
        if (!on) { fx.ClearZoom(); return; }
        if (fx.zoomedPpc == null) fx.BeginZoom(2f, null);
    }

    // 대화가 끝나도 별도로 시작한 박수 실패/군중 시선의 시간제 연출은 끝까지 유지.
    public static void EndDialogueZoom()
    {
        if (inst != null && inst.timedZoomRoutine == null) inst.ClearZoom();
    }

    /// <summary>주인공을 HUD 안쪽 게임 화면 중심에 맞춘 2배 확대.</summary>
    public static void ZoomAtPlayer()
    {
        var player = FindObjectOfType<PlayerController>();
        var fx = Inst;
        fx.BeginZoom(2f, player != null ? player.transform : null);
    }

    /// <summary>주변 주민의 방향도 읽을 수 있는 1.5배 클로즈업. 정해진 시간 후 복원.</summary>
    public static void ZoomAtPlayerFor(PlayerController player, float seconds)
    {
        if (!CanFocus(player)) return;
        var fx = Inst;
        if (fx.BeginZoom(1.5f, player.transform))
            fx.timedZoomRoutine = fx.StartCoroutine(fx.EndZoomAfter(seconds));
    }

    static bool CanFocus(PlayerController player)
    {
        var gs = GameState.I;
        var map = MapTransitionManager.I;
        return player != null && player.isActiveAndEnabled &&
            (gs == null || (!gs.DayRetryInProgress && gs.Suspicion < GameState.MaxSuspicion)) &&
            (map == null || !map.IsTransitioning);
    }

    /// <summary>방송·토론 오답·엇박에서 실제 활성 주민의 방향을 잠시 돌린다.</summary>
    public static void CrowdLookAtPlayer(PlayerController player, bool clapPose = false, bool nearbyOnly = false)
    {
        if (!CanFocus(player)) return;
        const float delay = 0.15f;
        const float hold = 2f;
        ZoomAtPlayerFor(player, delay + hold + 0.15f);

        foreach (var villager in FindObjectsOfType<Villager>())
        {
            if (villager.gameObject.scene != player.gameObject.scene ||
                (nearbyOnly && !villager.IsNearForStare(player.transform))) continue;
            villager.LookAtPlayerFor(player.transform, delay, hold);
        }
        if (nearbyOnly) return;
        foreach (var actor in FindObjectsOfType<MeetingActor>())
            if (actor.gameObject.scene == player.gameObject.scene)
                actor.LookAtPlayerFor(player.transform, delay, hold, clapPose);
    }

    bool BeginZoom(float magnification, Transform target)
    {
        ClearZoom();
        var cam = Camera.main;
        var ppc = cam != null ? cam.GetComponent("PixelPerfectCamera") : null;
        if (ppc == null) { Debug.LogWarning("[ScreenFx] Pixel Perfect Camera 없음 → 확대 건너뜀"); return false; }

        baseRefX = GetRef(ppc, "refResolutionX");
        baseRefY = GetRef(ppc, "refResolutionY");
        if (baseRefX <= 0 || baseRefY <= 0) return false;
        zoomedPpc = ppc;
        zoomCamera = cam;
        zoomTarget = target;
        zoomTargetSprite = target != null ? target.GetComponentInChildren<SpriteRenderer>() : null;
        SetRef(ppc, "refResolutionX", Mathf.RoundToInt(baseRefX / magnification));
        SetRef(ppc, "refResolutionY", Mathf.RoundToInt(baseRefY / magnification));

        if (target != null)
        {
            trackingPlayer = true;
            baseCameraPosition = cam.transform.position;
            // 기존 Village Camera 하위 Boundary는 월드의 이동 제한 충돌체다.
            // 카메라만 움직이고 이 루트는 원래 월드 위치에 고정한다.
            fixedBoundary = cam.transform.Find("Boundary");
            if (fixedBoundary != null)
            {
                boundaryWorldPosition = fixedBoundary.position;
                boundaryLocalPosition = fixedBoundary.localPosition;
            }
            var map = MapTransitionManager.I;
            zoomArea = map != null ? map.CurrentArea : null;
            ApplyPlayerFocus();
        }
        return true;
    }

    IEnumerator EndZoomAfter(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        timedZoomRoutine = null;
        ClearZoom();
    }

    void ClearZoom()
    {
        if (timedZoomRoutine != null) { StopCoroutine(timedZoomRoutine); timedZoomRoutine = null; }
        if (zoomedPpc != null)
        {
            SetRef(zoomedPpc, "refResolutionX", baseRefX);
            SetRef(zoomedPpc, "refResolutionY", baseRefY);
        }
        if (trackingPlayer && zoomCamera != null)
        {
            zoomCamera.transform.position = baseCameraPosition;
            zoomCamera.ResetWorldToCameraMatrix();
            if (fixedBoundary != null) fixedBoundary.localPosition = boundaryLocalPosition;
        }
        trackingPlayer = false;
        fixedBoundary = null;
        zoomArea = null;
        zoomedPpc = null;
        zoomCamera = null;
        zoomTarget = null;
        zoomTargetSprite = null;
    }

    void LateUpdate()
    {
        if (!trackingPlayer) return;
        var gs = GameState.I;
        var map = MapTransitionManager.I;
        // 맵 이동 및 게임오버에서 카메라가 신규 위치까지 잘못 끌려가지 않게 복원.
        if (zoomCamera == null || zoomTarget == null ||
            (gs != null && (gs.DayRetryInProgress || gs.Suspicion >= GameState.MaxSuspicion)) ||
            (map != null && (map.IsTransitioning || map.CurrentArea != zoomArea)))
        {
            ClearZoom();
            return;
        }

        // URP는 렌더링 콜백 전에 카메라 행렬을 준비하는 경우가 있으므로
        // 확대 중심은 LateUpdate에서 실제 카메라 Transform에 적용한다.
        ApplyPlayerFocus();
    }

    void ApplyPlayerFocus()
    {
        if (!trackingPlayer || zoomCamera == null || zoomedPpc == null || zoomTarget == null) return;
        var cam = zoomCamera;

        Vector3 center = zoomTargetSprite != null && zoomTargetSprite.sprite != null
            ? zoomTargetSprite.bounds.center : zoomTarget.position;
        // 기준 해상도와 PPU 16으로 게임 영역의 중앙에 주인공이 오도록 계산.
        // UI Canvas는 ScreenSpaceOverlay라서 위치/크기를 변경하지 않는다.
        float width = GetRef(zoomedPpc, "refResolutionX") * PixelSize;
        float height = GetRef(zoomedPpc, "refResolutionY") * PixelSize;
        Vector3 desired = new Vector3(
            center.x - (PlayfieldCenter.x - 0.5f) * width,
            center.y - (PlayfieldCenter.y - 0.5f) * height,
            cam.transform.position.z);
        desired.x = Mathf.Round(desired.x / PixelSize) * PixelSize;
        desired.y = Mathf.Round(desired.y / PixelSize) * PixelSize;
        cam.transform.position = desired;
        // Pixel Perfect/URP가 이전 프레임에 설정한 커스텀 뷰 행렬도 초기화한다.
        // Transform만 변경하고 기존 뷰 행렬이 남아 있으면 화면은 옛 위치를 바라본다.
        cam.ResetWorldToCameraMatrix();
        if (fixedBoundary != null) fixedBoundary.position = boundaryWorldPosition;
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
        suspicionSway = Vector3.zero;
        ClearZoom();
    }

    void OnSceneLoaded(Scene s, LoadSceneMode mode)
    {
        // 새 씬은 밝게, 확대 없이 시작 (카메라도 새것이라 확대 기록은 버림)
        suspicionSway = Vector3.zero;
        if (fadeRoutine != null) { StopCoroutine(fadeRoutine); fadeRoutine = null; }
        if (fadeImage != null) SetFadeAlpha(0f);
        if (dimRoutine != null) { StopCoroutine(dimRoutine); dimRoutine = null; }
        if (dimImage != null) SetDimAlpha(0f);
        ClearZoom();
    }

    void OnBegin(ScriptableRenderContext ctx, Camera cam)
    {
        // 확대 위치는 이미 LateUpdate에서 적용했다. 렌더링 콜백은 흔들림만 담당한다.
        if (cam != Camera.main) return;
        Vector3 renderOffset = offset + suspicionSway;
        if (renderOffset == Vector3.zero) return;
        cam.transform.position += renderOffset;
        applied = renderOffset;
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