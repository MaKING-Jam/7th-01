using System;
using Unity.IO.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.UIElements;

[Serializable]
public class DialogueLine
{
    public string speaker;
    public string portrait;
    public string text;
    // 실제 연출용 원문(text)이 필요할 때 대사창에만 사용할 자연스러운 문장.
    public string displayText;
    public string type;
    public string[] fx;
}

[Serializable]
public class DialogueArray
{
    public DialogueLine[] lines;
}

public class DialogueData
{
    private static string json;

    private static bool Load()
    {
        if(json != null)
        {
            return true;
        }

        TextAsset file = Resources.Load<TextAsset>("Data/dialogue");

        if(file == null)
        {
            Debug.LogError("dialogue.json 로딩 실패");

            return false;
        }

        json = file.text;

        return true;
    }

    public static DialogueLine[] getLines(string key, int groupIndex = -1)
    {
        if (!Load())
        {
            return null;
        }

        string array = FindArray(key);

        if(array == null)
        {
            Debug.LogWarning("없는 대사 키: " + key);

            return null;
        }

        if(groupIndex >= 0)
        {
            int pos = 1;

            for(int i = 0; i <= groupIndex; i++)
            {
                while(pos < array.Length && (char.IsWhiteSpace(array[pos]) || array[pos] == ','))
                {
                    pos++;
                }

                if(pos >= array.Length || array[pos] != '[')
                {
                    Debug.LogError("잘못된 대사 그룹 인덱스");

                    return null;
                }

                string group = ReadArray(array, pos);

                if(group == null)
                {
                    return null;
                }

                if(i == groupIndex)
                {
                    array = group;

                    break;
                }

                pos += group.Length;
            }
        }

        try
        {
            string wrappedJson = "{\"lines\":" + array + "}";
            DialogueArray data = JsonUtility.FromJson<DialogueArray>(wrappedJson);

            return data?.lines;
        }
        catch(Exception e)
        {
            Debug.LogError("대사 변환 실패: " + e.Message);

            return null;
        }
    }

    private static string FindArray(string key)
    {
        string target = "\"" + key + "\"";
        int index = json.IndexOf(target, StringComparison.Ordinal);

        if(index < 0)
        {
            return null;
        }

        int pos = index + target.Length;

        while(pos < json.Length && char.IsWhiteSpace(json[pos]))
        {
            pos++;
        }

        if(pos >= json.Length || json[pos] != ':')
        {
            return null;
        }

        pos++;

        while(pos < json.Length && char.IsWhiteSpace(json[pos]))
        {
            pos++;
        }

        if(pos >= json.Length || json[pos] != '[')
        {
            return null;
        }
        
        return ReadArray(json, pos);
    }

    private static string ReadArray(string source, int start)
    {
        int depth = 0;
        bool inString = false;
        bool escaped = false;

        for(int i = start; i < source.Length; i++)
        {
            char c = source[i];

            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if(c == '\\')
                {
                    escaped = true;
                }
                else if(c == '"')
                {
                    inString = false;
                }

                continue;
            }

            if(c == '"')
            {
                inString = true;
            }
            else if(c == '[')
            {
                depth++;
            }
            else if(c == ']')
            {
                depth--;

                if(depth == 0)
                {
                    return source.Substring(start, i - start + 1);
                }
            }
        }

        return null;
    }
}