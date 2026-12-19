// "Editor" 폴더 안 → 에디터 전용, 빌드에 안 들어감.
// 메뉴: Tools > 소지품 검사 > BagCheck 프리팹 만들기

using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Prefabs/BagCheck.prefab 자동 생성 (칸 연결까지).
/// 화면: 반투명 남색 판 위에 이장님(2배) / 가방 줄 + 진행 막대 / 안주머니 줄 / 남은 시간 막대.
/// 위치는 480×270 기준 대략값 → 만든 뒤 프리팹을 열어서 옮겨도 됨 (메뉴를 다시 누르면 처음 위치로 돌아감).
/// </summary>
public static class BagCheckPrefabBuilder
{
    const string PrefabPath = "Assets/_Project/Prefabs/BagCheck.prefab";
    const string FontPath = "Assets/_Project/Fonts/Galmuri11 Condensed SDF.asset";
    const string ChiefPath = "Assets/_Project/Art/Characters/chief/";
    const string UiPath = "Assets/_Project/Art/UI/";
    const string ItemPath = "Assets/_Project/Art/item";

    // 팔레트
    static readonly Color K0 = new Color32(0x0C, 0x10, 0x18, 0xD9);   // 85%
    static readonly Color K3 = new Color32(0x2A, 0x37, 0x4C, 0xFF);
    static readonly Color K7 = new Color32(0xB6, 0xBB, 0xC3, 0xFF);
    static readonly Color K8 = new Color32(0xEE, 0xF1, 0xF5, 0xFF);
    static readonly Color RD = new Color32(0xD8, 0x48, 0x3C, 0xFF);

    [MenuItem("Tools/소지품 검사/BagCheck 프리팹 만들기")]
    static void Build()
    {
        if (File.Exists(PrefabPath) &&
            !EditorUtility.DisplayDialog("BagCheck 프리팹", "이미 있어요. 새로 만들어서 덮어쓸까요?\n(프리팹 안에서 옮긴 위치는 처음으로 돌아가요)", "덮어쓰기", "취소"))
            return;

        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);

        var go = new GameObject("BagCheck");
        var ctrl = go.AddComponent<BagCheckController>();

        // Canvas: 마지막 박수(5) 위, 게임오버(10) 아래
        var canvasGo = new GameObject("Canvas", typeof(RectTransform));
        canvasGo.layer = LayerMask.NameToLayer("UI");
        canvasGo.transform.SetParent(go.transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 6;
        canvas.pixelPerfect = true;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480, 270);
        scaler.referencePixelsPerUnit = 16;

        // 판 (화면 전체, 반투명 남색)
        var panel = NewImage("Panel", canvasGo.transform, null, K0);
        Stretch(panel.rectTransform);
        var p = panel.transform;

