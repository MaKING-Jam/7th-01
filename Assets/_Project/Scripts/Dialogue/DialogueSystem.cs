using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Runtime.CompilerServices;

[DefaultExecutionOrder(50)]
public class DialogueSystem : MonoBehaviour
{
    public static DialogueSystem I { get; private set; }

    [Header("대화 UI")]
    [SerializeField] private GameObject dialogueRoot;
    [SerializeField] private RectTransform dialogueBox;
    [SerializeField] private Image portrait;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text bodyText;
    [SerializeField] private GameObject nextIndicator;

    [Header("초상화")]
    [SerializeField] private Sprite playerPortrait;
    [SerializeField] private Sprite jeongPortrait;
    [SerializeField] private Sprite choiPortrait;
    [SerializeField] private Sprite parkPortrait;
    [SerializeField] private Sprite hanPortrait;
    [SerializeField] private Sprite chiefPortrait;

    [Header("대사 설정")]
    [SerializeField] private float typingSpeed = 32f;

    public bool IsPlaying { get; private set; }
    public TMP_FontAsset BodyFont => bodyText != null ? bodyText.font : null;
    public bool ZConsumedThisFrame => lastZFrame == Time.frameCount;

    public event Action<string> FxRequested;

    private DialogueLine[] currentLines;
    private int currnetIndex;
    private int lastZFrame = -1;

    private bool debatePromptActive;
    private bool debatePromptTyping;
    private Material debateBaseMaterial;
    private Material debateBoldMaterial;
    private bool ritualActive;
    private bool instantTyping;
    private bool useOpeningTyping;
    private bool playTypingSound;
    private float nextTypingSound;
    private float baseFontSize;
    private Vector2 baseBodySize;
    private float currentSpeed;
    private float visibleChars;

    private int pageIndex;
    private int pageCount;
    private int pageEnd;
    private readonly List<string> linePages = new List<string>();

    private Action onComplete;
    private Sprite idlePortrait;
    private DialogueHudArt hudArt;   // 눈 뜬 초상화(깨어난 주민)도 여기서
    private TMP_Text idleLocation;
    private GameObject nameTag;
    private CanvasGroup portraitFade, nameFade, bodyFade, nameTagFade;
    private const float HudFadeSeconds = 0.15f;
    private float hudFadeProgress = 1f;
    private Vector3 portraitBaseScale;
    // 기본 목표/키 HUD는 마을 탐색 전용. Ending의 대사 프리팹은 대화할 때만 켠다.
    private bool ShowsExplorationHud => gameObject.scene.name == "Village";
    private bool UsesEndingCutsceneLayout => gameObject.scene.name == "Ending";
    private const string IdleHint = "목표: 마을을 둘러보고 단서를 찾기\n방향키 이동    Z 대화·조사    Space 박수\nE 인벤토리 선택 모드    방향키 아이템 선택";
    private string tutorialHint;

    // 대화/토론/인벤토리를 덮어쓰지 않는 Village 전용 상태 안내.
    private sealed class StatusEntry
    {
        public string Text;
        public float Expires;
    }
    private readonly List<StatusEntry> statusEntries = new List<StatusEntry>();
    private const float StatusSeconds = 3.5f;
    private const int MaxStatusEntries = 3;
    private GameObject statusRoot;
    private RectTransform statusPanel;
    private TMP_Text statusText;
    // 실제 대화/토론은 우선하고, 인벤토리 선택 중인 마을 탐색 HUD만 설명으로 교체한다.
    private string CurrentInventoryDescription
    {
        get
        {
            var state = GameState.I;
            var inventory = ClueInventoryUI.I;
            if (state == null || state.InputLocked || state.InDialogue || ritualActive ||
                inventory == null || !inventory.isActiveAndEnabled)
                return null;

            return inventory.SelectedClue?.desc;
        }
    }

    private string CurrentIdleHint
    {
        get
        {
            string description = CurrentInventoryDescription;
            if (!string.IsNullOrEmpty(description)) return description;
            return string.IsNullOrEmpty(tutorialHint) ? IdleHint : tutorialHint;
        }
    }

    // 연습 중에는 기존 대사창 자리의 기본 안내를 교체한다. 실제 대사를 덮어쓰지 않는다.
    public void SetTutorialHint(string hint)
    {
        tutorialHint = hint;
        if (ShowsExplorationHud && !IsPlaying && !debatePromptActive && isActiveAndEnabled) ShowIdleHud();
    }

