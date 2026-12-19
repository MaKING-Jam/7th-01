// 새 게임의 첫 Village 진입 시 납치 인트로 자동 재생.
// 타이틀 담당자는 필요하면 IntroCutscene.TryPlay(기존 씬 전환 콜백)으로 먼저 재생 가능.
using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-500)]
public sealed class IntroCutscene : MonoBehaviour
{
    [SerializeField] private Sprite room;
    [SerializeField] private Sprite boat;
    [SerializeField] private Sprite dialogueBox;
    [SerializeField] private TMP_FontAsset font;
    [SerializeField, Min(0f)] private float fadeSeconds = 1f;

    [Header("인트로 전용 효과음 (기존 AudioManager와 독립적으로 재생/정지)")]
    [SerializeField] private AudioClip bottleDrop;
    [SerializeField] private AudioClip dragging;
    [SerializeField] private AudioClip doorOpen;
    [SerializeField] private AudioClip footstepsClip;
    private AudioSource sceneSfx, cutsceneFootsteps;
    private const float TypingSoundInterval = 0.10f;
    private const float FootstepLoopEnd = 2.8f;

    private static IntroCutscene instance;
    private static bool skipNextVillage;
    private static int handledVillage = int.MinValue;
    private static readonly string[] Keys =
        { "intro_cut1", "intro_cut2", "intro_cut3", "opening_black" };

