// "Editor" 폴더 안 → 에디터 전용, 빌드에 안 들어감.
// 메뉴: Tools > 마지막 박수 > FinalClap 프리팹 만들기
// 손으로 칸을 하나하나 연결하지 않게, 게이지 UI·"짝!" 글자·금 가는 프레임까지 다 연결된 프리팹을 만든다.

using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Prefabs/FinalClap.prefab 자동 생성.
/// 구조: FinalClap(FinalClapController) > Canvas(480×270, Sort Order 5) > Root(게이지 묶음: 프레임 + 칸 3개 + "이장님의 박수") / Shout("짝!")
/// 위치는 대략값 → 만든 뒤 프리팹을 열어서 칸 위치만 프레임 그림에 맞게 조금 옮기면 됨.
/// </summary>
public static class FinalClapPrefabBuilder
{
    const string PrefabPath = "Assets/_Project/Resources/FinalClap.prefab";   // Resources: 씬 배치 없이 StartFinal()이 불러옴
    const string UiPath = "Assets/_Project/Art/UI/";
    const string MapPath = "Assets/_Project/Art/Map";
    const string FontPath = "Assets/_Project/Fonts/Galmuri11 Condensed SDF.asset";

    static readonly Color K8 = new Color32(0xEE, 0xF1, 0xF5, 0xFF);   // 팔레트: 가장 밝은 색 (글자)

    [MenuItem("Tools/마지막 박수/FinalClap 프리팹 만들기")]
    static void Build()
    {
        if (File.Exists(PrefabPath) &&
            !EditorUtility.DisplayDialog("FinalClap 프리팹", "이미 있어요. 새로 만들어서 덮어쓸까요?\n(프리팹 안에서 옮긴 위치는 처음으로 돌아가요)", "덮어쓰기", "취소"))
            return;

        Sprite frame  = LoadSprite("UI_ClapGaugeFrame");
        Sprite full   = LoadSprite("UI_ClapGauge_full");
        Sprite broken = LoadSprite("UI_ClapGauge_broken");
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) Debug.LogWarning($"[FinalClap 빌더] 폰트 없음: {FontPath} → TMP 기본 폰트로 만들어짐");

        // ── 맨 위: 컨트롤러 ───────────────────────────
        var go = new GameObject("FinalClap");
        var ctrl = go.AddComponent<FinalClapController>();

        // ── Canvas (Village와 같은 480×270 기준) ──────
        var canvasGo = new GameObject("Canvas", typeof(RectTransform));
        canvasGo.layer = LayerMask.NameToLayer("UI");
        canvasGo.transform.SetParent(go.transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;        // HUD(0) 위, 게임오버(10) 아래
        canvas.pixelPerfect = true;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480, 270);
        scaler.referencePixelsPerUnit = 16;

        // ── Root: 게이지 묶음 (화면 위 가운데) ─────────
        var root = NewUI("Root", canvasGo.transform);
        SetAnchor(root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
        root.pivot = new Vector2(0.5f, 1f);           // 위쪽 가운데 기준
        root.anchoredPosition = new Vector2(0, -6);   // 화면 위에서 6px
        root.sizeDelta = frame != null ? frame.rect.size : new Vector2(114, 35);

        var frameImg = NewImage("Frame", root, frame);
        Stretch(frameImg.rectTransform);

        // 칸 3개: 프레임 가로를 3등분한 가운데에 (프레임 그림 칸 위치와 다르면 프리팹에서 옮기기)
        var slots = new Image[3];
        float w = root.sizeDelta.x;
        for (int i = 0; i < 3; i++)
        {
            slots[i] = NewImage($"Slot{i + 1}", root, full);
            var rt = slots[i].rectTransform;
            SetAnchor(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            rt.anchoredPosition = new Vector2((i - 1) * w / 3f, 0);
        }

        // "이장님의 박수" (그림이 아니라 글자로: v5)
        var title = NewText("Title", root, font, "이장님의 박수", 11);
        SetAnchor(title.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
        title.rectTransform.pivot = new Vector2(0.5f, 1f);
        title.rectTransform.anchoredPosition = new Vector2(0, -2);   // 프레임 바로 아래
        title.rectTransform.sizeDelta = new Vector2(120, 14);

        // ── "짝!" 글자 (화면 가운데) ──────────────────
        var shout = NewText("Shout", canvasGo.transform, font, "짝!", 22);
        SetAnchor(shout.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        shout.rectTransform.anchoredPosition = new Vector2(0, 20);
        shout.rectTransform.sizeDelta = new Vector2(240, 40);

        // ── 금 가는 연출 프레임: Map_Hall_event_00 ~ 이름순 ─
        var crack = AssetDatabase.FindAssets("Map_Hall_event_ t:Sprite", new[] { MapPath })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => Path.GetFileNameWithoutExtension(p).StartsWith("Map_Hall_event_"))
            .OrderBy(p => p)
            .Select(p => AssetDatabase.LoadAssetAtPath<Sprite>(p))
            .Where(s => s != null)
            .ToArray();
        if (crack.Length < 13) Debug.LogWarning($"[FinalClap 빌더] 금 가는 그림 {crack.Length}장 (13장 필요) → 그림 받은 뒤 메뉴 다시 실행");

        // ── private 칸 연결 ───────────────────────────
        var so = new SerializedObject(ctrl);
        so.FindProperty("root").objectReferenceValue = root.gameObject;
        var slotsProp = so.FindProperty("slots");
        slotsProp.arraySize = 3;
        for (int i = 0; i < 3; i++) slotsProp.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
        so.FindProperty("slotFull").objectReferenceValue = full;
        so.FindProperty("slotBroken").objectReferenceValue = broken;
        so.FindProperty("shoutText").objectReferenceValue = shout;
        var crackProp = so.FindProperty("crackFrames");
        crackProp.arraySize = crack.Length;
        for (int i = 0; i < crack.Length; i++) crackProp.GetArrayElementAtIndex(i).objectReferenceValue = crack[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        // ── 저장 ──────────────────────────────────────
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);
        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);
        Debug.Log($"[FinalClap 빌더] {PrefabPath} 생성 (금 가는 그림 {crack.Length}장). hallRenderer는 Hall 씬에 놓은 뒤 연결");
    }

    // ── 도우미 ───────────────────────────────────────

    static Sprite LoadSprite(string name)
    {
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(UiPath + name + ".png");
        if (s == null) Debug.LogWarning($"[FinalClap 빌더] 그림 없음: {UiPath}{name}.png");
        return s;
    }

    static RectTransform NewUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static Image NewImage(string name, Transform parent, Sprite sprite)
    {
        var img = NewUI(name, parent).gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        // Set Native Size 대신 그림 픽셀 크기 그대로 (480×270 Canvas + PPU 16 → 1픽셀 = 1유닛)
        if (sprite != null) img.rectTransform.sizeDelta = sprite.rect.size;
        return img;
    }

    static TextMeshProUGUI NewText(string name, Transform parent, TMP_FontAsset font, string text, float size)
    {
        var t = NewUI(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = K8;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = false;
        t.raycastTarget = false;
        return t;
    }

    static void SetAnchor(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
