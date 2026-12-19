using UnityEngine;
using UnityEngine.Events;
using System;

public class Interactable : MonoBehaviour
{
    [Header("조사 설정")]
    [SerializeField] private string clueId;
    [SerializeField] private UnityEvent onInteract;

    [Header("휴대폰 보관함 전용")]
    [SerializeField] private SpriteRenderer phoneRoomBackground;
    [SerializeField] private Sprite openedPhoneRoomSprite;

    private Sprite closedPhoneRoomSprite;

    private void Awake()
    {
        if (phoneRoomBackground != null)
        {
            closedPhoneRoomSprite = phoneRoomBackground.sprite;
        }
    }

    private void OnEnable()
    {
        RefreshVisual();
    }

    public void Interact()
    {
        if (string.IsNullOrEmpty(clueId))
        {
            Debug.Log(gameObject.name + " 조사");
            onInteract?.Invoke();

            return;
        }

        TryPickup();
    }

    public bool TryPickup(Action completed = null)
    {
        if (GameState.I == null || DialogueSystem.I == null || DialogueSystem.I.IsPlaying || GameState.I.InputLocked)
        {
            return false;
        }

        ClueInfo clue = ClueData.Get(clueId);

        if (clue == null)
        {
            return false;
        }

        if (ClueData.WasCollected(clueId))
        {
            return false;
        }

        if (!ClueData.CheckCondition(clue))
        {
            return false;
        }

        if (!ClueData.CheckRequirement(clue))
        {
            if (!string.IsNullOrEmpty(clue.locked_dialogue))
            {
                return DialogueSystem.I.TryPlay(clue.locked_dialogue, completed);
            }

            return false;
        }

        string beforeDialogue = GetBeforeDialogue(clue);

        if (!string.IsNullOrEmpty(beforeDialogue))
        {
            return DialogueSystem.I.TryPlay(beforeDialogue, () =>
                {
                    if (!AcquireClue(clue, completed))
                    {
                        completed?.Invoke();
                    }
                }
            );
        }

        return AcquireClue(clue, completed);
    }

    private string GetBeforeDialogue(ClueInfo clue)
    {
        switch (clue.id)
        {
            case "ritual_order":
                return "park_altar";
            case "wet_shoes":
                return "han_give_shoes";
            case "diary":
                return "jeong_give_diary";
            default:
                return clue.open_dialogue;
        }
    }

    private bool AcquireClue(ClueInfo clue, Action completed)
    {
        if (GameState.I == null || DialogueSystem.I == null || ClueData.WasCollected(clue.id))
        {
            return false;
        }

        bool started = DialogueSystem.I.TryPlay(clue.get_dialogue, completed);

        if (!started)
        {
            return false;
        }

        ClueData.Collect(clue);

        RefreshVisual();

        onInteract?.Invoke();

        return true;
    }

    private void RefreshVisual()
    {
        if (string.IsNullOrEmpty(clueId))
        {
            return;
        }

        bool collected = ClueData.WasCollected(clueId);

        if (phoneRoomBackground != null && openedPhoneRoomSprite != null)
        {
            phoneRoomBackground.sprite = collected ? openedPhoneRoomSprite : closedPhoneRoomSprite;
        }

        if (collected)
        {
            gameObject.SetActive(false);
        }
    }
}