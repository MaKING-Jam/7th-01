// 프리팹: Prefabs/BagCheck.prefab (Tools > 소지품 검사 > BagCheck 프리팹 만들기) → A가 Hall 씬에 배치.
// 시작: 마무리 회의(1·2일차)·토론 전(3일차) 소지품 검사 차례에 A가
//       BagCheckController.I.Run(() => { 다음 순서 });
// 디버그: Shift+6 → 바로 소지품 검사 (취재 단서 없으면 Shift+7로 취재 단서 3개 먼저)
// Space는 코더 B만 읽는 계약이라 이 미니게임도 B 담당.

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 소지품 검사 미니게임 "박자 숨기기" (meeting.json bagcheck).
/// 이장님이 짝·짝·짝 박자로 고개를 돌림. 다른 사람(좌우)을 볼 때 Space를 누르고 있으면 1초에 1개씩 가방 → 안주머니.
/// 주인공 쪽(아래)으로 돌기 직전 손이 멈칫(예고). 주인공을 보는 동안 누르고 있으면 들킴 → 옮기던 단서 압수.
/// 8초가 끝나면 가방에 남은 취재 단서도 압수. 압수가 하나라도 있으면 의심 +50 (한 번만). 장부 등 bagcheck=false 단서는 대상 아님.
/// </summary>
public class BagCheckController : MonoBehaviour
{
    /// <summary>현재 Hall 씬의 소지품 검사. A가 Run() 부를 때 사용.</summary>
    public static BagCheckController I { get; private set; }

    enum Look { Left, Right, Warn, Player }

    [Header("UI (프리팹 안)")]
    [SerializeField] private GameObject panel;            // 미니게임 화면 전체. 시작 전엔 꺼 둠
    [SerializeField] private Image chiefImage;
    [SerializeField] private RectTransform bagRow;        // 가방 안 단서 아이콘이 놓일 줄
    [SerializeField] private RectTransform pocketRow;     // 안주머니 줄
    [SerializeField] private RectTransform progressFill;  // 지금 옮기는 단서 진행 막대 (왼쪽 기준 가로 크기로 표시)
    [SerializeField] private RectTransform timerFill;     // 남은 시간 막대

    [Header("그림")]
    [SerializeField] private Sprite chiefLeft;
    [SerializeField] private Sprite chiefRight;
    [SerializeField] private Sprite chiefDown;            // 주인공 쪽 = 위험
    [SerializeField] private Sprite chiefLeftClap;        // 멈칫 (손 모은 채 멈춤)
    [SerializeField] private Sprite chiefRightClap;
    [SerializeField] private Sprite slotSprite;           // UI_ClueSlot
    [SerializeField] private Sprite[] itemIcons;          // Item_○○ 전부 (이름으로 찾음)

    [Header("박자 (기획 수치는 meeting.json bagcheck가 우선)")]
    [SerializeField] private float beat = 0.8f;           // 고개 돌리는 간격
    [Range(0f, 1f)]
    [SerializeField] private float dangerChance = 0.35f;  // 박자마다 주인공 쪽을 볼 확률 (연속 금지)

    /// <summary>진행 중인지.</summary>
    public bool IsRunning { get; private set; }

    float timeLimit = 8f;
    float secondsPerClue = 1f;
    int caughtSuspicion = 50;

    readonly List<string> bag = new List<string>();
    readonly List<string> pocket = new List<string>();
    readonly Dictionary<string, Sprite> iconById = new Dictionary<string, Sprite>();
    Vector2 progressFull, timerFull;
    Vector2 chiefBasePos;
    private bool ownsMinigameLock;
    private bool previousInputLock;

    private void Awake()
    {
        I = this;
        if (panel != null) panel.SetActive(false);
        if (progressFill != null) progressFull = progressFill.sizeDelta;
        if (timerFill != null) timerFull = timerFill.sizeDelta;
        if (chiefImage != null) chiefBasePos = chiefImage.rectTransform.anchoredPosition;

        if (itemIcons != null)
            foreach (var s in itemIcons)
                if (s != null) iconById[s.name.Replace("Item_", "")] = s;

        LoadNumbers();
    }

    private void OnDestroy()
    {
        ReleaseMinigameLock();
        if (I == this) I = null;
    }

    private void Update()
    {
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (!shift) return;
        // 디버그: Shift+6 소지품 검사 / Shift+7 취재 단서 3개 (테스트용)
        if (Input.GetKeyDown(KeyCode.Alpha6)) Run(null);
        if (Input.GetKeyDown(KeyCode.Alpha7))
        {
            GameState.I.AddPressClue("press_job_ad");
            GameState.I.AddPressClue("press_boat_log");
            GameState.I.AddPressClue("press_phone");
            Debug.Log("[BagCheck] Shift+7 취재 단서 3개");
        }
    }

