// 대사 fx 중 '화면·소리' 효과 담당 (코더 B). 글자 효과(shake·big·small·slow·red)는 A의 대화창이 처리.
// 씬에 둘 필요 없음: 게임 시작 시 자동 생성, 씬이 바뀌면 그 씬의 DialogueSystem에 알아서 다시 붙음.

using UnityEngine;

/// <summary>
/// A의 DialogueSystem.FxRequested를 듣고 화면 효과를 건다.
/// camshake / camshake_strong / fadeout / fadein / zoom_player / zoom_headline / silence / vignette
/// + objection·awaken 효과음. 대사가 끝나면 확대는 원래대로 (암전은 다음 fadein이나 씬 전환 때까지 유지).
/// </summary>
public class DialogueFxBridge : MonoBehaviour
{
    DialogueSystem hooked;   // 지금 구독 중인 대화창
    bool wasPlaying;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void AutoCreate()
    {
        var go = new GameObject("[DialogueFxBridge]");
        DontDestroyOnLoad(go);
        go.AddComponent<DialogueFxBridge>();
    }

    void Update()
    {
        // 씬마다 대화창이 새로 생기니 바뀌었으면 다시 구독
        var ds = DialogueSystem.I;
        if (ds != hooked)
        {
            if (hooked != null) hooked.FxRequested -= OnFx;
            hooked = ds;
            if (hooked != null) hooked.FxRequested += OnFx;
            wasPlaying = false;
        }
        if (hooked == null) return;

        // 대화가 끝나는 순간 확대 해제 (zoom은 대사 한 묶음 동안만)
        bool playing = hooked.IsPlaying;
        if (wasPlaying && !playing) ScreenFx.Zoom(false);
        wasPlaying = playing;
    }

    void OnDestroy()
    {
        if (hooked != null) hooked.FxRequested -= OnFx;
    }

    static void LookAtPlayer()
    {
        var player = FindObjectOfType<PlayerController>();
        if (player == null) return;

        const float turnDelay = 0.15f;
        const float hold = 2.0f;
        ScreenFx.ZoomAtPlayerFor(player, turnDelay + hold + 0.15f);
        // 비활성 실내·퇴장 주민은 건드리지 않고, 실제 현재 장면 주민만 돌린다.
        foreach (var villager in FindObjectsOfType<Villager>())
            if (villager.gameObject.scene == player.gameObject.scene)
                villager.LookAtPlayerFor(player.transform, turnDelay, hold);
    }

    void OnFx(string fx)
    {
        switch (fx)
        {
            case "camshake":        ScreenFx.CamShake(ScreenFx.Shake.Normal); break;
            case "camshake_strong": ScreenFx.CamShake(ScreenFx.Shake.Strong); break;
            case "fadeout":         ScreenFx.Fade(true); break;
            case "fadein":          ScreenFx.Fade(false); break;
            case "zoom_player":     ScreenFx.ZoomAtPlayer(); break;
            case "crowd_look_player": LookAtPlayer(); break;
            case "zoom_headline":   ScreenFx.Zoom(true); break;
            case "silence":         AudioManager.I?.StopBgm(); break;   // 다음 BGM은 그 장면 담당이 다시 켬
            case "vignette":        SuspicionScreenFx.PulseVignette(); break;
            case "objection":       AudioManager.I?.Play(Sfx.Objection); break;   // FX_objection 그림은 대화창(A)
            case "awaken":          AudioManager.I?.Play(Sfx.Awaken); break;      // 초상화 반전은 대화창(A)
            // shake·big·small·slow·red는 글자 효과 → A 대화창
        }
    }
}
