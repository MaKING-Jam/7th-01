using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 삼박구원회 공통 글자 팔레트. 스프라이트·이미지에는 적용하지 않는다.
/// 일반 대사/이름 K8, 컷신 화자명/흐린 안내 K6, 시스템 K7, 빨강 강조 RD.
/// </summary>
public static class GameTextPalette
{
    public static readonly Color32 White = new Color32(238, 241, 245, 255);       // K8
    public static readonly Color32 LightBlueGray = new Color32(182, 187, 195, 255); // K7
    public static readonly Color32 BlueGray = new Color32(138, 149, 166, 255);      // K6
    public static readonly Color32 Red = new Color32(216, 72, 60, 255);            // RD

    private static readonly Color32[] Palette =
    {
        new Color32(12, 16, 24, 255),     // K0
        new Color32(20, 28, 41, 255),     // K1
        new Color32(31, 42, 60, 255),     // K2
        new Color32(42, 55, 76, 255),     // K3
        new Color32(63, 76, 97, 255),     // K4
        new Color32(89, 102, 121, 255),   // K5
        BlueGray, LightBlueGray, White,
        Red,
        new Color32(120, 30, 26, 255)    // RD2
    };

    public static Color DialogueColor(bool red, bool small, bool system)
    {
        if (red) return Red;
        if (small) return BlueGray;
        if (system) return LightBlueGray;
        return White;
    }

    // 다른 담당자 씬 파일은 수정하지 않고, 씬에 배치된 글자(비활성 UI 포함)만
    // 가까운 팔레트 색으로 맞춘다. 알파는 원래 연출 값을 그대로 유지한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterScenePalette()
    {
        SceneManager.sceneLoaded -= ApplyScenePalette;
        SceneManager.sceneLoaded += ApplyScenePalette;
    }

    private static void ApplyScenePalette(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
                text.color = Closest(text.color);
            foreach (UnityEngine.UI.Text text in root.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                text.color = Closest(text.color);
        }
    }

    private static Color Closest(Color source)
    {
        Color32 original = source;
        int nearest = 0;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < Palette.Length; i++)
        {
            Color32 candidate = Palette[i];
            int dr = original.r - candidate.r;
            int dg = original.g - candidate.g;
            int db = original.b - candidate.b;
            int distance = dr * dr + dg * dg + db * db;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                nearest = i;
            }
        }
        Color result = Palette[nearest];
        result.a = source.a;
        return result;
    }
}
