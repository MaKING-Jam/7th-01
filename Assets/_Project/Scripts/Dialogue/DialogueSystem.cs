using System;
using System.Linq;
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
    public bool ZConsumedThisFrame => lastZFrame == Time.frameCount;

    public event Action<string> FxRequested;

    private DialogueLine[] currentLines;
    private int currnetIndex;
    private int lastZFrame = -1;

    private bool ritualActive;
    private bool instantTyping;
    private float baseFontSize;
    private float currentSpeed;
    private float visibleChars;

    private int pageIndex;
    private int pageCount;
    private int pageEnd;

    private Action onComplete;

    private void Awake()
    {
        if(I != null && I != this)
        {
            enabled = false;

            return;
        }

        I = this;

        baseFontSize = bodyText.fontSize;

        bodyText.enableAutoSizing = false;
        bodyText.enableWordWrapping = true;
        bodyText.overflowMode = TextOverflowModes.Page;

        dialogueRoot.SetActive(false);
    }

    private void OnEnable()
    {
        GameEvents.RitualStarted += OnRitualStarted;
        GameEvents.RitualEnded += OnRitualEnded;
    }

    private void OnDisable()
    {
        GameEvents.RitualStarted -= OnRitualStarted;
        GameEvents.RitualEnded -= OnRitualEnded;

        ritualActive = false;

        if (IsPlaying)
        {
            EndDialogue(false);
        }
    }

    private void OnDestroy()
    {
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
        if (IsPlaying || lines == null || !isActiveAndEnabled)
        {
            return false;
        }

        if(lines.Length == 0)
        {
            completed?.Invoke();

            return true;
        }

        currentLines = lines;
        currnetIndex = 0;
        onComplete = completed;

        IsPlaying = true;
        lastZFrame = Time.frameCount;

        GameState.I.InDialogue = true;

        dialogueRoot.SetActive(true);

        ShowLine();

        return true;
    }

    void Update()
    {
        if(!IsPlaying || ritualActive || GameState.I.InputLocked)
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

            if(visibleChars < pageEnd)
            {
                visibleChars = Mathf.Min(pageEnd, visibleChars + currentSpeed * Time.unscaledDeltaTime);

                bodyText.maxVisibleCharacters = Mathf.FloorToInt(visibleChars);

                if(visibleChars >= pageEnd)
                {
                    CompletePage();
                }
            }
        }
    }

    private void ShowLine()
    {
        DialogueLine line = currentLines[currnetIndex];

        nameText.text = line.speaker;
        nameText.gameObject.SetActive(!string.IsNullOrEmpty(line.speaker));

        ShowPortrait(line);

        ApplyTextEffects(line);

        bodyText.text = line.text;
        bodyText.pageToDisplay = 1;
        bodyText.maxVisibleCharacters = int.MaxValue;

        Canvas.ForceUpdateCanvases();
        bodyText.ForceMeshUpdate();

        pageCount = Mathf.Max(1, bodyText.textInfo.pageCount);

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
        pageIndex = page;
        bodyText.pageToDisplay = page;

        int first = 0;
        int count = bodyText.textInfo.characterCount;

        pageEnd = 0;

        if(count > 0 && bodyText.textInfo.pageCount >= page)
        {
            TMP_PageInfo info = bodyText.textInfo.pageInfo[page - 1];

            first = Mathf.Clamp(info.firstCharacterIndex, 0, count);

            pageEnd = Mathf.Clamp(info.lastCharacterIndex + 1, first, count);
        }

        visibleChars = instantTyping ? pageEnd : first;

        bodyText.maxVisibleCharacters = Mathf.FloorToInt(visibleChars);
        nextIndicator.SetActive(visibleChars >= pageEnd);
    }

    private void CompletePage()
    {
        visibleChars = pageEnd;

        bodyText.maxVisibleCharacters = pageEnd;
        nextIndicator.SetActive(true);
    }

    private void ShowPortrait(DialogueLine line)
    {
        string id = line.portrait;
        Sprite sprite = GetPortrait(id);

        bool flip = line.speaker == "나" || id == "player" || (!string.IsNullOrEmpty(id) && GameState.I.Awakened.Contains(id));

        portrait.gameObject.SetActive(sprite != null);
        portrait.sprite = sprite;
        portrait.preserveAspect = true;

        portrait.rectTransform.localScale = flip ? new Vector3(-1, 1, 1) : Vector3.one;
    }

    private Sprite GetPortrait(string id)
    {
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
        // 기본 출력 설정 초기화
        currentSpeed = typingSpeed;
        instantTyping = true;
        bodyText.fontSize = baseFontSize;

        bodyText.color = line.type == "system" ? new Color32(201, 160, 106, 255) : new Color32(242, 236, 223, 255);

        // 추후 대사별 FX 연출 추가
    }

    private void EndDialogue(bool notify)
    {
        IsPlaying = false;

        if(dialogueRoot != null)
        {
            dialogueRoot.SetActive(false);
        }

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
