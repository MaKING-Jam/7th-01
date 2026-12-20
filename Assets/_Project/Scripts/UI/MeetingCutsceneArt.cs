using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Art/Screens 원본을 참조하는 회의 컷신 설정. 그림을 Resources에 중복 저장하지 않는다.</summary>
public sealed class MeetingCutsceneArt : ScriptableObject
{
    [SerializeField] private Sprite objection;
    [SerializeField] private Sprite collapse;
    [SerializeField] private Sprite dialogueFrame;
    [SerializeField] private TMP_FontAsset font;

    public Sprite Objection => objection;
    public Sprite Collapse => collapse;
    public Sprite DialogueFrame => dialogueFrame;
    public TMP_FontAsset Font => font;
}

/// <summary>Village 씬과 기존 맵을 바꾸지 않는 토론/마지막 박수 전용 컷신.</summary>
internal static class MeetingCutsceneOverlay
{
    private static GameObject activeObjection;

    // 정답 반박 대사의 objection FX에서 기존 효과음과 동시에 호출.
    public static IEnumerator PlayObjection()
    {
        var art = Resources.Load<MeetingCutsceneArt>("MeetingCutsceneArt");
        if (SceneManager.GetActiveScene().name != "Village" || art == null || art.Objection == null)
            yield break;

        if (activeObjection != null)
        {
            activeObjection.SetActive(false);
            UnityEngine.Object.Destroy(activeObjection);
        }

        // 원본의 투명 픽셀을 유지. 맵·HUD는 그대로 두고 그림만 위에 잠깐 합성.
        var root = CreateCanvas("MeetingObjection", 25000);
        activeObjection = root;
        var group = root.GetComponent<CanvasGroup>();
        MakeImage("Objection", Viewport(root), art.Objection, Color.white);
        try
        {
            yield return new WaitForSecondsRealtime(0.75f);
            if (root != null && root.activeSelf)
                yield return Fade(group, 1f, 0f, 0.15f);
        }
        finally
        {
            if (activeObjection == root) activeObjection = null;
            if (root != null) UnityEngine.Object.Destroy(root);
        }
    }

