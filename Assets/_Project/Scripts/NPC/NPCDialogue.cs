using UnityEngine;

public class NPCDialogue : MonoBehaviour
{
    [Header("NPC 설정")]
    [SerializeField] private string npcId;

    [Header("단서 획득용 오브젝트")]
    [SerializeField] private Interactable cluePickup;

    [Header("이장님 대화 페널티")]
    [SerializeField] private float chiefTimePenalty = 15f;

    public int ChiefTalkCount { get; private set; }

    private Villager villager;
    private PlayerController player;

    private void Awake()
    {
        villager = GetComponent<Villager>();

        if (villager != null)
        {
            npcId = villager.VillagerId;
        }
    }

    public void Talk()
    {
        GameState state = GameState.I;
        DialogueSystem dialogue = DialogueSystem.I;

        if (state == null || dialogue == null || dialogue.IsPlaying || state.InputLocked)
        {
            return;
        }

        if (RitualManager.I != null && RitualManager.I.IsActive)
        {
            return;
        }

        if (npcId == "chief")
        {
            TalkChief();

            return;
        }

        FacePlayer();

        if (!state.HasTalkedTo(npcId))
        {
            bool started = dialogue.TryPlay(npcId + "_first", () =>
                {
                    state.MarkTalkedTo(npcId);

                    if (!TryGiveClue())
                    {
                        FinishTalk();
                    }
                }
            );

            if (!started)
            {
                FinishTalk();
            }

            return;
        }

        if (TryGiveClue())
        {
            return;
        }

        if (!dialogue.TryPlay(npcId + "_again", FinishTalk))
        {
            FinishTalk();
        }
    }

    private bool TryGiveClue()
    {
        if (cluePickup == null || !cluePickup.gameObject.activeInHierarchy)
        {
            return false;
        }

        return cluePickup.TryPickup(FinishTalk);
    }

    private void TalkChief()
    {
        if (GameState.I.ChiefAway)
        {
            return;
        }

        int index = Mathf.Min(ChiefTalkCount, 2);

        DialogueSystem.I.TryPlayIndexed("chief_talk", index, () =>
            {
                ChiefTalkCount++;

                GameState.I.DelayForChiefTalk(chiefTimePenalty);

                FinishTalk();
            }
        );
    }

    public void ResetChiefTalk()
    {
        ChiefTalkCount = 0;
    }

    private void FacePlayer()
    {
        if (player == null)
        {
            player = FindObjectOfType<PlayerController>();
        }

        if (villager != null && player != null)
        {
            villager.FaceTo(player.transform.position);
        }
    }

    private void FinishTalk()
    {
        if (villager != null)
        {
            villager.ResetToIdle();
        }
    }
}