    /// <summary>소지품 검사 시작. 끝나면 onDone (대사까지 다 끝난 뒤). 진행 중이면 무시.</summary>
    public void Run(Action onDone)
    {
        if (IsRunning) return;
        if (GameState.I == null || !isActiveAndEnabled)
        {
            Debug.LogWarning("[BagCheck] 소지품 검사를 시작할 수 없습니다.");
            onDone?.Invoke();
            return;
        }
        StartCoroutine(RunRoutine(onDone));
    }

    // ── 진행 ───────────────────────────────────────────────

    private IEnumerator RunRoutine(Action onDone)
    {
        IsRunning = true;

        // 검사 대상 = 취재 단서 중 bagcheck가 true인 것 (장부는 false라 빠짐)
        bag.Clear();
        pocket.Clear();
        foreach (var id in GameState.I.PressClues)
        {
            var info = ClueData.Get(id);
            if (info == null || info.bagcheck) bag.Add(id);   // 데이터에 없으면 일단 대상으로
        }

        if (bag.Count == 0)
        {
            yield return Say("bagcheck_none");
            Finish(onDone);
            yield break;
        }

        yield return Say("bagcheck_intro");

        // 검사 중에는 다른 상호작용/이동/인벤토리 선택을 막되 Space 검사 입력은 직접 읽는다.
        AcquireMinigameLock();
        try
        {
            yield return Minigame();
        }
        finally
        {
            if (panel != null) panel.SetActive(false);
            ReleaseMinigameLock();
        }

        // 끝: 가방에 남은 것도 압수
        bool lost = lostAny;
        foreach (var id in bag)
        {
            GameState.I.RemovePressClue(id);
            lost = true;
        }
        Debug.Log($"[BagCheck] 끝: 숨김 {pocket.Count}개, 압수 {(lost ? "있음" : "없음")}");

        if (lost)
        {
            GameState.I.AddSuspicion(caughtSuspicion, "소지품 검사에서 단서를 압수당함");   // 몇 개를 뺏겨도 한 번만
            yield return Say("bagcheck_caught");
        }
        else
        {
            yield return Say("bagcheck_pass");
        }

        Finish(onDone);
    }

    bool lostAny;

    private IEnumerator Minigame()
    {
        lostAny = false;

        float currentTimeLimit = Mathf.Max(8f, timeLimit * bag.Count / 3f);

        if (panel != null) panel.SetActive(true);
        RebuildRows();

        float t = 0f;
        float beatT = 0f;
        float progress = 0f;
        bool caughtThisLook = false;
        bool dangerUsed = false;
        Look look = Look.Left;
        Look nextAfterWarn = Look.Player;
        int beatIndex = 0;
        ShowChief(look);

        while (t < currentTimeLimit && bag.Count > 0)
        {
            // 박자마다 고개 돌리기
            beatT += Time.deltaTime;
            if (beatT >= beat)
            {
                beatT -= beat;
                beatIndex++;
                look = NextLook(look, ref nextAfterWarn, ref dangerUsed, beatIndex);
                caughtThisLook = false;
                ShowChief(look);
                AudioManager.I?.Play(Sfx.ClapSingle, 0.5f);   // 짝 박자 (작게)
            }

            bool holding = Input.GetKey(KeyCode.Space);

            if (holding && look == Look.Player && !caughtThisLook)
            {
                // 들킴: 옮기던 단서(가방 맨 앞) 압수
                caughtThisLook = true;
                string id = bag[0];
                bag.RemoveAt(0);
                GameState.I.RemovePressClue(id);
                lostAny = true;
                progress = 0f;
                AudioManager.I?.Play(Sfx.Wrong);
                ScreenFx.CamShake(ScreenFx.Shake.Normal);
                RebuildRows();
                Debug.Log($"[BagCheck] 들킴 → {id} 압수");
            }
            else if (holding && look != Look.Player)
            {
                // 숨기는 중: 1초 채우면 가방 맨 앞 → 안주머니
                progress += Time.deltaTime;
                if (progress >= secondsPerClue)
                {
                    progress = 0f;
                    string id = bag[0];
                    bag.RemoveAt(0);
                    pocket.Add(id);
                    AudioManager.I?.Play(Sfx.Hide);
                    RebuildRows();
                }
            }
            // 손을 떼도 진행은 유지 (다시 누르면 이어서)

            SetBar(progressFill, progressFull, progress / secondsPerClue);
            SetBar(timerFill, timerFull, 1f - t / currentTimeLimit);

            yield return null;
            t += Time.deltaTime;
        }

        ShowChief(Look.Player);   // 검사 끝: 이장님이 나를 봄
        yield return new WaitForSeconds(0.6f);
        if (panel != null) panel.SetActive(false);
    }

