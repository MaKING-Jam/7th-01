using System.Linq;
using UnityEngine;
using UnityEngine.Events;

public class Interactable : MonoBehaviour
{
    [SerializeField] private string clueId;
    [SerializeField] private UnityEvent onInteract;

    public void Interact()
    {
        if (!string.IsNullOrEmpty(clueId))
        {
            if(GameState.I == null)
            {
                return;
            }

            if (GameState.I.Clues.Contains(clueId))
            {
                Debug.Log("이미 조사한 단서입니다.");
                return;
            }

            GameState.I.AddClue(clueId);
            Debug.Log("단서 획득: " + clueId);
        }
        else
        {
            Debug.Log(gameObject.name + "조사");
        }

        onInteract?.Invoke();
    }
}