    private GameState state;
    private bool previousLock, ownsLock, autoVillage, finished, started;
    private Action completed;
    private CanvasGroup overlay;
    private Image picture, curtain;
    private RectTransform pictureRect, dialogue;
    private TextMeshProUGUI speaker, body, advance;
    private float shake;
    private bool dim;
    private bool applicationQuitting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        skipNextVillage = false;
        handledVillage = int.MinValue;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        GameEvents.DayStarted -= OnDayStarted;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        GameEvents.DayStarted -= OnDayStarted;
        GameEvents.DayStarted += OnDayStarted;
    }

    // 에디터에서 Village를 직접 Play하는 경우에도 씬 이벤트와 별도로 확인.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CheckInitialScene()
    {
        TryAutoStart(SceneManager.GetActiveScene(), true);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // ChiefMovement와 같은 활성 씬 판정. Editor의 Additive 로드도 허용.
        if (scene != SceneManager.GetActiveScene()) return;
        if (scene.name != "Village")
        {
            handledVillage = int.MinValue;
            return;
        }
        TryAutoStart(scene, false);
    }

    // DayManager가 먼저 1일차를 시작한 경우를 보완. 2/3일차에는 재생하지 않음.
    private static void OnDayStarted(int day)
    {
        if (day == 1)
            TryAutoStart(SceneManager.GetActiveScene(), true);
    }

    private static void TryAutoStart(Scene scene, bool allowDayOne)
    {
        if (!scene.IsValid() || scene.name != "Village" || scene.handle == handledVillage)
            return;

        if (instance != null)
        {
            handledVillage = scene.handle;
            return;
        }
        // 타이틀에서 컷신을 이미 재생한 경우에도 Village 빈집 오프닝은 진행.
        if (skipNextVillage)
        {
            handledVillage = scene.handle;
            skipNextVillage = false;
            if (!Spawn(null, true, true))
                Debug.LogError("[Intro] 빈집 오프닝 자동 재생 실패.");
            return;
        }

        var gs = GameState.I;
        if (gs == null)
        {
            Debug.LogWarning("[Intro] GameState 생성 대기 중.");
            return;
        }

        if (gs.Day != 0 && !(allowDayOne && gs.Day == 1)) return;

        // 같은 씬의 sceneLoaded, AfterSceneLoad, DayStarted 중 하나만 실행.
        handledVillage = scene.handle;
        Debug.Log("[Intro] Village 자동 재생 요청 / Day=" + gs.Day);
        if (!Spawn(null, true))
            Debug.LogError("[Intro] 자동 재생 실패. 위의 오류를 확인하세요.");
    }

    /// <summary>타이틀에서 새 게임 초기화 후 호출 가능. 성공 시 true.
    /// 재생이 끝나면 기존 씬 전환 콜백 실행. false면 호출자가 기존 흐름을 유지한다.</summary>
    public static bool TryPlay(Action onCompleted = null)
    {
        return Spawn(onCompleted, SceneManager.GetActiveScene().name == "Village");
    }

    private static bool Spawn(Action onCompleted, bool inVillage, bool wakeOnly = false)
    {
        if (instance != null) return false;
        // Resources의 프리팹은 GameObject로 로드한 뒤 컴포넌트를 찾는다.
        var prefab = Resources.Load<GameObject>("Intro/IntroCutscene");
        if (prefab == null)
        {
            Debug.LogError("[Intro] Resources/Intro/IntroCutscene prefab missing.");
            return false;
        }
        var root = Instantiate(prefab);
        root.name = "[IntroCutscene]";
        var obj = root.GetComponent<IntroCutscene>();
        if (obj == null)
        {
            Debug.LogError("[Intro] Prefab에 IntroCutscene 스크립트가 없습니다.");
            Destroy(root);
            return false;
        }

        try
        {
            if (obj.Begin(onCompleted, inVillage, wakeOnly)) return true;
        }
        catch (Exception e)
        {
            // 파손된 UI 등 초기화 예외가 나더라도 입력을 영구히 잠그지 않음.
            Debug.LogException(e);
            obj.ReleaseLock();
        }

        Destroy(root);
        return false;
    }

    private bool Begin(Action callback, bool inVillage, bool wakeOnly = false)
    {
        if (started || instance != null) return false;
        if (room == null || boat == null || dialogueBox == null || font == null)
        {
            Debug.LogError("[Intro] 프리팹 에셋 연결 누락: room=" + (room != null) +
                ", boat=" + (boat != null) + ", dialogueBox=" + (dialogueBox != null) +
                ", font=" + (font != null));
            return false;
        }
        state = GameState.I;
        if (state == null)
        {
            Debug.LogError("[Intro] GameState가 없습니다.");
            return false;
        }
        // 마을의 선행 대화/로드 잠금 때문에 인트로를 건너뛰지 않는다.
        // 기존 잠금은 previousLock에 보관하여 완료 시 원상 복구한다.

        // 검증이 끝난 뒤에만 잠금을 얻는다. 재생 실패 시 게임은 정상 진입.
        var cuts = new DialogueLine[wakeOnly ? 0 : Keys.Length][];
        for (int i = 0; i < cuts.Length; i++)
        {
            cuts[i] = DialogueData.getLines(Keys[i]);
            if (cuts[i] == null || cuts[i].Length == 0)
            {
                Debug.LogError("[Intro] Missing dialogue: " + Keys[i]);
                return false;
            }
        }

        started = true;
        instance = this;
        completed = callback;
        autoVillage = inVillage;
        AcquireLock();

        CreateUI();
        AudioManager.I?.StopBgm();
        StartCoroutine(Run(cuts));
        Debug.Log("[Intro] 컷신 재생 시작. Z로 진행하세요.");
        return true;
    }

    // 프리팹을 별도 테스트 씬/타이틀에 직접 배치해도 동작한다.
    private void Start()
    {
        if (started) return;
        if (instance != null || !Begin(null, SceneManager.GetActiveScene().name == "Village"))
            Destroy(gameObject);
    }

    private void CreateUI()
    {
        // ScreenSpaceOverlay Canvas를 프리팹 루트에 두어 씬 계층과 무관하게 표시.
        var canvasObj = gameObject;
        canvasObj.layer = 5;
        var canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        canvas.pixelPerfect = true;

        var scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480, 270);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        overlay = canvasObj.AddComponent<CanvasGroup>();
        canvasObj.AddComponent<GraphicRaycaster>();
        // 바탕은 마우스 클릭도 차단하지만 진행은 Z키만 사용한다.
        overlay.blocksRaycasts = true;
        overlay.interactable = false;
        var root = (RectTransform)canvasObj.transform;

        var black = MakeImage("Black backdrop", root, Color.black, null);
        Stretch(black.rectTransform);
        black.raycastTarget = true;

        // 16:9 원본 픽셀 아트 보존; 다른 화면 비율은 바깥 검은 여백.
        var viewport = Rect("480x270", root, Vector2.zero, new Vector2(480, 270));
        viewport.gameObject.AddComponent<RectMask2D>();
        picture = MakeImage("Cut", viewport, Color.white, room);
        pictureRect = picture.rectTransform;
        pictureRect.sizeDelta = new Vector2(480, 270);

        // 컷 위의 암전은 대사창과 독립: 배경이 어두워져도 문장은 보인다.
        curtain = MakeImage("Curtain", viewport, Color.black, null);
        Stretch(curtain.rectTransform);

        dialogue = Rect("Dialogue", viewport, new Vector2(0, -97), new Vector2(306, 64));
        var frame = MakeImage("UI_DialogBox", dialogue, Color.white, dialogueBox);
        Stretch(frame.rectTransform);

        speaker = MakeText("Speaker", dialogue, new Vector2(-4, 23), new Vector2(282, 15),
            11, TextAlignmentOptions.MidlineLeft);
        speaker.color = new Color32(201, 160, 106, 255);
        body = MakeText("Body", dialogue, new Vector2(-4, -3), new Vector2(282, 36),
            11, TextAlignmentOptions.TopLeft);
        body.overflowMode = TextOverflowModes.Page;
        body.enableWordWrapping = true;
        advance = MakeText("Next Z", dialogue, new Vector2(133, -23), new Vector2(32, 13),
            10, TextAlignmentOptions.MidlineRight);
        advance.text = "Z ▼";
        dialogue.gameObject.SetActive(false);
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var obj = new GameObject(name, typeof(RectTransform));
        obj.layer = 5;
        var rect = (RectTransform)obj.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Image MakeImage(string name, Transform parent, Color color, Sprite sprite)
    {
        var rect = Rect(name, parent, Vector2.zero, Vector2.zero);
        var img = rect.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private TextMeshProUGUI MakeText(string name, Transform parent, Vector2 pos, Vector2 size,
        float fontSize, TextAlignmentOptions alignment)
    {
        var txt = Rect(name, parent, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
        txt.font = font;
        txt.fontSize = fontSize;
        txt.color = new Color32(242, 236, 223, 255);
        txt.alignment = alignment;
        txt.richText = false;
        txt.raycastTarget = false;
        txt.enableAutoSizing = false;
        return txt;
    }

    private IEnumerator Run(DialogueLine[][] cuts)
    {
        // DayManager.Start가 마을 BGM을 켜므로 다음 프레임에 다시 정지.
        yield return null;
        AudioManager.I?.StopBgm();
        AudioManager.I?.SetWalking(false);

        var images = new Sprite[] { room, boat, boat, null };
        for (int cut = 0; cut < cuts.Length; cut++)
        {
            dialogue.gameObject.SetActive(false);
            shake = 0f;
            pictureRect.sizeDelta = new Vector2(480, 270);
            pictureRect.anchoredPosition = Vector2.zero;
            dim = false;
            picture.sprite = images[cut];
            picture.enabled = images[cut] != null;

            if (cut == 0) AudioManager.I?.PlayAmbience(Sfx.IntroRoom, fadeSeconds);
            if (cut == 1) AudioManager.I?.PlayAmbience(Sfx.IntroHarbor, fadeSeconds);
            if (cut == 2) AudioManager.I?.PlayAmbience(Sfx.IntroBoat, fadeSeconds);
            // 암전 대사 중에도 배 엔진/파도 환경음 유지.

            yield return FadeCurtain(1f, cut == 3 ? 1f : 0f, cut == 0 ? fadeSeconds : fadeSeconds * 0.5f);
            dialogue.gameObject.SetActive(true);
            for (int line = 0; line < cuts[cut].Length; line++)
                yield return PlayLine(cuts[cut][line], cut, line);

            dialogue.gameObject.SetActive(false);
            if (cut < cuts.Length - 1)
                yield return FadeCurtain(curtain.color.a, 1f, fadeSeconds * 0.5f);
        }

        // 암전 중 발소리/끌리는 소리가 방으로 넘어가지 않도록 정리.
        StopCutsceneFootsteps();
        if (sceneSfx != null) sceneSfx.Stop();
        AudioManager.I?.StopAmbience(fadeSeconds);
        // 아직 완전한 암전일 때 기존 빈집으로 이동. Village 씬/맵 코드는 수정하지 않는다.
        if (autoVillage)
        {
            var wake = GetComponent<OpeningWakeSequence>();
            if (wake != null && wake.Prepare())
            {
                // MapTransitionManager의 공개 MoveTo API가 자기 잠금을 얻도록 잠깐 양도.
                ReleaseLock();
                yield return wake.MoveIntoRoom();
                AcquireLock();
                wake.CompleteTransitionHold();
            }

            bool wakeReady = wake != null && wake.RoomReady;
            if (wakeReady) AudioManager.I?.Play(Sfx.Morning);

            // 방이 드러나는 순간이 주인공이 눈을 뜨는 연출.
            for (float t = 0; t < fadeSeconds; t += Time.unscaledDeltaTime)
            {
                overlay.alpha = 1f - Mathf.Clamp01(t / fadeSeconds);
                yield return null;
            }
            overlay.alpha = 0f;
            overlay.blocksRaycasts = false;

            // 기존 DialogueSystem으로 인계. 대사창은 자체 InDialogue 플래그로 타이머를 멈춘다.
            yield return null;
            ReleaseLock();
            if (wakeReady)
                yield return wake.PlayOpeningDialogue();
            if (wake != null) wake.Cleanup();
            AudioManager.I?.PlayBgm(Bgm.Village);
        }

        // 마지막 Z 입력이 같은 프레임에 마을 상호작용으로 전달되지 않도록 한다.
        yield return null;
        finished = true;
        ReleaseLock();
        Debug.Log("[Intro] 컷신 재생 완료.");
        if (!autoVillage && completed != null) skipNextVillage = true;
        Action callback = completed;
        completed = null;
        if (instance == this) instance = null;
        Destroy(gameObject);
        callback?.Invoke();
    }

    private IEnumerator PlayLine(DialogueLine line, int cut, int index)
    {
        if (line == null) yield break;
        speaker.text = line.speaker ?? "";
        speaker.gameObject.SetActive(!string.IsNullOrEmpty(speaker.text));
        body.text = line.text ?? "";
        body.color = line.type == "system"
            ? new Color32(201, 160, 106, 255) : new Color32(242, 236, 223, 255);
        body.pageToDisplay = 1;
        body.maxVisibleCharacters = int.MaxValue;
        Canvas.ForceUpdateCanvases();
        body.ForceMeshUpdate();

        // dialogue.json의 각 연출 대사 시작에서 한 번만 재생 (페이지/스킵과 무관).
        if (cut == 0 && index == 2)
            AudioManager.I?.Play(Sfx.PhoneNotify);
        else if (cut == 2 && index == 2)
            PlaySceneSfx(bottleDrop, 0.95f);
        else if (cut == 3 && index == 2)
        {
            PlaySceneSfx(dragging, 0.85f);
            StartCutsceneFootsteps(false);
        }

        bool slow = HasFx(line, "slow");
        if (HasFx(line, "shake")) shake = 1f;
        if (HasFx(line, "vignette") || HasFx(line, "fadeout")) dim = true;
        int pageCount = Mathf.Max(1, body.textInfo.pageCount);
        int total = body.textInfo.characterCount;
        for (int p = 1; p <= pageCount; p++)
        {
            body.pageToDisplay = p;
            int first = 0, end = total;
            if (total > 0 && body.textInfo.pageCount >= p)
            {
                TMP_PageInfo info = body.textInfo.pageInfo[p - 1];
                first = Mathf.Clamp(info.firstCharacterIndex, 0, total);
                end = Mathf.Clamp(info.lastCharacterIndex + 1, first, total);
            }
            // 기존 대화창처럼 첫 Z는 아직 안 보인 글자를 완성, 다음 Z는 다음 문장.
            float visible = first;
            float nextTypingSound = Time.unscaledTime;
            body.maxVisibleCharacters = first;
            advance.gameObject.SetActive(first >= end);
            yield return null;
            while (true)
            {
                bool pressed = Input.GetKeyDown(KeyCode.Z);
                if (pressed)
                {
                    if (visible >= end) break;
                    visible = end;
                }
                else
                {
                    int previousVisible = Mathf.FloorToInt(visible);
                    visible = Mathf.Min(end, visible + (slow ? 16f : 42f) * Time.unscaledDeltaTime);
                    // 0.09초짜리 기존 타이핑음. 연출 지문에는 넣지 않아 효과음을 가리지 않는다.
                    // Z로 즉시 완성하거나 다 읽은 문장에서는 재생하지 않는다.
                    if (line.type != "narration" && Mathf.FloorToInt(visible) > previousVisible &&
                        Time.unscaledTime >= nextTypingSound)
                    {
                        AudioManager.I?.Play(Sfx.Text);
                        nextTypingSound = Time.unscaledTime + TypingSoundInterval;
                    }
                }
                body.maxVisibleCharacters = Mathf.FloorToInt(visible);
                advance.gameObject.SetActive(visible >= end);
                yield return null;
            }
        }
    }

    // 컷신 자체 AudioSource를 사용해 플레이어 걷기 제어와 충돌하지 않는다.
    // 인트로 프리팹이 파괴되면 효과음도 함께 정지한다.
    private AudioSource CreateSfxSource()
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        return source;
    }

    private void PlaySceneSfx(AudioClip clip, float volume)
    {
        if (clip == null) return;
        if (sceneSfx == null) sceneSfx = CreateSfxSource();
        sceneSfx.PlayOneShot(clip, volume);
    }

    public void PlayOpeningDoor() => PlaySceneSfx(doorOpen, 0.90f);

    public void StartCutsceneFootsteps(bool loop)
    {
        if (footstepsClip == null) return;
        if (cutsceneFootsteps == null) cutsceneFootsteps = CreateSfxSource();
        cutsceneFootsteps.Stop();
        cutsceneFootsteps.clip = footstepsClip;
        cutsceneFootsteps.volume = 0.5f; // 기존 AudioManager의 발소리 볼륨과 동일
        cutsceneFootsteps.loop = loop;
        cutsceneFootsteps.Play();
    }

    public void StopCutsceneFootsteps()
    {
        if (cutsceneFootsteps != null) cutsceneFootsteps.Stop();
    }

    private static bool HasFx(DialogueLine line, string key)
    {
        return line.fx != null && Array.IndexOf(line.fx, key) >= 0;
    }

    private IEnumerator FadeCurtain(float from, float to, float seconds)
    {
        // 암전 화면에서는 별도의 페이드 없이 검정 유지.
        for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
        {
            SetCurtain(Mathf.Lerp(from, to, Mathf.Clamp01(t / seconds)));
            yield return null;
        }
        SetCurtain(to);
    }

    private void SetCurtain(float a)
    {
        curtain.color = new Color(0, 0, 0, a);
    }

    private void Update()
    {
        // 초기화 순서 때문에 다른 컴포넌트가 잠금을 풀었으면 인트로 동안만 다시 잠근다.
        if (ownsLock && state != null && !state.InputLocked)
        {
            previousLock = false;
            state.InputLocked = true;
        }
        // 정 씨의 걸음은 파일 끝 무음 구간 전에 되감는다 (기존 2.8초 설정).
        if (cutsceneFootsteps != null && cutsceneFootsteps.loop && cutsceneFootsteps.isPlaying &&
            cutsceneFootsteps.time >= FootstepLoopEnd)
            cutsceneFootsteps.time = 0f;
        if (!started || picture == null || !picture.enabled || !dialogue.gameObject.activeSelf) return;
        if (shake > 0f)
        {
            pictureRect.sizeDelta = new Vector2(484, 274);
            pictureRect.anchoredPosition = new Vector2(
                Mathf.Round(Mathf.Sin(Time.unscaledTime * 8f) * 2f),
                Mathf.Round(Mathf.Cos(Time.unscaledTime * 5f)));
        }
        if (dim)
            SetCurtain(Mathf.MoveTowards(curtain.color.a, 1f, Time.unscaledDeltaTime));
    }

    private void AcquireLock()
    {
        if (state == null || ownsLock) return;
        previousLock = state.InputLocked;
        state.InputLocked = true;
        ownsLock = true;
    }

    private void ReleaseLock()
    {
        if (!ownsLock) return;
        ownsLock = false;
        if (state != null) state.InputLocked = previousLock;
    }

    private void OnApplicationQuit() => applicationQuitting = true;

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        ReleaseLock();

        // Play 종료 시 소리 객체도 함께 삭제되므로 종료 중에는 호출하지 않음.
        // 타이틀/다른 씬으로 중간 전환한 경우만 살아 있는 매니저의 환경음을 끈다.
        var audio = AudioManager.I;
        if (started && !finished && !applicationQuitting && audio != null)
            audio.StopAmbience(0f);
    }
}