    /// <summary>
    /// 다음 박자의 시선. 위험(주인공) 앞에는 꼭 멈칫이 한 박자 들어감, 위험은 연속으로 안 나옴.
    /// 8초 안에 위험이 한 번도 없으면 3번째 박자쯤 강제로 넣음 (그냥 누르고만 있으면 깨지는 일 없게).
    /// </summary>
    private Look NextLook(Look current, ref Look nextAfterWarn, ref bool dangerUsed, int beatIndex)
    {
        if (current == Look.Warn) { dangerUsed = true; return nextAfterWarn; }
        if (current == Look.Player) return UnityEngine.Random.value < 0.5f ? Look.Left : Look.Right;

        bool forceDanger = !dangerUsed && beatIndex >= 3;
        if (forceDanger || UnityEngine.Random.value < dangerChance)
        {
            nextAfterWarn = Look.Player;
            return Look.Warn;
        }
        return current == Look.Left ? Look.Right : Look.Left;   // 좌우 번갈아
    }

    private Look lastSide = Look.Left;

    private void ShowChief(Look look)
    {
        if (chiefImage == null) return;
        Sprite s;
        switch (look)
        {
            case Look.Left:  s = chiefLeft;  lastSide = Look.Left;  break;
            case Look.Right: s = chiefRight; lastSide = Look.Right; break;
            case Look.Warn:  s = lastSide == Look.Left ? chiefLeftClap : chiefRightClap; break;   // 보던 쪽 그대로 손만 멈칫
            default:         s = chiefDown; break;
        }
        if (s != null)
        {
            chiefImage.sprite = s;
            chiefImage.rectTransform.sizeDelta = s.rect.size * 2f;   // 도트 2배
        }

        // 멈칫: 1픽셀 떨림으로 예고
        chiefImage.rectTransform.anchoredPosition = chiefBasePos + (look == Look.Warn ? new Vector2(1, 0) : Vector2.zero);
    }

    // ── 아이콘 줄 ──────────────────────────────────────────

    private void RebuildRows()
    {
        FillRow(bagRow, bag);
        FillRow(pocketRow, pocket);
    }

    private void FillRow(RectTransform row, List<string> ids)
    {
        if (row == null) return;
        for (int i = row.childCount - 1; i >= 0; i--) Destroy(row.GetChild(i).gameObject);

        foreach (var id in ids)
        {
            var slot = new GameObject(id, typeof(RectTransform), typeof(Image));
            slot.transform.SetParent(row, false);
            var slotImg = slot.GetComponent<Image>();
            slotImg.sprite = slotSprite;
            slotImg.raycastTarget = false;
            ((RectTransform)slot.transform).sizeDelta = slotSprite != null ? slotSprite.rect.size : new Vector2(20, 20);

            if (iconById.TryGetValue(id, out var icon))
            {
                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(slot.transform, false);
                var img = iconGo.GetComponent<Image>();
                img.sprite = icon;
                img.raycastTarget = false;
                ((RectTransform)iconGo.transform).sizeDelta = icon.rect.size;
            }
        }
    }

    private static void SetBar(RectTransform bar, Vector2 full, float ratio)
    {
        if (bar == null) return;
        bar.sizeDelta = new Vector2(Mathf.Round(full.x * Mathf.Clamp01(ratio)), full.y);   // 픽셀 단위로 줄어듦
    }

    // ── 수치 (meeting.json bagcheck) ───────────────────────

    [Serializable] class BagCheckNumbers { public float time_limit = 8f; public float hide_seconds_per_clue = 1f; public int caught_suspicion = 50; }
    [Serializable] class MeetingFile { public BagCheckNumbers bagcheck; }

    private void LoadNumbers()
    {
        var file = Resources.Load<TextAsset>("Data/meeting");
        if (file == null) return;
        var m = JsonUtility.FromJson<MeetingFile>(file.text);
        if (m?.bagcheck == null) return;
        timeLimit = m.bagcheck.time_limit;
        secondsPerClue = m.bagcheck.hide_seconds_per_clue;
        caughtSuspicion = m.bagcheck.caught_suspicion;
    }

    // ── 공통 ───────────────────────────────────────────────

    private void AcquireMinigameLock()
    {
        var gs = GameState.I;
        if (gs == null || ownsMinigameLock) return;
        previousInputLock = gs.InputLocked;
        gs.InputLocked = true;
        ownsMinigameLock = true;
    }

    private void ReleaseMinigameLock()
    {
        if (!ownsMinigameLock) return;
        ownsMinigameLock = false;
        if (GameState.I != null) GameState.I.InputLocked = previousInputLock;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        IsRunning = false;
        ReleaseMinigameLock();
        if (panel != null) panel.SetActive(false);
    }

    private void Finish(Action onDone)
    {
        IsRunning = false;
        onDone?.Invoke();
    }

    private IEnumerator Say(string key)
    {
        var ds = DialogueSystem.I;
        if (ds == null) yield break;
        while (ds != null && GameState.I != null && (ds.IsPlaying || GameState.I.InputLocked)) yield return null;
        if (ds == null || GameState.I == null) yield break;
        bool done = false;
        if (!ds.TryPlay(key, () => done = true)) yield break;
        while (!done && ds != null && ds.IsPlaying) yield return null;
    }
}