    private void Awake()
    {
        if(I != null && I != this)
        {
            enabled = false;

            return;
        }

        I = this;

        bodyText.enableAutoSizing = false;
        bodyText.enableWordWrapping = true;
        bodyText.overflowMode = TextOverflowModes.Page;

        // 기존 Village 씬의 UI를 재사용. 에셋 참조는 Resources의 설정 에셋에서 가져온다.
        var art = Resources.Load<DialogueHudArt>("DialogueHudArt");
        hudArt = art;
        if (art != null) idlePortrait = art.IdlePortrait;
        // 원본 에셋 참조가 로컬 임포트에서 끊겨도 직접 Resources로 로드할 수 있게 보완.
        if (idlePortrait == null) idlePortrait = Resources.Load<Sprite>("UI_PortraitIdle");
        if (idlePortrait == null)
        {
            var tex = Resources.Load<Texture2D>("UI_PortraitIdle");
            if (tex != null)
                idlePortrait = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f), 16f);
        }
        if (idlePortrait == null)
            Debug.LogWarning("[DialogueHUD v2] UI_PortraitIdle sprite missing.");
        else Debug.Log("[DialogueHUD v2] Idle icon loaded: " + idlePortrait.name);

        portraitBaseScale = portrait.rectTransform.localScale;
        portraitBaseScale.x = Mathf.Abs(portraitBaseScale.x);
        portraitFade = GetFadeGroup(portrait.gameObject);
        nameFade = GetFadeGroup(nameText.gameObject);
        bodyFade = GetFadeGroup(bodyText.gameObject);

        var tag = dialogueBox != null ? dialogueBox.Find("NameTag") : null;
        if (tag != null)
        {
            nameTag = tag.gameObject;
            nameTagFade = GetFadeGroup(nameTag);
        }

        if (UsesEndingCutsceneLayout) ApplyEndingCutsceneLayout();
        baseFontSize = bodyText.fontSize;
        baseBodySize = bodyText.rectTransform.sizeDelta;

        if (ShowsExplorationHud)
        {
            RaisePortraitFrameOrder();
            CreateIdleLocation();
            CreateStatusNotices();
        }
        ShowIdleHud();
    }

    // 오프닝 컷신과 같은 480×270 디자인 좌표, 프레임과 Galmuri를 그대로 사용.
    // Ending의 인스턴스만 조정하므로 Village/Hall 프리팹 및 초상화는 변하지 않는다.
    private void ApplyEndingCutsceneLayout()
    {
        var root = dialogueRoot.transform as RectTransform;
        if (root != null) SetCenteredRect(root, Vector2.zero, new Vector2(480, 270));
        var canvas = dialogueRoot.GetComponentInParent<Canvas>(true);
        if (canvas != null)
        {
            canvas.pixelPerfect = true;
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(480, 270);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            }
        }

        SetCenteredRect(dialogueBox, new Vector2(0, -97), new Vector2(306, 64));
        SetCenteredRect(nameText.rectTransform, new Vector2(-4, 23), new Vector2(282, 15));
        SetCenteredRect(bodyText.rectTransform, new Vector2(-4, -3), new Vector2(282, 36));
        nameText.alignment = TextAlignmentOptions.MidlineLeft;
        bodyText.alignment = TextAlignmentOptions.TopLeft;
        nameText.fontSize = bodyText.fontSize = 11f;
        nameText.enableAutoSizing = bodyText.enableAutoSizing = false;
        nameText.richText = bodyText.richText = false;
        nameText.color = GameTextPalette.BlueGray;
        bodyText.color = GameTextPalette.White;

        if (nextIndicator != null)
        {
            var indicator = nextIndicator.GetComponent<TMP_Text>();
            if (indicator != null)
            {
                SetCenteredRect(indicator.rectTransform, new Vector2(133, -23), new Vector2(32, 13));
                indicator.fontSize = 10f;
                indicator.alignment = TextAlignmentOptions.MidlineRight;
                indicator.color = GameTextPalette.White;
                indicator.text = "Z ▼";
            }
        }
        if (nameTag != null) nameTag.SetActive(false);
        if (portrait != null) portrait.gameObject.SetActive(false);
        var frame = dialogueRoot.transform.Find("UI_PortraitFrame");
        if (frame != null) frame.gameObject.SetActive(false);
    }

    private static void SetCenteredRect(RectTransform rect, Vector2 position, Vector2 size)
    {
        if (rect == null) return;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.localScale = Vector3.one;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private void OnEnable()
    {
        if (ShowsExplorationHud)
        {
            GameEvents.StatusNotice += OnStatusNotice;
            GameEvents.DayStarted += OnStatusDayStarted;
        }
        GameEvents.RitualStarted += OnRitualStarted;
        GameEvents.RitualEnded += OnRitualEnded;
        GameEvents.VillagerAwakened += OnVillagerAwakened;
        if (I == this && !IsPlaying) ShowIdleHud();
    }

    private void OnDisable()
    {
        GameEvents.StatusNotice -= OnStatusNotice;
        GameEvents.DayStarted -= OnStatusDayStarted;
        ClearStatusNotices();
        GameEvents.RitualStarted -= OnRitualStarted;
        GameEvents.RitualEnded -= OnRitualEnded;
        GameEvents.VillagerAwakened -= OnVillagerAwakened;

        ritualActive = false;
        RestoreDebateMaterial();

        if (IsPlaying)
        {
            EndDialogue(false);
        }
        else if (I == this && dialogueRoot != null)
        {
            dialogueRoot.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        RestoreDebateMaterial();
        if (debateBoldMaterial != null) Destroy(debateBoldMaterial);
        if (statusRoot != null) Destroy(statusRoot);
        if(I == this)
        {
            I = null;
        }
    }

    public void Play(string key)
    {
        Debug.Log("대화 시작 요청: " + key);
        TryPlay(key);
    }

    public bool TryPlay(string key, Action completed = null)
    {
        DialogueLine[] lines = DialogueData.getLines(key);

        if (lines == null)
        {
            return false;
        }

        if (key.StartsWith("clue_", StringComparison.Ordinal))
        {
            foreach (DialogueLine line in lines)
            {
                line.portrait = "player";
            }
        }

        return PlayLines(lines, completed);
    }

    public bool TryPlayIndexed(string key, int index, Action completed = null)
    {
        return PlayLines(DialogueData.getLines(key, index), completed);
    }

    public bool PlayLines(DialogueLine[] lines, Action completed = null)
    {
        return PlayLines(lines, completed, false);
    }

    // 오프닝은 지문과 시스템 안내도 타이핑한다. 일반 NPC 대사는 기본 타이핑.
    public bool PlayLines(DialogueLine[] lines, Action completed, bool openingTyping)
    {
        if (IsPlaying || lines == null || !isActiveAndEnabled)
        {
            return false;
        }

        if(lines.Length == 0)
        {
            completed?.Invoke();

            return true;
        }

        debatePromptActive = false;
        debatePromptTyping = false;
        RestoreDebateMaterial();
        bodyText.richText = false;
        currentLines = lines;
        useOpeningTyping = openingTyping;
        currnetIndex = 0;
        onComplete = completed;

        IsPlaying = true;
        lastZFrame = Time.frameCount;

        GameState.I.InDialogue = true;

        dialogueRoot.SetActive(true);
        // 탐색 안내용 확장 영역과 Overflow는 대사 페이지에 남기지 않는다.
        bodyText.rectTransform.sizeDelta = baseBodySize;
        bodyText.overflowMode = TextOverflowModes.Page;
        if (idleLocation != null) idleLocation.gameObject.SetActive(false);

        ShowLine();
        // 테두리는 그대로 두고 초상화·이름표·본문만 0.15초 페이드인.
        hudFadeProgress = 0f;
        SetHudContentAlpha(0f);

        return true;
    }

    void Update()
    {
        UpdateStatusNotices();
        if (hudFadeProgress < 1f)
        {
            hudFadeProgress = Mathf.Clamp01(hudFadeProgress + Time.unscaledDeltaTime / HudFadeSeconds);
            SetHudContentAlpha(hudFadeProgress);
        }

        if (debatePromptActive)
        {
            if (debatePromptTyping && visibleChars < pageEnd)
            {
                int before = Mathf.FloorToInt(visibleChars);
                visibleChars = Mathf.Min(pageEnd, visibleChars + typingSpeed * Time.unscaledDeltaTime);
                bodyText.maxVisibleCharacters = Mathf.FloorToInt(visibleChars);
                if (Mathf.FloorToInt(visibleChars) > before && Time.unscaledTime >= nextTypingSound)
                {
                    AudioManager.I?.Play(Sfx.Text);
                    nextTypingSound = Time.unscaledTime + 0.1f;
                }
            }
            return;
        }

        if (!IsPlaying)
        {
            if (!ShowsExplorationHud) return;
            // 다른 초기화/컷신에서 기본 UI를 껐더라도 탐색 상태에 들어오면 복원.
            // 대화 상태에는 절대 기본 화면을 덮어쓰지 않는다.
            if (dialogueRoot != null && bodyText != null &&
                (!dialogueRoot.activeSelf || !bodyText.gameObject.activeSelf ||
                 (dialogueBox != null && !dialogueBox.gameObject.activeSelf) ||
                 !bodyText.enabled || bodyText.text != CurrentIdleHint ||
                 (idlePortrait != null && (!portrait.gameObject.activeSelf ||
                     !portrait.enabled || portrait.sprite != idlePortrait))))
                ShowIdleHud();
            else UpdateIdleLocation();
            return;
        }

        if (ritualActive || GameState.I == null || GameState.I.InputLocked)
        {
            return;
        }

        if(Input.GetKeyDown(KeyCode.Z) && !ZConsumedThisFrame)
        {
            lastZFrame = Time.frameCount;

            if(visibleChars < pageEnd)
            {
                CompletePage();
            }
            else if(pageIndex < pageCount)
            {
                ShowPage(pageIndex + 1);
            }
            else
            {
                currnetIndex++;

                if(currnetIndex < currentLines.Length)
                {
                    ShowLine();
                }
                else
                {
                    EndDialogue(true);
                }

                return;
            }

            // Z 입력은 문장 완성 또는 페이지 이동만 처리한다.
            return;
        }

        // 키를 누르지 않아도 실제 타이핑이 진행되도록 (일반 대사/오프닝/slow 연출).
        if(visibleChars < pageEnd)
        {
            int previousVisible = Mathf.FloorToInt(visibleChars);
            visibleChars = Mathf.Min(pageEnd, visibleChars + currentSpeed * Time.unscaledDeltaTime);
            bodyText.maxVisibleCharacters = Mathf.FloorToInt(visibleChars);

            if(playTypingSound && Mathf.FloorToInt(visibleChars) > previousVisible &&
                Time.unscaledTime >= nextTypingSound)
            {
                AudioManager.I?.Play(Sfx.Text);
                nextTypingSound = Time.unscaledTime + 0.10f;
            }

            if(visibleChars >= pageEnd)
                CompletePage();
        }
    }

    // 토론 선택 화면은 기존 대사창·Galmuri·초상화를 재사용하지만 일반 Z 진행은 하지 않는다.
    public void ShowDebatePrompt(DialogueLine line, string title, string content, bool typeText, bool playFx, Sprite evidenceIcon = null, bool richText = false)
    {
        if (IsPlaying || !isActiveAndEnabled || line == null) return;
        debatePromptActive = true;
        debatePromptTyping = typeText;
        dialogueRoot.SetActive(true);
        if (dialogueBox != null) dialogueBox.gameObject.SetActive(true);
        if (idleLocation != null) idleLocation.gameObject.SetActive(false);
        bodyText.gameObject.SetActive(true);
        bodyText.enabled = true;
        nameText.text = title;
        nameText.color = GameTextPalette.White;
        nameText.gameObject.SetActive(true);
        if (nameTag != null) nameTag.SetActive(true);
        ShowPortrait(line);
        if (evidenceIcon != null)
        {
            portrait.sprite = evidenceIcon;
            portrait.rectTransform.localScale = portraitBaseScale;
            portrait.preserveAspect = true;
            portrait.SetAllDirty();
        }
        hudFadeProgress = 1f;
        SetHudContentAlpha(1f);
        if (nextIndicator != null) nextIndicator.SetActive(false);

        bodyText.rectTransform.sizeDelta = new Vector2(baseBodySize.x, Mathf.Max(baseBodySize.y, 45f));
        bodyText.overflowMode = TextOverflowModes.Overflow;
        bodyText.fontSize = Mathf.Min(baseFontSize, 9f);
        bodyText.color = GameTextPalette.White;
        bodyText.pageToDisplay = 1;
        bodyText.maxVisibleCharacters = int.MaxValue;
        // 반박 가능한 구절의 볼드만 강화. 일반 글자 두께와 단서 설명은 그대로.
        SetDebateBoldMaterial(richText && content != null && content.Contains("<b>"));
        bodyText.richText = richText;
        bodyText.text = content;
        // 긴 단서 설명도 다음 페이지 없이 대사창 안에 맞춤.
        Rect area = bodyText.rectTransform.rect;
        while (bodyText.fontSize > 6f &&
               bodyText.GetPreferredValues(content, area.width, 0f).y > area.height)
            bodyText.fontSize -= 0.5f;
        bodyText.ForceMeshUpdate();
        pageEnd = bodyText.textInfo.characterCount;
        visibleChars = typeText ? 0f : pageEnd;
        bodyText.maxVisibleCharacters = Mathf.FloorToInt(visibleChars);
        nextTypingSound = Time.unscaledTime;
        if (playFx && line.fx != null)
            foreach (string fx in line.fx) FxRequested?.Invoke(fx);
    }

    // TMP SDF 셰이더에서 _WeightBold는 <b> 글자에만 적용된다.
    // 프로젝트의 공용 폰트 재질을 수정하지 않고 대사창에만 임시 복사본을 사용한다.
    private void SetDebateBoldMaterial(bool useBold)
    {
        if (!useBold)
        {
            RestoreDebateMaterial();
            return;
        }
        if (bodyText == null) return;
        var source = bodyText.fontSharedMaterial;
        if (source == null || source == debateBoldMaterial || !source.HasProperty("_WeightBold")) return;

        if (debateBoldMaterial == null || debateBaseMaterial != source)
        {
            if (debateBoldMaterial != null) Destroy(debateBoldMaterial);
            debateBaseMaterial = source;
            debateBoldMaterial = new Material(source) { name = "Debate Strong Bold (Runtime)" };
            debateBoldMaterial.SetFloat("_WeightBold", Mathf.Max(1.5f, source.GetFloat("_WeightBold")));
        }
        bodyText.fontSharedMaterial = debateBoldMaterial;
        bodyText.UpdateMeshPadding();
    }

    private void RestoreDebateMaterial()
    {
        if (bodyText == null || debateBoldMaterial == null || debateBaseMaterial == null) return;
        if (bodyText.fontSharedMaterial != debateBoldMaterial) return;
        bodyText.fontSharedMaterial = debateBaseMaterial;
        bodyText.UpdateMeshPadding();
    }

    public void HideDebatePrompt()
    {
        if (!debatePromptActive) return;
        debatePromptActive = false;
        debatePromptTyping = false;
        RestoreDebateMaterial();
        bodyText.richText = false;
        if (!IsPlaying && isActiveAndEnabled) ShowIdleHud();
    }

    private void ShowLine()
    {
        DialogueLine line = currentLines[currnetIndex];

        nameText.text = line.speaker;
        nameText.color = UsesEndingCutsceneLayout ? GameTextPalette.BlueGray : GameTextPalette.White;
        bool hasSpeaker = !string.IsNullOrEmpty(line.speaker);
        nameText.gameObject.SetActive(hasSpeaker);
        if (nameTag != null) nameTag.SetActive(hasSpeaker && !UsesEndingCutsceneLayout);

        ShowPortrait(line);

        ApplyTextEffects(line);

        Canvas.ForceUpdateCanvases();
        DialoguePagination.Build(bodyText, string.IsNullOrEmpty(line.displayText) ? line.text : line.displayText, linePages);
        pageCount = linePages.Count;

        ShowPage(1);

        if(line.fx != null)
        {
            foreach(string fx in line.fx)
            {
                FxRequested?.Invoke(fx);
            }
        }
    }

    private void ShowPage(int page)
    {
        pageIndex = Mathf.Clamp(page, 1, linePages.Count);

        // 매 페이지를 별도의 문자열로 표시하고 타이핑 카운터도 0부터 시작한다.
        // 화자와 FX는 원래 대사 하나를 유지 (페이지를 넘겨도 효과음을 다시 실행하지 않음).
        bodyText.text = linePages[pageIndex - 1];
        bodyText.pageToDisplay = 1;
        bodyText.maxVisibleCharacters = int.MaxValue;
        bodyText.ForceMeshUpdate();

        pageEnd = bodyText.textInfo.characterCount;
        visibleChars = instantTyping ? pageEnd : 0f;
        nextTypingSound = Time.unscaledTime;

        bodyText.maxVisibleCharacters = Mathf.FloorToInt(visibleChars);
        nextIndicator.SetActive(visibleChars >= pageEnd);
    }

    private void CompletePage()
    {
        visibleChars = pageEnd;

        bodyText.maxVisibleCharacters = pageEnd;
        nextIndicator.SetActive(true);
    }

    private static string ResolvePortraitId(DialogueLine line)
    {
        // 일부 '나' 대사의 portrait 값이 null이다. 화자 이름으로 누락된 ID를 보완.
        if (line.speaker == "나") return "player";
        if (!string.IsNullOrEmpty(line.portrait)) return line.portrait;
        switch (line.speaker)
        {
            case "정 씨": return "jeong";
            case "최 씨": return "choi";
            case "박 씨": return "park";
            case "한 씨": return "han";
            case "이장님": return "chief";
            default: return null;
        }
    }

    private void ShowPortrait(DialogueLine line)
    {
        if (UsesEndingCutsceneLayout)
        {
            if (portrait != null) portrait.gameObject.SetActive(false);
            return;
        }
        string id = ResolvePortraitId(line);
        Sprite sprite = GetPortrait(id);

        // 실제 Portrait_player.png는 이미 왼쪽을 향한다.
        // 다시 반전하면 오른쪽을 보게 되므로 주인공은 원본을 유지한다.
        // 오른쪽을 바라보는 신도 이미지는 깨어났을 때만 반전한다.
        bool flip = id != null && id != "player" &&
            GameState.I != null && GameState.I.Awakened.Contains(id);

        // 지문처럼 화자 초상화가 없는 줄도 빈칸이 아니라 문양으로 유지.
        Sprite display = sprite != null ? sprite : (ShowsExplorationHud ? idlePortrait : null);
        portrait.sprite = display;
        portrait.enabled = true;
        portrait.color = Color.white;
        portrait.preserveAspect = true;
        portrait.gameObject.SetActive(display != null);

        Vector3 scale = portraitBaseScale;
        scale.x *= flip && sprite != null ? -1f : 1f;
        portrait.rectTransform.localScale = scale;
        portrait.SetAllDirty();
    }

    private void OnVillagerAwakened(string id)
    {
        // 깨어나는 이벤트가 현재 대사 중 발생했어도 즉시 방향을 갱신한다.
        if (IsPlaying && currentLines != null && currnetIndex < currentLines.Length &&
            ResolvePortraitId(currentLines[currnetIndex]) == id)
            ShowPortrait(currentLines[currnetIndex]);
    }

    private static CanvasGroup GetFadeGroup(GameObject obj)
    {
        var group = obj.GetComponent<CanvasGroup>();
        return group != null ? group : obj.AddComponent<CanvasGroup>();
    }

    private void SetHudContentAlpha(float alpha)
    {
        if (portraitFade != null) portraitFade.alpha = alpha;
        if (nameFade != null) nameFade.alpha = alpha;
        if (bodyFade != null) bodyFade.alpha = alpha;
        if (nameTagFade != null) nameTagFade.alpha = alpha;
    }

    private void RaisePortraitFrameOrder()
    {
        // 실제 Village의 DialogueRoot 직속 초상화 프레임만 캐릭터 위에 둔다.
        // 게임 화면 배경/HUD 전체나 NPC의 SpriteRenderer는 건드리지 않는다.
        var frame = dialogueRoot.transform.Find("UI_PortraitFrame");
        if (frame == null) return;
        var frameRenderer = frame.GetComponent<SpriteRenderer>();
        if (frameRenderer != null)
            frameRenderer.sortingOrder = Mathf.Max(frameRenderer.sortingOrder, 10);
    }

    private void CreateIdleLocation()
    {
        // 100x100 UI_PortraitIdle 그림의 아래 20px 여백에만 장소명 배치.
        idleLocation = Instantiate(nameText, portrait.rectTransform, false);
        idleLocation.name = "IdleLocation";
        idleLocation.raycastTarget = false;
        idleLocation.alignment = TextAlignmentOptions.Center;
        idleLocation.enableAutoSizing = true;
        idleLocation.fontSize = 10f;
        idleLocation.fontSizeMin = 7f;
        idleLocation.fontSizeMax = 10f;
        idleLocation.enableWordWrapping = false;
        idleLocation.overflowMode = TextOverflowModes.Ellipsis;
        idleLocation.color = GameTextPalette.LightBlueGray;

        var rect = idleLocation.rectTransform;
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(-4f, 19f);
        rect.localScale = Vector3.one;
    }

    // 기존 HUD/대사 Canvas의 구성을 바꾸지 않고, 480×270 게임 디자인 좌표에
    // 비상호작용 안내 패널을 생성한다. 게임오버와 인트로보다 아래에 렌더링.
    private void CreateStatusNotices()
    {
        statusRoot = new GameObject("[Status Notices]", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler));
        statusRoot.layer = 5;
        var canvas = statusRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20010;
        canvas.pixelPerfect = true;
        var scaler = statusRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480f, 270f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var panelObject = new GameObject("Notice Panel", typeof(RectTransform), typeof(Image));
        panelObject.layer = 5;
        statusPanel = (RectTransform)panelObject.transform;
        statusPanel.SetParent(statusRoot.transform, false);
        statusPanel.anchorMin = statusPanel.anchorMax = new Vector2(0.5f, 0.5f);
        statusPanel.pivot = new Vector2(0.5f, 1f);
        statusPanel.anchoredPosition = new Vector2(0f, 124f);
        statusPanel.sizeDelta = new Vector2(280f, 24f);
        var background = panelObject.GetComponent<Image>();
        background.color = new Color32(20, 28, 41, 235);
        background.raycastTarget = false;

        var label = new GameObject("Notice Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        label.layer = 5;
        var rect = (RectTransform)label.transform;
        rect.SetParent(statusPanel, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(7f, 3f);
        rect.offsetMax = new Vector2(-7f, -3f);
        statusText = label.GetComponent<TextMeshProUGUI>();
        statusText.font = bodyText.font;
        statusText.fontSize = 10f;
        statusText.enableAutoSizing = false;
        statusText.enableWordWrapping = false;
        statusText.overflowMode = TextOverflowModes.Ellipsis;
        statusText.richText = true;
        statusText.color = GameTextPalette.White;
        // 수치와 이유는 같은 줄에 두고 글자의 실제 높이 기준으로 패널 세로 중앙에 정렬.
        statusText.alignment = TextAlignmentOptions.MidlineLeft;
        statusText.lineSpacing = 2f;
        statusText.raycastTarget = false;
        panelObject.SetActive(false);
    }

    private void OnStatusNotice(string value, string reason, bool warning)
    {
        if (statusPanel == null || statusText == null) return;
        string color = ColorUtility.ToHtmlStringRGB(warning ?
            (Color)GameTextPalette.Red : (Color)GameTextPalette.LightBlueGray);
        statusEntries.Add(new StatusEntry
        {
            Text = $"<color=#{color}>{value}</color>  ·  {reason}",
            Expires = Time.unscaledTime + StatusSeconds
        });

        // 한 박수에서 방향 실패와 이동 위반이 동시에 발생해도 각각 표시.
        if (statusEntries.Count > MaxStatusEntries) statusEntries.RemoveAt(0);
        RefreshStatusNotices();
    }

    private void UpdateStatusNotices()
    {
        if (statusEntries.Count == 0) return;
        if (statusEntries.RemoveAll(entry => Time.unscaledTime >= entry.Expires) > 0)
            RefreshStatusNotices();
    }

    private void OnStatusDayStarted(int day) => ClearStatusNotices();

    private void ClearStatusNotices()
    {
        statusEntries.Clear();
        RefreshStatusNotices();
    }

    private void RefreshStatusNotices()
    {
        if (statusPanel == null || statusText == null) return;
        bool hasNotice = statusEntries.Count > 0;
        statusPanel.gameObject.SetActive(hasNotice);
        if (!hasNotice) return;
        statusPanel.sizeDelta = new Vector2(280f, 8f + 16f * statusEntries.Count);
        statusText.text = string.Join("\n", statusEntries.Select(entry => entry.Text));
    }

    private void ShowIdleHud()
    {
        if (dialogueRoot == null || portrait == null || bodyText == null || nameText == null) return;
        RestoreDebateMaterial();
        if (!ShowsExplorationHud)
        {
            dialogueRoot.SetActive(false);
            return;
        }
        dialogueRoot.SetActive(true);
        if (dialogueBox != null) dialogueBox.gameObject.SetActive(true);
        bodyText.gameObject.SetActive(true);
        bodyText.enabled = true;
        hudFadeProgress = 1f;
        SetHudContentAlpha(1f);

        portrait.rectTransform.localScale = portraitBaseScale;
        portrait.sprite = idlePortrait;
        portrait.enabled = true;
        portrait.color = Color.white;
        portrait.preserveAspect = true;
        portrait.gameObject.SetActive(idlePortrait != null);
        portrait.SetAllDirty();

        nameText.gameObject.SetActive(false);
        if (nameTag != null) nameTag.SetActive(false);

        if (idleLocation != null)
        {
            idleLocation.gameObject.SetActive(true);
            UpdateIdleLocation();
        }

        // 탐색 안내 3줄을 대사 페이지처럼 나누지 않고 한 번에 표시한다.
        // 대사창 안의 여유 공간까지 사용하되 대화가 시작되면 원래 크기로 복원된다.
        bodyText.rectTransform.sizeDelta = new Vector2(baseBodySize.x, Mathf.Max(baseBodySize.y, 45f));
        bodyText.overflowMode = TextOverflowModes.Overflow;
        string description = CurrentInventoryDescription;
        bool showingDescription = !string.IsNullOrEmpty(description);
        bodyText.text = showingDescription ? description : CurrentIdleHint;
        bodyText.fontSize = Mathf.Min(baseFontSize, 9f);
        bodyText.color = showingDescription ? GameTextPalette.White : GameTextPalette.BlueGray;
        bodyText.pageToDisplay = 1;
        bodyText.maxVisibleCharacters = int.MaxValue;

        // 긴 설명도 잘리지 않게 기존 대사창 크기에 맞춘다.
        if (showingDescription)
        {
            Rect area = bodyText.rectTransform.rect;
            while (bodyText.fontSize > 6f &&
                   bodyText.GetPreferredValues(description, area.width, 0f).y > area.height)
                bodyText.fontSize -= 0.5f;
        }
        bodyText.ForceMeshUpdate();
        if (nextIndicator != null) nextIndicator.SetActive(false);
    }

    private void UpdateIdleLocation()
    {
        if (idleLocation == null || !idleLocation.gameObject.activeSelf) return;
        var map = MapTransitionManager.I;
        var area = map != null ? map.CurrentArea : null;
        string location;
        switch (area != null ? area.name : "")
        {
            case "EmptyHouseInterior": location = "광장 옆 빈집"; break;
            case "GukbapInterior": location = "국밥집"; break;
            case "ShrineInterior": location = "사당"; break;
            case "StorageInterior": location = "창고"; break;
            case "ChiefHall": location = "이장님 집 대청"; break;
            case "ChiefStudy": location = "이장님 집 서재"; break;
            case "ChiefBackRoom": location = "이장님 집 뒷방"; break;
            case "ChiefPhoneRoom": location = "휴대폰 보관실"; break;
            case "Harbor": location = "항구"; break;
            default: location = "마을"; break;
        }
        if (idleLocation.text != location) idleLocation.text = location;
    }

    private Sprite GetPortrait(string id)
    {
        // 깨어난 주민은 눈 뜬 초상화 (Portrait_○○_eyes_open). 그림이 없으면 원래 초상화
        if (id != null && hudArt != null && GameState.I != null && GameState.I.Awakened.Contains(id))
        {
            var open = hudArt.EyesOpen(id);
            if (open != null) return open;
        }

        switch (id)
        {
            case "player": return playerPortrait;
            case "jeong": return jeongPortrait;
            case "choi": return choiPortrait;
            case "park": return parkPortrait;
            case "han": return hanPortrait;
            case "chief": return chiefPortrait;
            default: return null;
        }
    }

    private void ApplyTextEffects(DialogueLine line)
    {
        bool big = line.fx != null && line.fx.Contains("big");
        bool slow = line.fx != null && line.fx.Contains("slow");
        bool small = line.fx != null && line.fx.Contains("small");

        currentSpeed = UsesEndingCutsceneLayout ? (slow ? 16f : 42f) : (slow ? typingSpeed * 0.5f : typingSpeed);
        // 일반 대화(나의 독백 포함)는 별도 오프닝 옵션 없이도 타이핑한다.
        // 일반 시스템 안내/지문의 즉시 표시 및 Hall의 big 단독 순간 강조는 유지.
        bool spoken = line.type == "line" || line.type == "thought" || !string.IsNullOrEmpty(line.speaker);
        bool shouldType = useOpeningTyping || spoken || UsesEndingCutsceneLayout;
        instantTyping = !slow && (!shouldType || (big && !ShowsExplorationHud && !UsesEndingCutsceneLayout));
        playTypingSound = !instantTyping && line.type != "narration";

        // 매 줄 원래 글자 크기부터 다시 계산 (강조가 다음 대사에 남지 않음).
        bodyText.fontSize = baseFontSize * (big ? 1.5f : small ? 0.8f : 1f);
        bool red = line.fx != null && line.fx.Contains("red");
        bodyText.color = GameTextPalette.DialogueColor(red, small && !big, line.type == "system");
    }

    private void EndDialogue(bool notify)
    {
        IsPlaying = false;
        useOpeningTyping = false;
        playTypingSound = false;
        linePages.Clear();

        // 대화 종료 후 프레임을 끄지 않고 기본 HUD로 복귀.
        // 컴포넌트가 비활성화/파괴되는 경우에만 기존처럼 숨긴다.
        if (notify && isActiveAndEnabled) ShowIdleHud();
        else if (dialogueRoot != null) dialogueRoot.SetActive(false);

        if(GameState.I != null)
        {
            GameState.I.InDialogue = false;
        }

        Action completed = onComplete;
        onComplete = null;

        if (notify)
        {
            completed?.Invoke();
        }
    }

    //의식 시작: 대화 진행 일시정지
    private void OnRitualStarted(Landmark landmark)
    {
        ritualActive = true;
    }

    //의식 종료: 대화 진행 재개
    private void OnRitualEnded(bool success)
    {
        ritualActive = false;
    }
}
