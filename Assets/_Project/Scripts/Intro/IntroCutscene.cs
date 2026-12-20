// 새 게임의 첫 Village 진입 시 납치 인트로 자동 재생.
// 타이틀 담당자는 필요하면 IntroCutscene.TryPlay(기존 씬 전환 콜백)으로 먼저 재생 가능.
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-500)]
public sealed class IntroCutscene : MonoBehaviour
{
    [SerializeField] private Sprite room;
    [SerializeField] private Sprite harbor;
    [SerializeField] private Sprite boat;
    [SerializeField] private Sprite dialogueBox;
    [SerializeField] private TMP_FontAsset font;
    [SerializeField, Min(0f)] private float fadeSeconds = 1f;

    [Header("인트로 전용 효과음 (기존 AudioManager와 독립적으로 재생/정지)")]
    [SerializeField] private AudioClip bottleDrop;
    [SerializeField] private AudioClip dragging;
    [SerializeField] private AudioClip doorOpen;
    [SerializeField] private AudioClip footstepsClip;
    private AudioSource sceneSfx, cutsceneFootsteps;
    private const float TypingSoundInterval = 0.10f;
    private const float FootstepLoopEnd = 2.8f;

    private static IntroCutscene instance;
    private static bool skipNextVillage;
    private static int handledVillage = int.MinValue;
    private static readonly string[] Keys =
        { "intro_cut1", "intro_cut2", "intro_cut3", "opening_black" };