        // 이장님 (위 가운데, 2배)
        Sprite down = LoadSprite(ChiefPath + "Char_chief_down_01.png");
        var chief = NewImage("Chief", p, down, Color.white);
        Place(chief.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -14));
        if (down != null) chief.rectTransform.sizeDelta = down.rect.size * 2f;

        // 가방 줄
        var bagIcon = NewImage("BagIcon", p, LoadSprite(UiPath + "UI_Bag.png"), Color.white);
        Place(bagIcon.rectTransform, Vector2.one * 0.5f, new Vector2(0.5f, 0.5f), new Vector2(-110, 6));
        NativeSize(bagIcon);
        var bagLabel = NewText("BagLabel", p, font, "가방", 11, K7);
        Place(bagLabel.rectTransform, Vector2.one * 0.5f, new Vector2(0.5f, 0.5f), new Vector2(-110, -24));
        var bagRow = NewRow("BagRow", p, new Vector2(-70, 6));

        // 진행 막대 (가방 줄 아래)
        var progressFill = NewBar("Progress", p, new Vector2(-70, -10), 150, K7);

        // 안주머니 줄
        var pocketLabel = NewText("PocketLabel", p, font, "안주머니", 11, K7);
        Place(pocketLabel.rectTransform, Vector2.one * 0.5f, new Vector2(0.5f, 0.5f), new Vector2(-110, -42));
        var pocketRow = NewRow("PocketRow", p, new Vector2(-70, -42));

        // 남은 시간 막대 (빨강)
        var timerFill = NewBar("Timer", p, new Vector2(-100, -66), 200, RD);

        // ── private 칸 연결 ───────────────────────────
        var so = new SerializedObject(ctrl);
        so.FindProperty("panel").objectReferenceValue = panel.gameObject;
        so.FindProperty("chiefImage").objectReferenceValue = chief;
        so.FindProperty("bagRow").objectReferenceValue = bagRow;
        so.FindProperty("pocketRow").objectReferenceValue = pocketRow;
        so.FindProperty("progressFill").objectReferenceValue = progressFill;
        so.FindProperty("timerFill").objectReferenceValue = timerFill;
        so.FindProperty("chiefLeft").objectReferenceValue = LoadSprite(ChiefPath + "Char_chief_left_01.png");
        so.FindProperty("chiefRight").objectReferenceValue = LoadSprite(ChiefPath + "Char_chief_right_01.png");
        so.FindProperty("chiefDown").objectReferenceValue = down;
        so.FindProperty("chiefLeftClap").objectReferenceValue = LoadSprite(ChiefPath + "Char_chief_left_clap_01.png");
        so.FindProperty("chiefRightClap").objectReferenceValue = LoadSprite(ChiefPath + "Char_chief_right_clap_01.png");
        so.FindProperty("slotSprite").objectReferenceValue = LoadSprite(UiPath + "UI_ClueSlot.png");

        var icons = AssetDatabase.FindAssets("Item_ t:Sprite", new[] { ItemPath })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Select(AssetDatabase.LoadAssetAtPath<Sprite>)
            .Where(s => s != null).ToArray();
        var iconsProp = so.FindProperty("itemIcons");
        iconsProp.arraySize = icons.Length;
        for (int i = 0; i < icons.Length; i++) iconsProp.GetArrayElementAtIndex(i).objectReferenceValue = icons[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);
        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);
        Debug.Log($"[BagCheck 빌더] {PrefabPath} 생성 (단서 아이콘 {icons.Length}개)");
    }

    // ── 도우미 ───────────────────────────────────────

    static Sprite LoadSprite(string path)
    {
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (s == null) Debug.LogWarning($"[BagCheck 빌더] 그림 없음: {path}");
        return s;
    }

    static GameObject NewUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return go;
    }

    static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
    {
        var img = NewUI(name, parent).AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static void NativeSize(Image img)
    {
        // Set Native Size 대신 픽셀 크기 그대로 (480×270 Canvas + PPU 16 → 1픽셀 = 1유닛)
        if (img.sprite != null) img.rectTransform.sizeDelta = img.sprite.rect.size;
    }

    static TextMeshProUGUI NewText(string name, Transform parent, TMP_FontAsset font, string text, float size, Color color)
    {
        var t = NewUI(name, parent).AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = false;
        t.raycastTarget = false;
        t.rectTransform.sizeDelta = new Vector2(60, 14);
        return t;
    }

    /// <summary>단서 아이콘이 왼쪽부터 쌓이는 가로 줄.</summary>
    static RectTransform NewRow(string name, Transform parent, Vector2 leftCenter)
    {
        var rt = (RectTransform)NewUI(name, parent).transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = leftCenter;
        rt.sizeDelta = new Vector2(180, 20);
        var layout = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 2;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = layout.childControlHeight = false;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        return rt;
    }

    /// <summary>바탕(K3) + 채움 막대. 채움은 왼쪽 기준이라 가로 크기만 줄이면 됨. 채움 RectTransform을 돌려줌.</summary>
    static RectTransform NewBar(string name, Transform parent, Vector2 leftCenter, float width, Color fill)
    {
        var bg = NewImage(name + "Bg", parent, null, K3).rectTransform;
        bg.anchorMin = bg.anchorMax = new Vector2(0.5f, 0.5f);
        bg.pivot = new Vector2(0f, 0.5f);
        bg.anchoredPosition = leftCenter;
        bg.sizeDelta = new Vector2(width, 3);

        var f = NewImage(name + "Fill", bg, null, fill).rectTransform;
        f.anchorMin = f.anchorMax = new Vector2(0f, 0.5f);
        f.pivot = new Vector2(0f, 0.5f);
        f.anchoredPosition = Vector2.zero;
        f.sizeDelta = new Vector2(width, 3);
        return f;
    }

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
