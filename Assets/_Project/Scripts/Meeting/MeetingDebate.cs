using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// 3일차 소지품 검사 다음의 토론. meeting.json을 원본으로 사용한다.
/// 마지막 박수 담당자는 GameState.I.Awakened 또는 PersuadedCount를 읽으면 된다.
/// 일반 주민 연쇄 각성은 HallCrowd가 담당하며, 이름 있는 주민 4명만 판정에 포함한다.
/// </summary>
public sealed class MeetingDebate
{
    private static readonly string[] NamedResidents = { "jeong", "choi", "park", "han" };
    private const int WrongEvidenceSuspicion = 20;
    private bool Stopped => gs == null || gs.DayRetryInProgress ||
        gs.Suspicion >= GameState.MaxSuspicion;

    public static int PersuadedCount => GameState.I == null ? 0 :
        NamedResidents.Count(id => GameState.I.Awakened.Contains(id));

    public bool Completed { get; private set; }

    private readonly Transform chief;
    private bool prompting;
    private bool previousInputLock;
    private GameState gs;
    private DialogueSystem dialogue;

    public MeetingDebate(Transform chief)
    {
        this.chief = chief;
    }

    [Serializable]
    private sealed class DialogueMap
    {
        public DialogueLine[] line0, line1, line2;
        public DialogueLine[] Get(int index) =>
            index == 0 ? line0 : index == 1 ? line1 : index == 2 ? line2 : null;
    }

    [Serializable]
    private sealed class FxMap
    {
        public string[] line0, line1, line2;
        public string[] Get(int index) =>
            index == 0 ? line0 : index == 1 ? line1 : index == 2 ? line2 : null;
    }

    [Serializable]
    private sealed class Statement
    {
        public string id, speaker, name, answer, awaken, contradiction_phrase;
        public int round, contradiction;
        public string[] lines;
        public DialogueMap press;
        public DialogueLine[] press_default, rebuttal, confession;
        public FxMap line_fx;
    }

    [Serializable]
    private sealed class MeetingFile
    {
        public Statement[] statements;
    }

    private static MeetingFile LoadData()
    {
        var asset = Resources.Load<TextAsset>("Data/meeting");
        if (asset == null)
        {
            Debug.LogError("[Debate] Data/meeting.json 없음.");
            return null;
        }

        try
        {
            // JsonUtility는 숫자로 된 객체 키를 C# 필드로 읽을 수 없다.
            // JSON의 실제 키 토큰만 메모리 안에서 line0/1/2로 치환한다.
            // 원본 데이터는 변경하지 않으며 대사 문자열 안의 숫자는 건드리지 않는다.
            string source = asset.text;
            string normalized = Regex.Replace(source, @"""(?:\\.|[^""\\])*""", match =>
            {
                string token = match.Value;
                if (token != "\"0\"" && token != "\"1\"" && token != "\"2\"") return token;
                int next = match.Index + match.Length;
                while (next < source.Length && char.IsWhiteSpace(source[next])) next++;
                return next < source.Length && source[next] == ':'
                    ? "\"line" + token[1] + "\"" : token;
            });

            var data = JsonUtility.FromJson<MeetingFile>(normalized);
            if (data == null || data.statements == null || data.statements.Length != 5 ||
                data.statements.Any(s => s == null || s.lines == null || s.lines.Length != 3 ||
                    s.contradiction < 0 || s.contradiction >= s.lines.Length ||
                    string.IsNullOrEmpty(s.answer) || s.rebuttal == null || s.confession == null))
            {
                Debug.LogError("[Debate] meeting.json 발언/반박 데이터가 올바르지 않습니다.");
                return null;
            }
            return data;
        }
        catch (Exception e)
        {
            Debug.LogError("[Debate] meeting.json 읽기 실패: " + e.Message);
            return null;
        }
    }

    public IEnumerator Run()
    {
        gs = GameState.I;
        dialogue = DialogueSystem.I;
        var data = LoadData();
        if (gs == null || dialogue == null || data == null) yield break;
        try
        {
            int previousRound = data.statements[0].round;
            foreach (var statement in data.statements)
            {
                if (Stopped) yield break;
                if (statement.round != previousRound)
                {
                    yield return InterRoundClap();
                    if (Stopped) yield break;
                    previousRound = statement.round;
                }
                yield return Discuss(statement);
                if (Stopped) yield break;
            }

            Debug.Log($"[Debate] 토론 완료. 설득된 이름 있는 주민: {PersuadedCount}/4 " +
                $"({string.Join(", ", NamedResidents.Where(id => gs.Awakened.Contains(id)))})");
            Completed = true;
        }
        finally
        {
            ReleasePrompt();
        }
    }

