using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 대사 원문을 실제 TMP 글꼴/대사창 크기로 측정하고, 읽기 좋은 경계에서 페이지를 나눈다.
/// 자동 Page 모드는 측정에만 이용하고 재생 중에는 각 페이지 문자열을 독립적으로 표시한다.
/// </summary>
internal static class DialoguePagination
{
    public static void Build(TMP_Text target, string text, List<string> pages)
    {
        pages.Clear();
        string remaining = (text ?? string.Empty).Trim();
        target.overflowMode = TextOverflowModes.Page;
        target.maxVisibleCharacters = int.MaxValue;
        target.pageToDisplay = 1;

        while (remaining.Length > 0)
        {
            int fit = FindFitLength(target, remaining);
            int cut = NaturalBreak(remaining, fit);
            string page = remaining.Substring(0, cut).TrimEnd();
            if (page.Length > 0) pages.Add(page);
            remaining = remaining.Substring(cut).TrimStart();
        }

        if (pages.Count == 0) pages.Add(string.Empty);
    }

    private static int FindFitLength(TMP_Text target, string text)
    {
        target.text = text;
        target.pageToDisplay = 1;
        target.maxVisibleCharacters = int.MaxValue;
        target.ForceMeshUpdate();

        TMP_TextInfo info = target.textInfo;
        if (info.pageCount <= 1 || info.characterCount == 0)
            return text.Length;

        // TMP의 문자 인덱스가 아니라 원문 UTF-16 인덱스로 잘라야 글자가 누락되지 않는다.
        int next = info.pageInfo[1].firstCharacterIndex;
        if (next <= 0 || next >= info.characterCount)
            next = info.pageInfo[0].lastCharacterIndex + 1;
        if (next > 0 && next < info.characterCount)
        {
            int boundary = info.characterInfo[next].index;
            if (boundary > 0 && boundary <= text.Length)
                return SafeBoundary(text, boundary);
        }

        // 특수한 레이아웃에서 pageInfo가 유효하지 않은 경우에도 빈 루프가 되지 않도록
        // 현재 크기에서 실제로 들어가는 접두부를 preferred size로 다시 측정한다.
        Vector4 margin = target.margin;
        float width = Mathf.Max(1f, target.rectTransform.rect.width - margin.x - margin.z);
        float height = Mathf.Max(1f, target.rectTransform.rect.height - margin.y - margin.w);
        int low = 1, high = text.Length, best = 0;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            Vector2 size = target.GetPreferredValues(text.Substring(0, middle), width, float.PositiveInfinity);
            if (size.y <= height + 0.1f && size.x <= width + 0.1f)
            {
                best = middle;
                low = middle + 1;
            }
            else high = middle - 1;
        }
        return SafeBoundary(text, Math.Max(1, best));
    }

    internal static int NaturalBreak(string text, int fit)
    {
        fit = SafeBoundary(text, fit);
        if (fit >= text.Length) return text.Length;

        int word = 0, sentence = 0;
        for (int i = 0; i < fit; i++)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c)) word = i + 1;
            // 문장부호 뒤에 실제 문장 경계가 있는 경우만 우선한다 (소수점/말줄임 중간 방지).
            if ((c == '.' || c == '!' || c == '?' || c == '。' || c == '！' || c == '？' || c == '…') &&
                i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]))
                sentence = i + 1;
        }
        if (char.IsWhiteSpace(text[fit])) word = fit;

        // 페이지 절반 이상을 채운 문장 경계가 있으면 문장째로 넘긴다.
        // 그 외에는 마지막 공백에서 끊고, 공간보다 긴 단일 단어만 글자 단위로 나눈다.
        if (sentence > 0 && sentence * 2 >= fit) return sentence;
        return word > 0 ? word : fit;
    }

    private static int SafeBoundary(string text, int index)
    {
        index = Mathf.Clamp(index, 1, text.Length);
        if (index < text.Length && char.IsHighSurrogate(text[index - 1]) && char.IsLowSurrogate(text[index]))
            index = index > 1 ? index - 1 : 2;
        return index;
    }
}