    // 두 차례의 느린 박수 뒤부터 이장님의 마지막 대사까지 그림을 유지한다.
    // 준비에 필요한 에셋이 없으면 기존 대청 대사 루틴이 그대로 실행된다.
    public static IEnumerator PlayCollapse(DialogueLine[] lines, Action<bool> completed)
    {
        var art = Resources.Load<MeetingCutsceneArt>("MeetingCutsceneArt");
        if (art == null || art.Collapse == null || art.DialogueFrame == null || art.Font == null ||
            lines == null || lines.Length == 0)
        {
            Debug.LogWarning("[MeetingCutscene] 붕괴 컷 에셋 누락. 기존 대청 대사를 사용합니다.");
            completed?.Invoke(false);
            yield break;
        }

        var state = GameState.I;
        bool previousLock = state != null && state.InputLocked;
        if (state != null) state.InputLocked = true;
        GameObject root = null;
        bool played = false;
        try
        {
            root = CreateCanvas("MeetingChiefCollapse", 30000);
            var group = root.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            MakeImage("Black backdrop", (RectTransform)root.transform, null, Color.black);
            var viewport = Viewport(root);
            MakeImage("Collapse", viewport, art.Collapse, Color.white);

            // 오프닝의 480×270 좌표와 동일한 이름표 없는 대사창, 갈무리11.
            var dialogue = Rect("Dialogue", viewport, new Vector2(0f, -97f), new Vector2(306f, 64f));
            MakeImage("UI_DialogBox", dialogue, art.DialogueFrame, Color.white);
            var speaker = MakeText("Speaker", dialogue, art.Font, new Vector2(-4f, 23f),
                new Vector2(282f, 15f), 11f, TextAlignmentOptions.MidlineLeft);
            speaker.color = GameTextPalette.BlueGray;
            var body = MakeText("Body", dialogue, art.Font, new Vector2(-4f, -3f),
                new Vector2(282f, 36f), 11f, TextAlignmentOptions.TopLeft);
            var advance = MakeText("Next Z", dialogue, art.Font, new Vector2(133f, -23f),
                new Vector2(32f, 13f), 10f, TextAlignmentOptions.MidlineRight);
            advance.text = "Z ▼";
            dialogue.gameObject.SetActive(false);

            yield return Fade(group, 0f, 1f, 0.35f);
            yield return new WaitForSecondsRealtime(0.35f);
            dialogue.gameObject.SetActive(true);
            var pages = new List<string>();
            foreach (var line in lines)
            {
                if (line == null) continue;
                speaker.text = line.speaker ?? "";
                speaker.gameObject.SetActive(!string.IsNullOrEmpty(speaker.text));
                Canvas.ForceUpdateCanvases();
                DialoguePagination.Build(body, string.IsNullOrEmpty(line.displayText) ? line.text : line.displayText, pages);
                foreach (var page in pages)
                {
                    body.text = page;
                    body.pageToDisplay = 1;
                    body.maxVisibleCharacters = int.MaxValue;
                    body.ForceMeshUpdate();
                    int count = body.textInfo.characterCount;
                    body.maxVisibleCharacters = 0;
                    float visible = 0f;
                    float nextSound = Time.unscaledTime;
                    advance.gameObject.SetActive(count == 0);
                    yield return null; // 이전 대사의 Z를 새 컷의 입력으로 소비하지 않음.
                    while (root != null)
                    {
                        if (Input.GetKeyDown(KeyCode.Z))
                        {
                            if (visible >= count) break;
                            visible = count;
                        }
                        else
                        {
                            int before = Mathf.FloorToInt(visible);
                            visible = Mathf.Min(count, visible + 42f * Time.unscaledDeltaTime);
                            if (line.type != "narration" && Mathf.FloorToInt(visible) > before &&
                                Time.unscaledTime >= nextSound)
                            {
                                AudioManager.I?.Play(Sfx.Text);
                                nextSound = Time.unscaledTime + 0.10f;
                            }
                        }
                        body.maxVisibleCharacters = Mathf.FloorToInt(visible);
                        advance.gameObject.SetActive(visible >= count);
                        yield return null;
                    }
                    if (root == null) yield break;
                }
            }
            dialogue.gameObject.SetActive(false);
            yield return Fade(group, 1f, 0f, 0.35f);
            played = true;
        }
        finally
        {
            if (root != null)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
            if (state != null && !state.DayRetryInProgress)
                state.InputLocked = previousLock;
            completed?.Invoke(played);
        }
    }

    private static GameObject CreateCanvas(string name, int sortingOrder)
    {
        var root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        root.layer = 5;
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        canvas.pixelPerfect = true;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480f, 270f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var group = root.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        return root; // 씬과 함께 제거되어 다음 플레이에 컷신이 남지 않음.
    }

    private static RectTransform Viewport(GameObject root) =>
        Rect("480x270", root.transform, Vector2.zero, new Vector2(480f, 270f));

    private static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        return rect;
    }

    private static void MakeImage(string name, RectTransform parent, Sprite sprite, Color color)
    {
        var rect = Rect(name, parent, Vector2.zero, Vector2.zero);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
    }

    private static TextMeshProUGUI MakeText(string name, Transform parent, TMP_FontAsset font, Vector2 pos,
        Vector2 size, float fontSize, TextAlignmentOptions alignment)
    {
        var text = Rect(name, parent, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = GameTextPalette.White;
        text.richText = false;
        text.enableAutoSizing = false;
        text.enableWordWrapping = true;
        text.raycastTarget = false;
        return text;
    }

    private static IEnumerator Fade(CanvasGroup group, float start, float end, float seconds)
    {
        if (group == null) yield break;
        group.alpha = start;
        for (float elapsed = 0f; elapsed < seconds; elapsed += Time.unscaledDeltaTime)
        {
            if (group == null) yield break;
            group.alpha = Mathf.Lerp(start, end, Mathf.Clamp01(elapsed / seconds));
            yield return null;
        }
        if (group != null) group.alpha = end;
    }
}