    private static bool CanPresent(GameState state, ClueInfo clue)
    {
        // 실제 소지 중인 설득 단서만 허용. 취재 단서/전체 데이터 목록/획득 이력은 제외.
        return state != null && clue != null && !string.IsNullOrEmpty(clue.id) &&
            (clue.type == "persuade" || clue.type == "both") && state.Clues.Contains(clue.id);
    }

    private static List<ClueInfo> AvailableEvidence(GameState state)
    {
        if (state == null) return new List<ClueInfo>();

        // 인벤토리와 같은 원본 정렬 순서. 단서 수는 데이터 전체 5개가 아니라 보유한 것만 센다.
        return ClueData.GetAll()
            .Where(c => CanPresent(state, c))
            .GroupBy(c => c.id, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
    }

    private static string DisplayStatement(string text)
    {
        // 대사 앞의 무대 지시문은 대사로 읽지 않는다. chief의 vignette는 line_fx로 실행.
        if (string.IsNullOrEmpty(text)) return "";
        if (text.StartsWith("("))
        {
            int close = text.IndexOf(')');
            if (close >= 0 && close + 1 < text.Length)
                return text.Substring(close + 1).TrimStart();
        }
        return text;
    }

    private static string EmphasizeContradiction(Statement statement, int index, string text)
    {
        // 정답 발언의 실제 모순 구절에만 볼드 태그를 붙인다.
        // 정답 판정용 인덱스나 대사 원문은 변경하지 않는다.
        if (index != statement.contradiction || string.IsNullOrEmpty(statement.contradiction_phrase))
            return text;

        string phrase = statement.contradiction_phrase;
        int start = text.IndexOf(phrase, StringComparison.Ordinal);
        if (start < 0)
        {
            Debug.LogWarning("[Debate] 반박 강조 구절을 찾을 수 없습니다: " + statement.id);
            return text;
        }

        return text.Substring(0, start) + "<b>" + phrase + "</b>" +
            text.Substring(start + phrase.Length);
    }

    private DialogueLine StatementLine(Statement statement, int index)
    {
        return new DialogueLine
        {
            speaker = statement.name,
            portrait = statement.speaker,
            text = DisplayStatement(statement.lines[index]),
            type = "line",
            fx = statement.line_fx?.Get(index)
        };
    }

    private IEnumerator Discuss(Statement statement)
    {
        int index = 0;
        bool[] heard = new bool[statement.lines.Length];

        while (!Stopped)
        {
            yield return WaitUntilFree();
            if (Stopped) yield break;
            var line = StatementLine(statement, index);
            bool firstRead = !heard[index];
            heard[index] = true;
            bool hasAnswer = AvailableEvidence(gs).Any(c => c.id == statement.answer);
            // 정답 단서를 못 얻었어도 모든 발언을 듣고 진행할 수 있다.
            // 마지막 이장님 발언은 반박하지 않고도 마지막 박수로 갈 수 있다.
            bool canSkip = heard.All(v => v) && (!hasAnswer || statement.id == "chief");
            string nextHint = statement.id == "chief" ? "E 마지막 박수로 (반박 생략)" : "E 다음 주민(설득 포기)";
            string hint = $"발언 {index + 1}/{statement.lines.Length}   ← → 발언 선택   Z 추궁   X 단서 제시" +
                (canSkip ? "\n" + nextHint : "");

            AcquirePrompt();
            string statementText = EmphasizeContradiction(statement, index, line.text);
            dialogue.ShowDebatePrompt(line, statement.name, statementText + "\n" + hint,
                firstRead, firstRead, richText: true);
            yield return null; // 직전 대사에서 마지막으로 누른 Z를 추궁으로 소비하지 않음.

            while (!Stopped)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow))
                {
                    index = (index + statement.lines.Length - 1) % statement.lines.Length;
                    ReleasePrompt();
                    break;
                }
                if (Input.GetKeyDown(KeyCode.RightArrow))
                {
                    index = (index + 1) % statement.lines.Length;
                    ReleasePrompt();
                    break;
                }
                if (canSkip && Input.GetKeyDown(KeyCode.E))
                {
                    ReleasePrompt();
                    yield break;
                }
                if (Input.GetKeyDown(KeyCode.Z))
                {
                    ReleasePrompt();
                    yield return Say(statement.press?.Get(index) ?? statement.press_default);
                    break;
                }
                if (Input.GetKeyDown(KeyCode.X))
                {
                    ClueInfo selected = null;
                    yield return SelectEvidence(line, clue => selected = clue);
                    ReleasePrompt();

                    if (Stopped) yield break;
                    if (!CanPresent(gs, selected)) break; // 취소, 보유 단서 없음/더 이상 소지하지 않음
                    if (index == statement.contradiction && selected.id == statement.answer)
                    {
                        yield return Say(statement.rebuttal);
                        if (Stopped) yield break;
                        yield return Confess(statement);
                        yield break;
                    }

                    // 정답 단서라도 모순 문장이 아니면 오답이다.
                    gs.AddSuspicion(WrongEvidenceSuspicion, "발언과 맞지 않는 단서를 제시함");
                    // 70은 1·2일차 지목 기준일 뿐. 토론에서 100에 닿으면 Caught/게임오버로 즉시 중단.
                    if (Stopped) yield break;
                    yield return WaitUntilFree();
                    if (Stopped) yield break;
                    yield return Say(DialogueData.getLines("meeting_wrong"));
                    break;
                }
                yield return null;
            }
        }
    }

    // 제시 창: 소유한 설득/both 단서만, 기존 대사 UI에 이름·설명과 선택 인덱스 표시.
    // 해당 발언 인덱스는 변경하지 않고 Z/Esc로 취소한다.
    private IEnumerator SelectEvidence(DialogueLine speaker, Action<ClueInfo> onSelected)
    {
        var choices = AvailableEvidence(gs);
        Debug.Log($"[Debate] 보유 설득 단서 {choices.Count}개: {string.Join(", ", choices.Select(c => c.id))}");
        int index = 0;
        while (!Stopped)
        {
            // 표시와 실제 제출 모두 현재 소유 여부를 다시 확인한다.
            choices = AvailableEvidence(gs);
            index = choices.Count > 0 ? Mathf.Clamp(index, 0, choices.Count - 1) : 0;
            string content = choices.Count == 0
                ? "보유 설득 단서 0개\n제시할 수 있는 단서가 없습니다.\nZ 돌아가기"
                : $"보유 단서 {index + 1}/{choices.Count}  {choices[index].name}\n{choices[index].desc}\n← → 선택   X 제시   Z 취소";
            Sprite icon = choices.Count > 0 ? ClueInventoryUI.I?.GetClueIcon(choices[index]) : null;
            dialogue.ShowDebatePrompt(speaker, "단서", content, false, false, icon);
            yield return null;

            while (!Stopped)
            {
                if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Escape))
                {
                    onSelected(null);
                    yield break;
                }
                if (choices.Count == 0)
                {
                    yield return null;
                    continue;
                }
                if (Input.GetKeyDown(KeyCode.X))
                {
                    onSelected(CanPresent(gs, choices[index]) ? choices[index] : null);
                    yield break;
                }
                if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.UpArrow))
                {
                    index = (index + choices.Count - 1) % choices.Count;
                    break;
                }
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.DownArrow))
                {
                    index = (index + 1) % choices.Count;
                    break;
                }
                yield return null;
            }
        }
    }

    private IEnumerator Confess(Statement statement)
    {
        if (Stopped) yield break;
        var lines = statement.confession;
        // 각성 안내가 뜨는 순간에 주민의 상태와 초상화를 변경한다.
        // GameState의 HashSet으로 중복 집계 방지. 이장님은 각성하지 않는다.
        if (!NamedResidents.Contains(statement.awaken))
        {
            yield return Say(lines);
            yield break;
        }

        if (lines.Length > 0 && lines[lines.Length - 1].type == "system")
        {
            yield return Say(lines.Take(lines.Length - 1).ToArray());
            if (Stopped) yield break;
            gs.Awaken(statement.awaken);
            var last = lines[lines.Length - 1];
            var notice = new DialogueLine
            {
                speaker = last.speaker, portrait = statement.awaken,
                text = last.text, type = last.type, fx = last.fx
            };
            yield return Say(new[] { notice });
        }
        else
        {
            yield return Say(lines);
            if (!Stopped) gs.Awaken(statement.awaken);
        }
    }

    private IEnumerator InterRoundClap()
    {
        yield return Say(DialogueData.getLines("meeting_ritual"));
        yield return WaitUntilFree();
        if (Stopped) yield break;
        dialogue.SetTutorialHint("이장님을 바라보고 Space로 세 번 박수");
        bool finished = false;
        RitualManager.I.TriggerClosingClap(chief, _ => finished = true);
        while (!finished && !Stopped) yield return null;
        dialogue.SetTutorialHint(null);
        yield return WaitUntilFree();
    }

    private IEnumerator WaitUntilFree()
    {
        while (!Stopped && (gs.InputLocked || gs.InDialogue || dialogue.IsPlaying)) yield return null;
    }

    private IEnumerator Say(DialogueLine[] lines)
    {
        if (Stopped || lines == null || lines.Length == 0) yield break;
        yield return WaitUntilFree();
        if (Stopped) yield break;
        if (dialogue.PlayLines(lines))
            while (!Stopped && dialogue.IsPlaying) yield return null;
    }

    private void AcquirePrompt()
    {
        if (prompting) return;
        previousInputLock = gs.InputLocked;
        gs.InputLocked = true;
        prompting = true;
    }

    private void ReleasePrompt()
    {
        if (!prompting) return;
        if (dialogue != null) dialogue.HideDebatePrompt();
        if (gs != null) gs.InputLocked = previousInputLock;
        prompting = false;
    }
}
