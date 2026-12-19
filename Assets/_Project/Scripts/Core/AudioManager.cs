using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>배경음 종류. 파일 이름 BGM_xxx 와 짝지어짐 (EndingEscape → BGM_ending_escape).</summary>
public enum Bgm { None, Title, Village, Meeting, FinalClap, EndingEscape, EndingSacrifice }

/// <summary>효과음 종류. 파일 이름 SFX_xxx 와 짝지어짐 (CandleOut → SFX_candle_out).</summary>
public enum Sfx
{
    Awaken, Bell, CandleOut, Caught, ClapCrowd, ClapSingle, ClueGet, DroneSuspicion,
    Footstep, GaugeBreak, Heartbeat, Hide, Morning, Objection, Select, Suspicion, Text, Wrong,
    IntroRoom, PhoneNotify, IntroHarbor, IntroBoat   // 납치 인트로 (Room·Harbor·Boat는 PlayAmbience로 반복)
}

/// <summary>
/// 게임 전체 소리 담당 (씬이 바뀌어도 유지되는 싱글톤, Resources/AudioManager 프리팹에서 자동 생성).
/// - BGM 재생/정지, 의식 중 일시정지
/// - 효과음 재생 (종류별 기본 볼륨 적용)
/// - 걷는 동안 발소리 반복 (SetWalking)
/// - 의심 수치에 따라 깔림음·심장 박동·BGM 일그러짐을 2초에 걸쳐 자동으로 넣고 뺌
/// 사용법: AudioManager.I.PlayBgm(Bgm.Village); AudioManager.I.Play(Sfx.Select);
/// </summary>
public class AudioManager : MonoBehaviour
{
    /// <summary>어디서든 접근하는 인스턴스. 프리팹이 없으면 null 일 수 있으니 호출 측은 ?. 사용.</summary>
    public static AudioManager I { get; private set; }

    [Tooltip("Assets/_Project/Audio 의 클립 전부. 컴포넌트 ⋮ 메뉴 → '클립 자동 채우기'로 넣으면 됨")]
    [SerializeField] AudioClip[] clips;

    [Header("의심 단계 연출")]
    [SerializeField] float fadeTime = 2f;
    [SerializeField] float droneMaxVolume = 0.5f;
    [SerializeField] float heartbeatMaxVolume = 0.6f;
    [SerializeField] float bgmVolumeHigh = 0.8f;
    [SerializeField] float lowPassCutoff = 2500f;
    [SerializeField] float pitchWobble = 0.02f;
    [SerializeField] float pitchPeriod = 3f;

    [Header("발소리")]
    [Tooltip("SFX_footstep 끝의 무음(약 0.75초)을 건너뛰려고 이 지점에서 처음으로 되돌림. 걸음 간격 0.35초에 맞춘 값")]
    [SerializeField] float footstepLoopEnd = 2.8f;

    [Header("테스트용")]
    [Tooltip("0 이상이면 GameState 대신 이 값을 의심 수치로 씀. 평소엔 -1")]
    [SerializeField] int debugSuspicion = -1;

    // 필터 끔 상태에 해당하는 값 (사람 귀 최대치 근처)
    const float NoFilterCutoff = 22000f;

    // 기획 추천값. 여기 없는 효과음은 1.0
    static readonly Dictionary<Sfx, float> SfxVolume = new Dictionary<Sfx, float>
    {
        { Sfx.Text, 0.3f }, { Sfx.Select, 0.5f }, { Sfx.Footstep, 0.5f }, { Sfx.Hide, 0.7f },
    };

    AudioSource bgm, drone, heartbeat, footstep, sfx;
    AudioSource ambA, ambB;      // 인트로 환경음 교차 페이드용 2개
    Coroutine ambFade;
    bool shuttingDown;
    AudioLowPassFilter lowPass;
    readonly Dictionary<Bgm, AudioClip> bgmClips = new Dictionary<Bgm, AudioClip>();
    readonly Dictionary<Sfx, AudioClip> sfxClips = new Dictionary<Sfx, AudioClip>();

    Bgm currentBgm = Bgm.None;
    float droneWeight;   // 0~1, 의심 50 이상 단계가 얼마나 들어와 있는지
    float dangerWeight;  // 0~1, 의심 80 이상 단계가 얼마나 들어와 있는지

