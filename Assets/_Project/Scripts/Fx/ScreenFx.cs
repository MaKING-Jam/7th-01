// 화면 효과(코더 B 담당) 공용 창구. 씬에 둘 필요 없음 (처음 호출할 때 자동 생성, 씬 바뀌어도 유지).
// 사용: ScreenFx.CamShake(ScreenFx.Shake.Weak);
// v4 "대사 fx 연출 함수"(camshake·fadeout 등)도 여기에 이어서 붙일 예정.

using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 카메라 흔들림 같은 화면 효과.
/// 카메라 위치를 '그리는 순간에만' 살짝 옮겼다가 되돌림 → A의 카메라 따라가기 코드와 안 싸움.
/// </summary>
public class ScreenFx : MonoBehaviour
{
    public enum Shake { Weak, Normal, Strong }

    const float PixelSize = 1f / 16f;   // PPU 16 → 1픽셀 = 1/16 유닛. 픽셀 단위로 흔들어야 도트가 안 번짐

    static ScreenFx inst;

    Vector3 offset;          // 지금 프레임에 줄 흔들림
    Vector3 applied;         // 실제로 카메라에 더해 둔 값 (그리기 끝나면 빼려고 기억)
    Camera appliedCam;
    Coroutine shakeRoutine;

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

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBegin;
        RenderPipelineManager.endCameraRendering += OnEnd;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBegin;
        RenderPipelineManager.endCameraRendering -= OnEnd;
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
