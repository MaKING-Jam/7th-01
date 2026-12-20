using System;
using System.Globalization;
using System.Linq;
using UnityEngine;

[Serializable]
public class ClueInfo
{
    public string id;
    public string type;
    public string name;
    public string desc;
    public string icon;
    public string where;
    public string condition;
    public string requires;
    public bool bagcheck;
    public string get_dialogue;
    public string locked_dialogue;
    public string open_dialogue;
}

[Serializable]
public class ClueArray
{
    public ClueInfo[] items;
}

public class ClueData
{
    public static ClueInfo[] items;

    public static ClueInfo[] GetAll()
    {
        if(items != null)
        {
            return items;
        }

        TextAsset file = Resources.Load<TextAsset>("Data/clues");

        if(file == null)
        {
            Debug.LogError("clues.json 로딩 실패");

            items = Array.Empty<ClueInfo>();

            return items;
        }

        string json = "{\"items\":" + file.text + "}";

        ClueArray data = JsonUtility.FromJson<ClueArray>(json);

        items = data?.items ?? Array.Empty<ClueInfo>();

        return items;
    }

    public static ClueInfo Get(string id)
    {
        foreach(ClueInfo clue in GetAll())
        {
            if(clue.id == id)
            {
                return clue;
            }
        }

        return null;
    }

    public static bool IsOwned(string id)
    {
        GameState state = GameState.I;

        return state != null && (state.Clues.Contains(id) || state.PressClues.Contains(id));
    }

    public static bool WasCollected(string id)
    {
        GameState state = GameState.I;

        return state != null && (IsOwned(id) || state.HasEverCollectedPressClue(id));
    }

    public static bool CheckCondition(ClueInfo clue)
    {
        GameState state = GameState.I;

        if (state == null)
        {
            return false;
        }

        Debug.Log(
            "조사 대상: " + clue.id +
            "\n필요 조건: " + clue.condition +
            "\n설득 단서 개수: " + state.Clues.Count +
            "\n설득 단서 목록: " + string.Join(", ", state.Clues) +
            "\n취재 단서 개수: " + state.PressClues.Count
        );

        switch (clue.condition)
        {
            case null:
            case "":
                return true;
            case "clues>=2":
                return state.Clues.Count >= 2;
            case "clues>=4":
                // 설득·취재 단서를 합산하되 공용 장부는 한 번만 계산한다.
                return state.Clues.Union(state.PressClues).Count() >= 4;
            case "chief_away":
                return state.ChiefAway;
            default:
                Debug.LogWarning("지원하지 않는 조건: " + clue.condition);

                return false;
        }
    }

    public static bool CheckRequirement(ClueInfo clue)
    {
        return string.IsNullOrEmpty(clue.requires) || IsOwned(clue.requires);
    }

    public static void Collect(ClueInfo clue)
    {
        switch (clue.type)
        {
            case "persuade":
                GameState.I.AddClue(clue.id);
                break;
            case "press":
                GameState.I.AddPressClue(clue.id);
                break;
            case "both":
                GameState.I.AddPressClue(clue.id);
                GameState.I.AddClue(clue.id);
                break;
        }

        Debug.Log("단서 획득: " + clue.name);
    }
}