    /// <summary>
    /// 게임 시작 시 Resources/AudioManager 프리팹을 자동으로 하나 만듦.
    /// 씬에 직접 배치하지 않으므로 어떤 씬에서 플레이 눌러도 소리가 나고, A 담당 씬을 건드릴 필요도 없음.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void AutoCreate()
    {
        if (I != null) return;
        var prefab = Resources.Load<AudioManager>("AudioManager");
        if (prefab == null)
        {
            Debug.LogWarning("[AudioManager] Resources/AudioManager 프리팹이 없어서 소리 없이 진행합니다.");
            return;
        }
        Instantiate(prefab).name = "AudioManager";
    }

    void Awake()
    {
        if (I != null && I != this) { Destroy(gameObject); return; }
        I = this;
        DontDestroyOnLoad(gameObject);

        BuildClipTables();

        // 로우패스 필터는 같은 오브젝트의 소리 전부에 걸리므로 소스마다 자식 오브젝트를 따로 만듦
        bgm = MakeSource("BGM", true);
        drone = MakeSource("Drone", true);
        heartbeat = MakeSource("Heartbeat", true);
        footstep = MakeSource("Footstep", false); // 반복은 Update에서 직접 (끝 무음 건너뛰기)
        sfx = MakeSource("SFX", false);
        ambA = MakeSource("AmbienceA", true);
        ambB = MakeSource("AmbienceB", true);

        lowPass = bgm.gameObject.AddComponent<AudioLowPassFilter>();
        lowPass.cutoffFrequency = NoFilterCutoff;
        lowPass.enabled = false;

        drone.clip = GetClip(Sfx.DroneSuspicion);
        heartbeat.clip = GetClip(Sfx.Heartbeat);
        drone.volume = 0f;
        heartbeat.volume = 0f;

        footstep.clip = GetClip(Sfx.Footstep);
        footstep.volume = SfxVolume[Sfx.Footstep];
    }

    // ── 박수 의식 소리 ──────────────────────────────────────
    // 의식 시작 → BGM 즉시 멈춤, 끝 → 멈춘 자리부터 이어서.
    // 짝 신호 0·1번 = 이장님 박수(single), 2번 = 주민들 박수(crowd). ChiefMovement와 같은 나눔.
    void OnEnable()
    {
        GameEvents.RitualStarted += OnRitualStarted;
        GameEvents.RitualEnded += OnRitualEnded;
        RitualManager.Clapped += OnRitualClapped;
    }

    void OnDisable()
    {
        GameEvents.RitualStarted -= OnRitualStarted;
        GameEvents.RitualEnded -= OnRitualEnded;
        RitualManager.Clapped -= OnRitualClapped;
    }

    void OnRitualStarted(Landmark l) { if (!shuttingDown && bgm != null) PauseBgm(); }
    void OnRitualEnded(bool success) { if (!shuttingDown && bgm != null) ResumeBgm(); }
    void OnRitualClapped(int index)
    {
        if (shuttingDown || sfx == null) return;
        Play(index < 2 ? Sfx.ClapSingle : Sfx.ClapCrowd);
    }

    // Play 종료/앱 종료에서는 자식 AudioSource가 먼저 파괴될 수 있다.
    void OnApplicationQuit() => shuttingDown = true;

    void OnDestroy()
    {
        shuttingDown = true;
        if (I == this) I = null;
    }

    void Update()
    {
        if (shuttingDown) return;
        UpdateSuspicionLayers();

        // 발소리: 마지막 걸음 뒤 무음 구간에 들어가면 처음으로 되감아 걸음 간격을 일정하게 유지
        if (footstep.isPlaying && footstep.time >= footstepLoopEnd)
            footstep.time = 0f;
    }

