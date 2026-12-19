using System.Collections.Generic;
using UnityEngine;
using TMPro;

[DefaultExecutionOrder(-100)]
public class ClueInventoryUI : MonoBehaviour
{
    public static ClueInventoryUI I { get; private set; }

    [Header("인벤토리 UI")]
    [SerializeField] private GameObject inventoryPanel;
    [SerializeField] private GameObject slotRoot;
    [SerializeField] private SpriteRenderer[] slots;

    [Header("슬롯 스프라이트")]
    [SerializeField] private Sprite normalSlotSprite;
    [SerializeField] private Sprite selectedSlotSprite;

    [Header("아이템 이름")]
    [SerializeField] private TMP_Text itemNameText;

    [Header("아이템 스프라이트")]
    [SerializeField] private Sprite[] itemSprites;

    public bool IsSelecting { get; private set; }

    // 선택된 슬롯의 단서 정보만 공개. 이름 표시 위치와 슬롯 배치는 그대로 둔다.
    public ClueInfo SelectedClue =>
        IsSelecting && displayedClues != null &&
        selectedIndex >= 0 && selectedIndex < displayedClues.Length
            ? displayedClues[selectedIndex] : null;

    private const int Columns = 2;

    private int selectedIndex;

    private SpriteRenderer[] icons;
    private ClueInfo[] displayedClues;

    private Dictionary<string, Sprite> spriteMap
        = new Dictionary<string, Sprite>();

    // 토론 제시 창에서도 인벤토리의 기존 원본 아이콘을 사용한다.
    public Sprite GetClueIcon(ClueInfo clue)
    {
        if (clue == null || string.IsNullOrEmpty(clue.icon)) return null;
        return spriteMap.TryGetValue(clue.icon, out Sprite icon) ? icon : null;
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

        icons = new SpriteRenderer[slots.Length];
        displayedClues = new ClueInfo[slots.Length];

        // 아이템 표시용 SpriteRenderer 생성
        for (int i = 0; i < slots.Length; i++)
        {
            GameObject iconObject = new GameObject("Icon");

            iconObject.transform.SetParent(
                slots[i].transform, false
            );

            SpriteRenderer icon =
                iconObject.AddComponent<SpriteRenderer>();

            icon.sortingLayerID =
                slots[i].sortingLayerID;

            icon.sortingOrder =
                slots[i].sortingOrder + 1;

            icon.sharedMaterial =
                slots[i].sharedMaterial;

            icon.enabled = false;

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

        // 방향키로 슬롯 이동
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

    // 선택 모드 켜기 / 끄기
    private void SetSelecting(bool selecting)
    {
        IsSelecting = selecting;

        if (selecting)
        {
            selectedIndex = 0;
        }

        RefreshSelection();
    }

    // 선택한 슬롯 이동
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

    // 슬롯 강조 이미지 및 아이템 이름 갱신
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

    // 현재 소지한 단서를 인벤토리에 표시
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

            // 슬롯에 어떤 단서가 있는지 저장
            displayedClues[slotIndex] = clue;

            spriteMap.TryGetValue(
                clue.icon, out Sprite sprite
            );

            SetIcon(slotIndex, sprite);

            slotIndex++;
        }

        // 비어 있는 슬롯 초기화
        for (int i = slotIndex; i < icons.Length; i++)
        {
            displayedClues[i] = null;

            SetIcon(i, null);
        }

        RefreshSelection();
    }

    private void SetIcon(int index, Sprite sprite)
    {
        SpriteRenderer icon = icons[index];

        if (icon.sprite == sprite &&
            icon.enabled == (sprite != null))
        {
            return;
        }

        icon.sprite = sprite;
        icon.enabled = sprite != null;

        if (sprite == null)
        {
            return;
        }

        Vector2 slotSize = normalSlotSprite.bounds.size;
        Vector2 itemSize = sprite.bounds.size;

        float scale = Mathf.Min(
            slotSize.x / itemSize.x,
            slotSize.y / itemSize.y
        ) * 0.85f;

        icon.transform.localScale =
            new Vector3(scale, scale, 1f);
    }

    // 의식 시작 시 선택 모드 종료
    private void OnRitualStarted(Landmark landmark)
    {
        SetSelecting(false);
    }
}