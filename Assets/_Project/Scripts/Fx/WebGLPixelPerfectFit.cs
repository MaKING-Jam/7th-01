// 웹 빌드(WebGL)에서만 동작. 씬에 둘 필요 없음 (자동 생성).
// 문제: Pixel Perfect Camera는 정수 배율(×3, ×4)로만 확대하고 UI Canvas는 소수 배율(×3.5)로 확대해서,
//       화면 배율 125%·150% 노트북이나 전체화면처럼 크기가 애매하면 게임 그림과 HUD 틀이 어긋남.
// 해결: 480×270으로 그린 뒤 화면에 꽉 채워 늘림 (Upscale Render Texture + Stretch Fill) → UI와 같은 배율.
// 씬 파일은 그대로, 에디터·Windows 빌드에도 영향 없음.

using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>WebGL에서 Pixel Perfect Camera를 화면 꽉 채우기 모드로 바꿈.</summary>
public static class WebGLPixelPerfectFit
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded += (s, m) => Apply();
        Apply();   // 처음 열린 씬
    }
#endif

    static void Apply()
    {
        var cam = Camera.main;
        if (cam == null) return;

        // URP 버전마다 네임스페이스가 달라서 이름으로 찾고 리플렉션으로 설정
        var ppc = cam.GetComponent("PixelPerfectCamera");
        if (ppc == null) return;

        bool a = SetEnum(ppc, "gridSnapping", "UpscaleRenderTexture");
        bool b = SetEnum(ppc, "cropFrame", "StretchFill");
        Debug.Log($"[WebGLPixelPerfectFit] {SceneManager.GetActiveScene().name}: upscaleRT={a}, stretchFill={b}");
    }

    static bool SetEnum(Component c, string prop, string value)
    {
        var p = c.GetType().GetProperty(prop);
        if (p == null || !p.CanWrite || !p.PropertyType.IsEnum) return false;
        try
        {
            p.SetValue(c, Enum.Parse(p.PropertyType, value));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