    void UpdateSuspicionLayers()
    {
        int s = debugSuspicion >= 0 ? debugSuspicion
              : GameState.I != null ? GameState.I.Suspicion : 0;

        // HUD 하회탈과 같은 기준을 쓰려고 SuspicionHUD.StageOf 재사용 (0: ~49, 1: 50~79, 2: 80~)
        // (int) 캐스트: StageOf 가 int 를 주든 enum 을 주든 그대로 컴파일되게
        int stage = (int)SuspicionHUD.StageOf(s);

        if (!SuspicionScreenFx.IsSuspicionScene()) stage = 0; // 타이틀·엔딩에선 드론·심장 박동 빼기

        // 오를 때도 내릴 때도 같은 속도(fadeTime초에 0↔1).
        // unscaled: 일시정지(timeScale 0) 중에도 연출이 멈춰 버리지 않게
        float step = Time.unscaledDeltaTime / fadeTime;
        droneWeight = Mathf.MoveTowards(droneWeight, stage >= 1 ? 1f : 0f, step);
        dangerWeight = Mathf.MoveTowards(dangerWeight, stage >= 2 ? 1f : 0f, step);

        SetLayerVolume(drone, droneMaxVolume * droneWeight);
        SetLayerVolume(heartbeat, heartbeatMaxVolume * dangerWeight);

        // 80 이상: BGM 작게 + 먹먹하게 + 음정 살짝 흔들기 (3초 주기 사인파)
        bgm.volume = Mathf.Lerp(1f, bgmVolumeHigh, dangerWeight);
        lowPass.enabled = dangerWeight > 0f;
        lowPass.cutoffFrequency = Mathf.Lerp(NoFilterCutoff, lowPassCutoff, dangerWeight);
        bgm.pitch = 1f + pitchWobble * dangerWeight * Mathf.Sin(2f * Mathf.PI * Time.unscaledTime / pitchPeriod);
    }

    // ───────────── 공개 API ─────────────

    /// <summary>BGM 교체. 같은 곡이 이미 나오는 중이면 처음부터 다시 틀지 않음. Bgm.None 이면 정지.</summary>
    public void PlayBgm(Bgm type)
    {
        if (type == currentBgm && bgm.isPlaying) return;
        currentBgm = type;

        if (type == Bgm.None) { bgm.Stop(); return; }
        if (!bgmClips.TryGetValue(type, out var clip)) return;

        bgm.clip = clip;
        bgm.Play();
    }

    /// <summary>BGM 완전 정지 (다음 PlayBgm 때 처음부터).</summary>
    public void StopBgm() => PlayBgm(Bgm.None);

    /// <summary>의식 시작 때 호출. BGM을 즉시 멈추되 위치는 기억함.</summary>
    public void PauseBgm() => bgm.Pause();

    /// <summary>의식 끝날 때 호출. 멈췄던 자리부터 이어서 재생.</summary>
    public void ResumeBgm() => bgm.UnPause();

    /// <summary>효과음 한 번 재생. volumeScale 은 기본 볼륨에 곱해짐 (보통 생략).</summary>
    public void Play(Sfx type, float volumeScale = 1f)
    {
        var clip = GetClip(type);
        if (clip == null) return;
        float baseVolume = SfxVolume.TryGetValue(type, out var v) ? v : 1f;
        sfx.PlayOneShot(clip, baseVolume * volumeScale);
    }

    /// <summary>
    /// 반복 환경음 교체 (인트로 컷 배경음: IntroRoom / IntroHarbor / IntroBoat).
    /// 이전 소리는 fadeSeconds 동안 줄고 새 소리는 같은 시간 동안 커짐. 같은 소리면 무시.
    /// 인트로엔 BGM이 없으니 인트로 시작 때 StopBgm()도 같이 호출.
    /// </summary>
    public void PlayAmbience(Sfx type, float fadeSeconds = 1f)
    {
        if (shuttingDown || this == null || ambA == null || ambB == null) return;
        var clip = GetClip(type);
        if (clip == null) return;
        if (ambA.isPlaying && ambA.clip == clip) return;

        // A를 항상 "지금 나오는 쪽"으로 유지: 기존 A → B로 넘기고 A에 새 소리
        (ambA, ambB) = (ambB, ambA);
        ambA.clip = clip;
        ambA.volume = 0f;
        ambA.Play();
        StartAmbienceFade(1f, fadeSeconds);
    }

    /// <summary>환경음 끄기 (인트로 끝날 때). fadeSeconds 동안 줄어든 뒤 정지.</summary>
    public void StopAmbience(float fadeSeconds = 1f)
    {
        // Unity의 파괴된 Object는 C# null과 다르게 동작하므로 명시적으로 확인.
        if (shuttingDown || this == null || ambA == null || ambB == null) return;

        // 씬 종료 등 즉시 정지 요청은 새 코루틴을 시작하지 않는다.
        if (fadeSeconds <= 0f)
        {
            if (ambFade != null) StopCoroutine(ambFade);
            ambFade = null;
            ambA.Stop();
            ambB.Stop();
            ambA.clip = null;
            ambB.clip = null;
            ambA.volume = 0f;
            ambB.volume = 0f;
            return;
        }

        (ambA, ambB) = (ambB, ambA);   // 지금 나오는 쪽을 B로 보내서 줄이기만 함
        ambA.Stop();
        ambA.clip = null;
        StartAmbienceFade(0f, fadeSeconds);
    }

