using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

[DefaultExecutionOrder(-100)]
public class ClueInventoryUI : MonoBehaviour
{
    public static ClueInventoryUI I { get; private set; }

    [Header("인벤토리 UI")]
    [SerializeField] private GameObject inventoryPanel;
    [SerializeField] private GameObject slotRoot;
    [SerializeField] private Image[] slots;

    [Header("슬롯 스프라이트")]
    [SerializeField] private Sprite normalSlotSprite;
    [SerializeField] private Sprite selectedSlotSprite;

    [Header("아이템 이름")]
    [SerializeField] private TMP_Text itemNameText;

    [Header("아이템 스프라이트")]
    [SerializeField] private Sprite[] itemSprites;

    public bool IsSelecting { get; private set; }

    public ClueInfo SelectedClue =>
        IsSelecting && displayedClues != null &&
        selectedIndex >= 0 &&
        selectedIndex < displayedClues.Length
            ? displayedClues[selectedIndex] : null;

    private const int Columns = 2;

    private int selectedIndex;

    private Image[] icons;
    private ClueInfo[] displayedClues;

    private Dictionary<string, Sprite> spriteMap
        = new Dictionary<string, Sprite>();

    public Sprite GetClueIcon(ClueInfo clue)
    {
        if (clue == null || string.IsNullOrEmpty(clue.icon))
        {
            return null;
        }

        return spriteMap.TryGetValue(clue.icon, out Sprite icon)
            ? icon : null;
    }

    private void Awake()
    {
        I = this;

        inventoryPanel.SetActive(true);
        slotRoot.SetActive(true);

        foreach (Sprite sprite in itemSprites)
        {
            if (sprite != null)
            {
                spriteMap[sprite.name] = sprite;
            }
        }

        icons = new Image[slots.Length];
        displayedClues = new ClueInfo[slots.Length];

        // 각 슬롯 내부에 아이템 표시용 UI Image 생성
        for (int i = 0; i < slots.Length; i++)
        {
            GameObject iconObject = new GameObject(
                "Icon",
                typeof(RectTransform),
                typeof(Image)
            );

            iconObject.layer = slots[i].gameObject.layer;

            iconObject.transform.SetParent(
                slots[i].transform, false
            );

            RectTransform rect =
                iconObject.GetComponent<RectTransform>();

            // 슬롯 크기의 85% 영역 사용
            rect.anchorMin = new Vector2(0.075f, 0.075f);
            rect.anchorMax = new Vector2(0.925f, 0.925f);

            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            rect.localScale = Vector3.one;

            Image icon = iconObject.GetComponent<Image>();

            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.enabled = false;

            slots[i].raycastTarget = false;

            icons[i] = icon;
        }

        SetSelecting(false);
    }

    private void OnEnable()
    {
        GameEvents.RitualStarted += OnRitualStarted;
    }

    private void OnDisable()
    {
        GameEvents.RitualStarted -= OnRitualStarted;

        IsSelecting = false;
    }

    private void OnDestroy()
    {
        if (I == this)
        {
            I = null;
        }
    }

    private void Update()
    {
        if (GameState.I == null)
        {
            return;
        }

        // 대화, 컷신, 의식 중에는 선택 불가
        if (GameState.I.InDialogue ||
            GameState.I.InputLocked ||
            (RitualManager.I != null &&
             RitualManager.I.IsActive))
        {
            if (IsSelecting)
            {
                SetSelecting(false);
            }

            return;
        }

        // E키: 인벤토리 선택 모드 전환
        if (Input.GetKeyDown(KeyCode.E))
        {
            SetSelecting(!IsSelecting);
            return;
        }

        if (!IsSelecting)
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.UpArrow))
        {
            MoveSelection(0, -1);
        }
        else if (Input.GetKeyDown(KeyCode.DownArrow))
        {
            MoveSelection(0, 1);
        }
        else if (Input.GetKeyDown(KeyCode.LeftArrow))
        {
            MoveSelection(-1, 0);
        }
        else if (Input.GetKeyDown(KeyCode.RightArrow))
        {
            MoveSelection(1, 0);
        }
    }

    private void LateUpdate()
    {
        Refresh();
    }

    private void SetSelecting(bool selecting)
    {
        IsSelecting = selecting;

        if (selecting)
        {
            selectedIndex = 0;
        }

        RefreshSelection();
    }

    private void MoveSelection(int x, int y)
    {
        int column = selectedIndex % Columns;
        int row = selectedIndex / Columns;

        int nextColumn = column + x;
        int nextRow = row + y;

        if (nextColumn < 0 ||
            nextColumn >= Columns ||
            nextRow < 0)
        {
            return;
        }

        int nextIndex = nextRow * Columns + nextColumn;

        if (nextIndex >= slots.Length)
        {
            return;
        }

        selectedIndex = nextIndex;

        RefreshSelection();
    }

    // 슬롯 선택 이미지 및 아이템 이름 갱신
    private void RefreshSelection()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            bool selected =
                IsSelecting && i == selectedIndex;

            slots[i].sprite = selected
                ? selectedSlotSprite
                : normalSlotSprite;
        }

        ClueInfo clue = SelectedClue;

        itemNameText.text = clue != null
            ? clue.name
            : "";

        itemNameText.gameObject.SetActive(
            IsSelecting && clue != null
        );
    }

    // 현재 소지한 단서 표시
    public void Refresh()
    {
        if (GameState.I == null)
        {
            return;
        }

        int slotIndex = 0;

        foreach (ClueInfo clue in ClueData.GetAll())
        {
            if (!ClueData.IsOwned(clue.id))
            {
                continue;
            }

            if (slotIndex >= icons.Length)
            {
                break;
            }

            displayedClues[slotIndex] = clue;

            SetIcon(slotIndex, GetClueIcon(clue));

            slotIndex++;
        }

        // 빈 슬롯 초기화
        for (int i = slotIndex; i < icons.Length; i++)
        {
            displayedClues[i] = null;

            SetIcon(i, null);
        }

        RefreshSelection();
    }

    private void SetIcon(int index, Sprite sprite)
    {
        Image icon = icons[index];

        icon.sprite = sprite;
        icon.enabled = sprite != null;
    }

    private void OnRitualStarted(Landmark landmark)
    {
        SetSelecting(false);
    }
}