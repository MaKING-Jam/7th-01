using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 세 엔딩 공통 크레딧. 기존 Ending 씬/프리팹을 변경하지 않고 런타임에 생성한다.
/// 인수인계 팀 명단 및 CREDITS.md/AI_DISCLOSURE.md의 제작 정보 사용.
/// </summary>
public static class EndingCredits
{
    private const float ScrollSpeed = 24f;  // 480x270 디자인 좌표의 픽셀/초
    private static readonly Color32 Background = new Color32(12, 16, 24, 255);

    public static IEnumerator Play(GameObject oldEndCard)
    {
        TMP_FontAsset font = null;
        if (oldEndCard != null)
        {
            var oldText = oldEndCard.GetComponentInChildren<TMP_Text>(true);
            if (oldText != null) font = oldText.font;
            oldEndCard.SetActive(false);
        }

        var root = new GameObject("EndingCredits", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(CanvasGroup));
        root.layer = 5;
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480f, 270f);
        scaler.matchWidthOrHeight = 0.5f;

        var group = root.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        var bg = Stretch("Background", root.transform, Vector2.zero, Vector2.zero);
        bg.gameObject.AddComponent<Image>().color = Background;
        var viewport = Stretch("CreditsViewport", root.transform, new Vector2(14f, 29f),
            new Vector2(-14f, -12f));
        viewport.gameObject.AddComponent<RectMask2D>();

        var content = new GameObject("Roll", typeof(RectTransform)).GetComponent<RectTransform>();
        content.gameObject.layer = 5;
        content.SetParent(viewport, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;

        float y = 4f;
        // 타이틀에서 쓰는 드라이브 원본 로고를 한 번만 참조한다 (별도 이미지 복제 없음).
        var art = Resources.Load<EndingCreditsArt>("EndingCreditsArt");
        if (art != null && art.Logo != null)
            LogoRow(content, art.Logo, ref y);
        else
            Row(content, font, "이 마을에서는\n이장님이 박수를 침", 18f, 46f, ref y, GameTextPalette.White);
        Row(content, font, "삼박구원회", 12f, 24f, ref y, GameTextPalette.LightBlueGray);
        y += 16f;
        Credit(content, font, "기획 · PM · 사운드", "김단비", ref y);
        Credit(content, font, "프로그래밍", "김은채 · 이시연", ref y);
        Credit(content, font, "그래픽", "김채연", ref y);
        y += 8f;
        Credit(content, font, "폰트", "Galmuri11 Condensed · 이민서", ref y);
        Row(content, font, "SIL Open Font License 1.1", 9f, 16f, ref y, GameTextPalette.BlueGray);
        y += 10f;
        Credit(content, font, "게임 엔진 · 텍스트", "Unity · TextMesh Pro", ref y);
        Credit(content, font, "AI 제작 보조", "Claude · ChatGPT · Suno", ref y);
        y += 10f;
        Row(content, font, "제7회 MaKING Jam", 12f, 22f, ref y, GameTextPalette.LightBlueGray);
        content.sizeDelta = new Vector2(0f, y + 8f);

        var hint = CreateText(root.transform, font, "Z 건너뛰기", 9f, GameTextPalette.BlueGray);
        var hintRect = hint.rectTransform;
        hintRect.anchorMin = hintRect.anchorMax = new Vector2(0.5f, 0f);
        hintRect.pivot = new Vector2(0.5f, 0.5f);
        hintRect.anchoredPosition = new Vector2(0f, 13f);
        hintRect.sizeDelta = new Vector2(150f, 20f);

        // 첫 크레딧이 바로 보이도록 부드럽게 전환. 마지막 대사 Z는 소비하지 않는다.
        try
        {
            float elapsed = 0f;
            while (elapsed < 0.65f)
            {
                yield return null;
                elapsed += Time.unscaledDeltaTime;
                group.alpha = Mathf.Clamp01(elapsed / 0.65f);
            }
            group.alpha = 1f;

            float offset = 0f;
            // 마지막 줄도 뷰포트를 완전히 지나도록 이동한 뒤 자동으로 복귀한다.
            while (offset < content.sizeDelta.y)
            {
                yield return null;
                if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Return)) break;
                offset = Mathf.Min(content.sizeDelta.y, offset + ScrollSpeed * Time.unscaledDeltaTime);
                content.anchoredPosition = new Vector2(0f, offset);
            }
        }
        finally
        {
            if (root != null) Object.Destroy(root);
        }
    }

    private static RectTransform Stretch(string name, Transform parent, Vector2 min, Vector2 max)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.gameObject.layer = 5;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = min;
        rect.offsetMax = max;
        return rect;
    }

    private static TMP_Text CreateText(Transform parent, TMP_FontAsset font, string value,
        float size, Color color)
    {
        var go = new GameObject("CreditText", typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        var text = go.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = value;
        text.color = color;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = false;
        text.enableWordWrapping = false;
        text.richText = false;
        text.raycastTarget = false;
        return text;
    }

    private static void Row(RectTransform parent, TMP_FontAsset font, string value, float size,
        float height, ref float y, Color color)
    {
        var rect = CreateText(parent, font, value, size, color).rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -y);
        rect.sizeDelta = new Vector2(0f, height);
        y += height;
    }

    private static void LogoRow(RectTransform parent, Sprite logo, ref float y)
    {
        var go = new GameObject("TitleLogo", typeof(RectTransform), typeof(Image));
        go.layer = 5;
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -y);
        // 480×270 로고 원본 비율 유지. 투명 여백까지 포함해 중앙에 배치.
        rect.sizeDelta = new Vector2(288f, 162f);
        var image = go.GetComponent<Image>();
        image.sprite = logo;
        image.preserveAspect = true;
        image.color = Color.white;
        image.raycastTarget = false;
        y += 162f;
    }

    private static void Credit(RectTransform parent, TMP_FontAsset font, string role, string names,
        ref float y)
    {
        Row(parent, font, role, 10f, 16f, ref y, GameTextPalette.BlueGray);
        Row(parent, font, names, 14f, 24f, ref y, GameTextPalette.White);
        y += 12f;
    }
}