    void StartAmbienceFade(float targetA, float seconds)
    {
        if (ambFade != null) StopCoroutine(ambFade);
        ambFade = StartCoroutine(AmbienceFade(targetA, seconds));
    }

    /// <summary>A는 targetA까지 올리고 B는 0까지 내림. 끝나면 B 정지.</summary>
    IEnumerator AmbienceFade(float targetA, float seconds)
    {
        if (shuttingDown || ambA == null || ambB == null) yield break;
        float startA = ambA.volume, startB = ambB.volume;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            if (shuttingDown || ambA == null || ambB == null)
            {
                ambFade = null;
                yield break;
            }
            float k = t / seconds;
            ambA.volume = Mathf.Lerp(startA, targetA, k);
            ambB.volume = Mathf.Lerp(startB, 0f, k);
            yield return null;
        }
        if (shuttingDown || ambA == null || ambB == null)
        {
            ambFade = null;
            yield break;
        }
        ambA.volume = targetA;
        ambB.volume = 0f;
        ambB.Stop();
        ambFade = null;
    }

    /// <summary>
    /// 걷는 중인지 알려 주면 발소리를 켜고 끔. 매 프레임 같은 값으로 불러도 됨.
    /// 멈췄다 다시 걸으면 첫 걸음부터 바로 소리가 나도록 처음부터 재생.
    /// </summary>
    public void SetWalking(bool walking)
    {
        if (footstep.clip == null) return;
        if (walking && !footstep.isPlaying) { footstep.time = 0f; footstep.Play(); }
        else if (!walking && footstep.isPlaying) footstep.Stop();
    }

    // ───────────── 내부 ─────────────

    AudioSource MakeSource(string childName, bool loop)
    {
        var go = new GameObject(childName);
        go.transform.SetParent(transform, false);
        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = loop;
        return src;
    }

    /// <summary>볼륨이 0이면 아예 멈추고, 0보다 커지면 다시 재생 (안 들리는 소리를 계속 돌리지 않으려고).</summary>
    static void SetLayerVolume(AudioSource src, float volume)
    {
        src.volume = volume;
        if (src.clip == null) return;
        if (volume > 0f && !src.isPlaying) src.Play();
        else if (volume <= 0f && src.isPlaying) src.Stop();
    }

    AudioClip GetClip(Sfx type) => sfxClips.TryGetValue(type, out var c) ? c : null;

    /// <summary>clips 배열을 파일 이름으로 찾아 enum 별 표로 정리. 빠진 파일은 시작할 때 한 번만 경고.</summary>
    void BuildClipTables()
    {
        var byName = new Dictionary<string, AudioClip>();
        if (clips != null)
            foreach (var c in clips)
                if (c != null) byName[c.name] = c;

        foreach (Bgm b in Enum.GetValues(typeof(Bgm)))
        {
            if (b == Bgm.None) continue;
            string file = "BGM_" + ToSnake(b.ToString());
            if (byName.TryGetValue(file, out var c)) bgmClips[b] = c;
            else Debug.LogWarning($"[AudioManager] {file} 클립 없음");
        }
        foreach (Sfx s in Enum.GetValues(typeof(Sfx)))
        {
            string file = "SFX_" + ToSnake(s.ToString());
            if (byName.TryGetValue(file, out var c)) sfxClips[s] = c;
            else Debug.LogWarning($"[AudioManager] {file} 클립 없음");
        }
    }

    /// <summary>"EndingEscape" → "ending_escape"</summary>
    static string ToSnake(string pascal)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < pascal.Length; i++)
        {
            char ch = pascal[i];
            if (char.IsUpper(ch) && i > 0) sb.Append('_');
            sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

#if UNITY_EDITOR
    /// <summary>에디터 전용: Assets/_Project/Audio 안의 오디오를 clips 배열에 한 번에 채움.</summary>
    [ContextMenu("클립 자동 채우기 (Assets/_Project/Audio)")]
    void AutoFillClips()
    {
        var guids = UnityEditor.AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/_Project/Audio" });
        var list = new List<AudioClip>();
        foreach (var g in guids)
            list.Add(UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(UnityEditor.AssetDatabase.GUIDToAssetPath(g)));
        clips = list.ToArray();
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[AudioManager] 클립 {clips.Length}개 채움");
    }
#endif
}