    private GameState state;
    private bool previousLock, ownsLock, autoVillage, finished, started;
    private Action completed;
    private CanvasGroup overlay;
    private Image picture, curtain;
    private RawImage edgeShade;
    private Texture2D edgeShadeTexture;
    private RectTransform pictureRect, dialogue;
    private TextMeshProUGUI speaker, body, advance;
    private Button skipButton;
    private bool endingCuts;
    private float shake;
    private bool applicationQuitting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        skipNextVillage = false;
        handledVillage = int.MinValue;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        GameEvents.DayStarted -= OnDayStarted;
    }

    // 새 게임은 같은 Play 세션에서도 인트로를 처음부터 시작해야 한다.
    public static void ResetForNewGame()
    {
        skipNextVillage = false;
        handledVillage = int.MinValue;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        GameEvents.DayStarted -= OnDayStarted;
        GameEvents.DayStarted += OnDayStarted;
    }

    // 에디터에서 Village를 직접 Play하는 경우에도 씬 이벤트와 별도로 확인.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CheckInitialScene()
    {
        TryAutoStart(SceneManager.GetActiveScene(), true);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // ChiefMovement와 같은 활성 씬 판정. Editor의 Additive 로드도 허용.
        if (scene != SceneManager.GetActiveScene()) return;
        if (scene.name != "Village")
        {
            handledVillage = int.MinValue;
            return;
        }
        TryAutoStart(scene, false);
    }

    // DayManager가 먼저 1일차를 시작한 경우를 보완. 2/3일차에는 재생하지 않음.
    private static void OnDayStarted(int day)
    {
        if (day == 1)
            TryAutoStart(SceneManager.GetActiveScene(), true);
    }

    private static void TryAutoStart(Scene scene, bool allowDayOne)
    {
        if (!scene.IsValid() || scene.name != "Village" || scene.handle == handledVillage)
            return;

        // 1일차 재시도 역시 탐색 시작 지점으로 복귀하므로 인트로/안내는 재생하지 않는다.
        if (GameState.I != null && GameState.I.DayRetryInProgress)
        {
            handledVillage = scene.handle;
            return;
        }

        if (instance != null)
        {
            handledVillage = scene.handle;
            return;
        }
        // 타이틀에서 컷신을 이미 재생한 경우에도 Village 빈집 오프닝은 진행.
        if (skipNextVillage)
        {
            handledVillage = scene.handle;
            skipNextVillage = false;
            if (!Spawn(null, true, true))
                Debug.LogError("[Intro] 빈집 오프닝 자동 재생 실패.");
            return;
        }

        var gs = GameState.I;
        if (gs == null)
        {
            Debug.LogWarning("[Intro] GameState 생성 대기 중.");
            return;
        }

        if (gs.Day != 0 && !(allowDayOne && gs.Day == 1)) return;

        // 같은 씬의 sceneLoaded, AfterSceneLoad, DayStarted 중 하나만 실행.
        handledVillage = scene.handle;
        Debug.Log("[Intro] Village 자동 재생 요청 / Day=" + gs.Day);
        if (!Spawn(null, true))
            Debug.LogError("[Intro] 자동 재생 실패. 위의 오류를 확인하세요.");
    }

    /// <summary>타이틀에서 새 게임 초기화 후 호출 가능. 성공 시 true.
    /// 재생이 끝나면 기존 씬 전환 콜백 실행. false면 호출자가 기존 흐름을 유지한다.</summary>
    public static bool TryPlay(Action onCompleted = null)
    {
        return Spawn(onCompleted, SceneManager.GetActiveScene().name == "Village");
    }

    private static bool Spawn(Action onCompleted, bool inVillage, bool wakeOnly = false)
    {
        if (instance != null) return false;
        // Resources의 프리팹은 GameObject로 로드한 뒤 컴포넌트를 찾는다.
        var prefab = Resources.Load<GameObject>("Intro/IntroCutscene");
        if (prefab == null)
        {
            Debug.LogError("[Intro] Resources/Intro/IntroCutscene prefab missing.");
            return false;
        }
        var root = Instantiate(prefab);
        root.name = "[IntroCutscene]";
        var obj = root.GetComponent<IntroCutscene>();
        if (obj == null)
        {
            Debug.LogError("[Intro] Prefab에 IntroCutscene 스크립트가 없습니다.");
            Destroy(root);
            return false;
        }

        try
        {
            if (obj.Begin(onCompleted, inVillage, wakeOnly)) return true;
        }
        catch (Exception e)
        {
            // 파손된 UI 등 초기화 예외가 나더라도 입력을 영구히 잠그지 않음.
            Debug.LogException(e);
            obj.ReleaseLock();
        }

        Destroy(root);
        return false;
    }

    private bool Begin(Action callback, bool inVillage, bool wakeOnly = false)
    {
        if (started || instance != null) return false;
        if (room == null || boat == null || dialogueBox == null || font == null)
        {
            Debug.LogError("[Intro] 프리팹 에셋 연결 누락: room=" + (room != null) +
                ", boat=" + (boat != null) + ", dialogueBox=" + (dialogueBox != null) +
                ", font=" + (font != null));
            return false;
        }
        state = GameState.I;
        if (state == null)
        {
            Debug.LogError("[Intro] GameState가 없습니다.");
            return false;
        }
        // 마을의 선행 대화/로드 잠금 때문에 인트로를 건너뛰지 않는다.
        // 기존 잠금은 previousLock에 보관하여 완료 시 원상 복구한다.

        // 검증이 끝난 뒤에만 잠금을 얻는다. 재생 실패 시 게임은 정상 진입.
        var cuts = new DialogueLine[wakeOnly ? 0 : Keys.Length][];
        for (int i = 0; i < cuts.Length; i++)
        {
            cuts[i] = DialogueData.getLines(Keys[i]);
            if (cuts[i] == null || cuts[i].Length == 0)
            {
                Debug.LogError("[Intro] Missing dialogue: " + Keys[i]);
                return false;
            }
        }

        started = true;
        instance = this;
        completed = callback;
        autoVillage = inVillage;
        AcquireLock();

        CreateUI(cuts.Length > 0);
        AudioManager.I?.StopBgm();
        StartCoroutine(Run(cuts));
        Debug.Log("[Intro] 컷신 재생 시작. Z로 진행, Esc로 건너뛰기.");
        return true;
    }

    // 프리팹을 별도 테스트 씬/타이틀에 직접 배치해도 동작한다.
    private void Start()
    {
        if (started) return;
        if (instance != null || !Begin(null, SceneManager.GetActiveScene().name == "Village"))
            Destroy(gameObject);
    }

    private void CreateUI(bool showSkip)
    {
        // ScreenSpaceOverlay Canvas를 프리팹 루트에 두어 씬 계층과 무관하게 표시.
        var canvasObj = gameObject;
        canvasObj.layer = 5;
        var canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        canvas.pixelPerfect = true;

        var scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480, 270);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        overlay = canvasObj.AddComponent<CanvasGroup>();
        canvasObj.AddComponent<GraphicRaycaster>();
        // 바탕은 뒤쪽 UI 클릭을 막고, 인트로 중에는 건너뛰기만 마우스로 선택 가능.
        overlay.blocksRaycasts = true;
        overlay.interactable = showSkip;
        var root = (RectTransform)canvasObj.transform;

        var black = MakeImage("Black backdrop", root, Color.black, null);
        Stretch(black.rectTransform);
        black.raycastTarget = true;

        // 16:9 원본 픽셀 아트 보존; 다른 화면 비율은 바깥 검은 여백.
        var viewport = Rect("480x270", root, Vector2.zero, new Vector2(480, 270));
        viewport.gameObject.AddComponent<RectMask2D>();
        picture = MakeImage("Cut", viewport, Color.white, room);
        pictureRect = picture.rectTransform;
        pictureRect.sizeDelta = new Vector2(480, 270);

        // 배 위에서 의식이 흐려지는 연출. 기존 픽셀 그림은 그대로 두고 가장자리만 어둡게.
        var edgeRect = Rect("Drowsy vignette", viewport, Vector2.zero, Vector2.zero);
        Stretch(edgeRect);
        edgeShade = edgeRect.gameObject.AddComponent<RawImage>();
        edgeShadeTexture = CreateEdgeShade();
        edgeShade.texture = edgeShadeTexture;
        edgeShade.raycastTarget = false;
        SetEdgeShade(0f);

        // 컷 위의 암전은 대사창과 독립: 배경이 어두워져도 문장은 보인다.
        curtain = MakeImage("Curtain", viewport, Color.black, null);
        Stretch(curtain.rectTransform);

        dialogue = Rect("Dialogue", viewport, new Vector2(0, -97), new Vector2(306, 64));
        var frame = MakeImage("UI_DialogBox", dialogue, Color.white, dialogueBox);
        Stretch(frame.rectTransform);

        speaker = MakeText("Speaker", dialogue, new Vector2(-4, 23), new Vector2(282, 15),
            11, TextAlignmentOptions.MidlineLeft);
        speaker.color = GameTextPalette.BlueGray; // 이름표 없는 컷신의 화자명
        body = MakeText("Body", dialogue, new Vector2(-4, -3), new Vector2(282, 36),
            11, TextAlignmentOptions.TopLeft);
        body.overflowMode = TextOverflowModes.Page;
        body.enableWordWrapping = true;
        advance = MakeText("Next Z", dialogue, new Vector2(133, -23), new Vector2(32, 13),
            10, TextAlignmentOptions.MidlineRight);
        advance.text = "Z ▼";
        dialogue.gameObject.SetActive(false);

        // 원본 480x270의 오른쪽 위에 배치하므로 화면 비율이 달라도 잘리지 않는다.
        if (showSkip) CreateSkipButton(viewport);
    }

    private void CreateSkipButton(RectTransform viewport)
    {
        // 기존 갈무리 폰트와 팔레트를 사용. 그림 위에서도 읽을 수 있는 작은 어두운 배경.
        var back = MakeImage("Skip Intro", viewport, new Color32(20, 28, 41, 225), null);
        back.rectTransform.anchoredPosition = new Vector2(180f, 119f);
        back.rectTransform.sizeDelta = new Vector2(108f, 20f);
        back.raycastTarget = true;

        var label = MakeText("Skip Label", back.rectTransform, Vector2.zero,
            new Vector2(104f, 18f), 11f, TextAlignmentOptions.Center);
        label.text = "건너뛰기 (Esc)";
        label.enableWordWrapping = false;
        label.color = GameTextPalette.White;

        skipButton = back.gameObject.AddComponent<Button>();
        skipButton.targetGraphic = label;
        skipButton.transition = Selectable.Transition.ColorTint;
        var colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = GameTextPalette.LightBlueGray;
        colors.selectedColor = Color.white;
        colors.pressedColor = GameTextPalette.BlueGray;
        colors.fadeDuration = 0.08f;
        skipButton.colors = colors;
        var navigation = skipButton.navigation;
        navigation.mode = Navigation.Mode.None;
        skipButton.navigation = navigation;
        skipButton.onClick.AddListener(SkipIntro);
    }

    private void SkipIntro()
    {
        if (endingCuts || skipButton == null || !skipButton.isActiveAndEnabled) return;

        // 현재 컷의 타이핑/효과음/대기 코루틴만 중단. 빈집 이동과 정 씨 안내는
        // 일반 재생 종료와 같은 경로를 사용해 잠금 및 씬 전환 중복을 방지한다.
        StopAllCoroutines();
        AudioManager.I?.Play(Sfx.Select);
        StartCoroutine(FinishOpening(true));
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var obj = new GameObject(name, typeof(RectTransform));
        obj.layer = 5;
        var rect = (RectTransform)obj.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Image MakeImage(string name, Transform parent, Color color, Sprite sprite)
    {
        var rect = Rect(name, parent, Vector2.zero, Vector2.zero);
        var img = rect.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private TextMeshProUGUI MakeText(string name, Transform parent, Vector2 pos, Vector2 size,
        float fontSize, TextAlignmentOptions alignment)
    {
        var txt = Rect(name, parent, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
        txt.font = font;
        txt.fontSize = fontSize;
        txt.color = GameTextPalette.White;
        txt.alignment = alignment;
        txt.richText = false;
        txt.raycastTarget = false;
        txt.enableAutoSizing = false;
        return txt;
    }

    private IEnumerator Run(DialogueLine[][] cuts)
    {
        // DayManager.Start가 마을 BGM을 켜므로 다음 프레임에 다시 정지.
        yield return null;
        AudioManager.I?.StopBgm();
        AudioManager.I?.SetWalking(false);

        if (harbor == null) harbor = Resources.Load<Sprite>("Intro/BG_Opening_01_5");
        if (harbor == null) Debug.LogWarning("[Intro] 항구 그림 누락. 기존 배 컷으로 대체합니다.");
        var images = new Sprite[] { room, harbor != null ? harbor : boat, boat, null };
        for (int cut = 0; cut < cuts.Length; cut++)
        {
            dialogue.gameObject.SetActive(false);
            shake = 0f;
            pictureRect.sizeDelta = new Vector2(480, 270);
            pictureRect.anchoredPosition = Vector2.zero;
            SetEdgeShade(0f);
            picture.sprite = images[cut];
            picture.enabled = images[cut] != null;

            if (cut == 0) AudioManager.I?.PlayAmbience(Sfx.IntroRoom, fadeSeconds);
            if (cut == 1) AudioManager.I?.PlayAmbience(Sfx.IntroHarbor, fadeSeconds);
            if (cut == 2) AudioManager.I?.PlayAmbience(Sfx.IntroBoat, fadeSeconds);
            // 암전 대사 중에도 배 엔진/파도 환경음 유지.

            yield return FadeCurtain(1f, cut == 3 ? 1f : 0f, cut == 0 ? fadeSeconds : fadeSeconds * 0.5f);
            // 각 대사가 창을 열고, 연출 지문은 화면과 소리만 재생한다.
            for (int line = 0; line < cuts[cut].Length; line++)
                yield return PlayLine(cuts[cut][line], cut, line);

            dialogue.gameObject.SetActive(false);
            if (cut < cuts.Length - 1)
                yield return FadeCurtain(curtain.color.a, 1f, fadeSeconds * 0.5f);
        }

        yield return FinishOpening(false);
    }

    private IEnumerator FinishOpening(bool skipped)
    {
        if (endingCuts) yield break;
        endingCuts = true;

        if (skipButton != null)
        {
            skipButton.interactable = false;
            skipButton.gameObject.SetActive(false);
        }
        overlay.interactable = false;
        dialogue.gameObject.SetActive(false);
        shake = 0f;
        ResetPictureMotion();

        // 암전 중 발소리/끌리는 소리가 방으로 넘어가지 않도록 정리.
        StopCutsceneFootsteps();
        if (sceneSfx != null) sceneSfx.Stop();
        AudioManager.I?.StopAmbience(skipped ? 0.25f : fadeSeconds);
        if (skipped)
        {
            AudioManager.I?.StopBgm();
            AudioManager.I?.SetWalking(false);
            // 어느 컷에서 건너뛰더라도 잠깐 암전한 뒤 기존 눈뜨기 연출로 이어간다.
            yield return FadeCurtain(curtain.color.a, 1f, 0.25f);
        }
        SetCurtain(1f);

        // 아직 완전한 암전일 때 기존 빈집으로 이동. Village 씬/맵 코드는 수정하지 않는다.
        if (autoVillage)
        {
            var wake = GetComponent<OpeningWakeSequence>();
            if (wake != null && wake.Prepare())
            {
                // MapTransitionManager의 공개 MoveTo API가 자기 잠금을 얻도록 잠깐 양도.
                ReleaseLock();
                yield return wake.MoveIntoRoom();
                AcquireLock();
                wake.CompleteTransitionHold();
            }

            bool wakeReady = wake != null && wake.RoomReady;
            if (wakeReady) AudioManager.I?.Play(Sfx.Morning);

            // 방이 드러나는 순간이 주인공이 눈을 뜨는 연출.
            for (float t = 0; t < fadeSeconds; t += Time.unscaledDeltaTime)
            {
                overlay.alpha = 1f - Mathf.Clamp01(t / fadeSeconds);
                yield return null;
            }
            overlay.alpha = 0f;
            overlay.blocksRaycasts = false;

            // 기존 DialogueSystem으로 인계. 대사창은 자체 InDialogue 플래그로 타이머를 멈춘다.
            yield return null;
            ReleaseLock();
            if (wakeReady)
                yield return wake.PlayOpeningDialogue();
            if (wake != null) wake.Cleanup();
            AudioManager.I?.PlayBgm(Bgm.Village);
        }

        // 마지막 Z 입력이 같은 프레임에 마을 상호작용으로 전달되지 않도록 한다.
        yield return null;
        finished = true;
        ReleaseLock();
        Debug.Log(skipped ? "[Intro] 컷신 건너뛰기 완료." : "[Intro] 컷신 재생 완료.");
        if (!autoVillage && completed != null) skipNextVillage = true;
        Action callback = completed;
        completed = null;
        if (instance == this) instance = null;
        Destroy(gameObject);
        callback?.Invoke();
    }

    private IEnumerator PlayLine(DialogueLine line, int cut, int index)
    {
        if (line == null) yield break;
        if (IsStandaloneStage(line))
        {
            yield return PlayStage(line, cut, index);
            yield break;
        }

        // 원본 대본은 보존하고, 실제 대사에 포함된 연출 지시만 화면에서 제외한다.
        bool replyCue = cut == 0 && (line.text ?? "").Contains("(답장을 보낸다)");
        line = OpeningDisplayLine(line);
        if (string.IsNullOrEmpty(line.text)) yield break;
        dialogue.gameObject.SetActive(true);
        speaker.text = line.speaker ?? "";
        speaker.gameObject.SetActive(!string.IsNullOrEmpty(speaker.text));
        body.color = GameTextPalette.DialogueColor(HasFx(line, "red"),
            HasFx(line, "small") && !HasFx(line, "big"), line.type == "system");
        Canvas.ForceUpdateCanvases();
        var pages = new List<string>();
        DialoguePagination.Build(body, line.text, pages);

        bool slow = HasFx(line, "slow");
        shake = HasFx(line, "shake") ? 1f : 0f;
        if (shake == 0f) ResetPictureMotion();
        for (int p = 0; p < pages.Count; p++)
        {
            body.text = pages[p];
            body.pageToDisplay = 1;
            body.maxVisibleCharacters = int.MaxValue;
            body.ForceMeshUpdate();
            int end = body.textInfo.characterCount;

            // 첫 Z는 현재 페이지 완성, 다음 Z는 다음 페이지/문장으로 이동.
            float visible = 0f;
            float nextTypingSound = Time.unscaledTime;
            body.maxVisibleCharacters = 0;
            advance.gameObject.SetActive(end == 0);
            yield return null;
            while (true)
            {
                bool pressed = Input.GetKeyDown(KeyCode.Z);
                if (pressed)
                {
                    if (visible >= end) break;
                    visible = end;
                }
                else
                {
                    int previousVisible = Mathf.FloorToInt(visible);
                    visible = Mathf.Min(end, visible + (slow ? 16f : 42f) * Time.unscaledDeltaTime);
                    // 0.09초짜리 기존 타이핑음. 연출 지문에는 넣지 않아 효과음을 가리지 않는다.
                    // Z로 즉시 완성하거나 다 읽은 문장에서는 재생하지 않는다.
                    if (line.type != "narration" && Mathf.FloorToInt(visible) > previousVisible &&
                        Time.unscaledTime >= nextTypingSound)
                    {
                        AudioManager.I?.Play(Sfx.Text);
                        nextTypingSound = Time.unscaledTime + TypingSoundInterval;
                    }
                }
                body.maxVisibleCharacters = Mathf.FloorToInt(visible);
                advance.gameObject.SetActive(visible >= end);
                yield return null;
            }
        }

        // 답장 지문은 화면에 쓰지 않고 대사를 다 읽은 뒤 짧은 입력음으로 표현.
        // 다음 항구 컷은 기존과 동일하게 이어진다.
        if (replyCue)
        {
            dialogue.gameObject.SetActive(false);
            AudioManager.I?.Play(Sfx.Select, 0.6f);
            yield return new WaitForSecondsRealtime(0.35f);
        }
    }

    // 인트로에만 적용. NPC/회의/엔딩 등 다른 대본에는 손대지 않는다.
    internal static bool IsStandaloneStage(DialogueLine line)
    {
        string text = (line?.text ?? "").Trim();
        return line != null && line.type == "narration" &&
               text.StartsWith("(") && text.EndsWith(")");
    }

    internal static DialogueLine OpeningDisplayLine(DialogueLine line)
    {
        string text = line.text ?? "";
        bool quiet = text.Contains("(작게)") || text.Contains("(멀리서, 웃으며)");
        // 정 씨 국그릇 지문은 요청에 따라 보존. 나머지 실제 말에 붙은 연출 지시만 제거.
        string[] cues = { "(답장을 보낸다)", "(생수병을 건넨다)", "(웃으며)", "(작게)", "(멀리서, 웃으며)" };
        foreach (string cue in cues) text = text.Replace(cue, "");
        var fx = new List<string>(line.fx ?? Array.Empty<string>());
        if (quiet && !fx.Contains("small")) fx.Add("small");
        return new DialogueLine
        {
            speaker = line.speaker, portrait = line.portrait, text = (string.IsNullOrEmpty(line.displayText) ? text : line.displayText).Trim(),
            type = line.type, fx = fx.ToArray()
        };
    }

    private IEnumerator PlayStage(DialogueLine line, int cut, int index)
    {
        dialogue.gameObject.SetActive(false);
        shake = 0f;
        ResetPictureMotion();

        // 원룸·항구·암전 도입은 기존 그림/환경음 자체가 연출이다.
        if (cut == 0 && (line.text ?? "").Contains("휴대폰 진동"))
        {
            AudioManager.I?.Play(Sfx.PhoneNotify);
            yield return new WaitForSecondsRealtime(0.85f);
        }
        else if (cut == 2 && index == 0)
        {
            // 배 위에 들어서면 대사 전에 시야 가장자리부터 흐려진다.
            yield return FadeEdgeShade(0f, 0.65f, 0.75f);
        }
        else if (cut == 2 && index == 2)
        {
            // 생수병은 기존 컷 그림과 낙하 효과음을 사용한다.
            // 순간적으로 짧게 흔들고 시야를 더 어둡게 한다.
            PlaySceneSfx(bottleDrop, 0.95f);
            shake = 1f;
            yield return FadeEdgeShade(0.65f, 0.95f, 0.65f);
            shake = 0f;
            ResetPictureMotion();
        }
        else if (cut == 3 && index == 2)
        {
            PlaySceneSfx(dragging, 0.85f);
            StartCutsceneFootsteps(false);
            yield return new WaitForSecondsRealtime(1.1f);
        }
        else if (HasFx(line, "fadeout"))
        {
            // 지문을 Z로 읽는 대신 실제 암전을 끝까지 재생한다.
            yield return FadeCurtain(curtain.color.a, 1f, fadeSeconds);
        }
        else
        {
            yield return new WaitForSecondsRealtime(0.65f);
        }
    }

    private static Texture2D CreateEdgeShade()
    {
        const int width = 128, height = 72;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.name = "Opening edge shade";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float dx = Mathf.Abs(x / (width - 1f) * 2f - 1f);
            float dy = Mathf.Abs(y / (height - 1f) * 2f - 1f);
            float radius = Mathf.Sqrt(dx * dx + dy * dy);
            float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.48f, 1.22f, radius));
            pixels[y * width + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(alpha * 255f));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void SetEdgeShade(float opacity)
    {
        if (edgeShade != null)
            edgeShade.color = new Color(1f, 1f, 1f, Mathf.Clamp01(opacity));
    }

    private IEnumerator FadeEdgeShade(float from, float to, float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            SetEdgeShade(Mathf.Lerp(from, to, Mathf.Clamp01(t / seconds)));
            yield return null;
        }
        SetEdgeShade(to);
    }

    private void ResetPictureMotion()
    {
        pictureRect.sizeDelta = new Vector2(480, 270);
        pictureRect.anchoredPosition = Vector2.zero;
    }

    // 컷신 자체 AudioSource를 사용해 플레이어 걷기 제어와 충돌하지 않는다.
    // 인트로 프리팹이 파괴되면 효과음도 함께 정지한다.
    private AudioSource CreateSfxSource()
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        return source;
    }

    private void PlaySceneSfx(AudioClip clip, float volume)
    {
        if (clip == null) return;
        if (sceneSfx == null) sceneSfx = CreateSfxSource();
        sceneSfx.PlayOneShot(clip, volume);
    }

    public void PlayOpeningDoor() => PlaySceneSfx(doorOpen, 0.90f);

    public void StartCutsceneFootsteps(bool loop)
    {
        if (footstepsClip == null) return;
        if (cutsceneFootsteps == null) cutsceneFootsteps = CreateSfxSource();
        cutsceneFootsteps.Stop();
        cutsceneFootsteps.clip = footstepsClip;
        cutsceneFootsteps.volume = 0.5f; // 기존 AudioManager의 발소리 볼륨과 동일
        cutsceneFootsteps.loop = loop;
        cutsceneFootsteps.Play();
    }

    public void StopCutsceneFootsteps()
    {
        if (cutsceneFootsteps != null) cutsceneFootsteps.Stop();
    }

    private static bool HasFx(DialogueLine line, string key)
    {
        return line.fx != null && Array.IndexOf(line.fx, key) >= 0;
    }

    private IEnumerator FadeCurtain(float from, float to, float seconds)
    {
        // 암전 화면에서는 별도의 페이드 없이 검정 유지.
        for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
        {
            SetCurtain(Mathf.Lerp(from, to, Mathf.Clamp01(t / seconds)));
            yield return null;
        }
        SetCurtain(to);
    }

    private void SetCurtain(float a)
    {
        curtain.color = new Color(0, 0, 0, a);
    }

    private void Update()
    {
        // 초기화 순서 때문에 다른 컴포넌트가 잠금을 풀었으면 인트로 동안만 다시 잠근다.
        if (ownsLock && state != null && !state.InputLocked)
        {
            previousLock = false;
            state.InputLocked = true;
        }
        if (!endingCuts && skipButton != null && skipButton.isActiveAndEnabled &&
            Input.GetKeyDown(KeyCode.Escape))
            SkipIntro();

        // 정 씨의 걸음은 파일 끝 무음 구간 전에 되감는다 (기존 2.8초 설정).
        if (cutsceneFootsteps != null && cutsceneFootsteps.loop && cutsceneFootsteps.isPlaying &&
            cutsceneFootsteps.time >= FootstepLoopEnd)
            cutsceneFootsteps.time = 0f;
        if (!started || picture == null || !picture.enabled || overlay == null || overlay.alpha <= 0f) return;
        if (shake > 0f)
        {
            pictureRect.sizeDelta = new Vector2(484, 274);
            pictureRect.anchoredPosition = new Vector2(
                Mathf.Round(Mathf.Sin(Time.unscaledTime * 8f) * 2f),
                Mathf.Round(Mathf.Cos(Time.unscaledTime * 5f)));
        }
    }

    private void AcquireLock()
    {
        if (state == null || ownsLock) return;
        previousLock = state.InputLocked;
        state.InputLocked = true;
        ownsLock = true;
    }

    private void ReleaseLock()
    {
        if (!ownsLock) return;
        ownsLock = false;
        if (state != null) state.InputLocked = previousLock;
    }

    private void OnApplicationQuit() => applicationQuitting = true;

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        ReleaseLock();
        if (edgeShadeTexture != null) Destroy(edgeShadeTexture);

        // Play 종료 시 소리 객체도 함께 삭제되므로 종료 중에는 호출하지 않음.
        // 타이틀/다른 씬으로 중간 전환한 경우만 살아 있는 매니저의 환경음을 끈다.
        var audio = AudioManager.I;
        if (started && !finished && !applicationQuitting && audio != null)
            audio.StopAmbience(0f);
    }
}
