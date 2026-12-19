// 타이틀 전용. Play 후 버튼과 키보드 입력으로 기존 게임 진입.
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Events;
using TMPro;

public sealed class JamTitleMenu : MonoBehaviour
{
    [SerializeField] private TMP_Text label;
    [SerializeField] private TMP_Text quitLabel;
    [SerializeField] private string nextScene = "Village";

    private Button startButton;
    private Button quitButton;
    private bool loading;

    private void Awake()
    {
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        startButton = SetupTextButton(label, StartGame);
        quitButton = SetupTextButton(quitLabel, QuitGame);
    }

    private static Button SetupTextButton(TMP_Text text, UnityAction onClick)
    {
        // 두 메뉴는 박스 없이 흰색 텍스트만 클릭하는 방식.
        if (text == null)
        {
            Debug.LogError("[Title] 메뉴 글자 연결이 누락되었습니다.");
            return null;
        }
        text.color = GameTextPalette.White;
        text.raycastTarget = true;
        var button = text.GetComponent<Button>();
        if (button == null) button = text.gameObject.AddComponent<Button>();
        button.targetGraphic = text;
        button.transition = Selectable.Transition.ColorTint;
        var colors = ColorBlock.defaultColorBlock;
        // ColorBlock은 글자 원래 색에 곱해지는 배율이라 흰색(1)을 유지한다.
        colors.normalColor = Color.white;
        colors.highlightedColor = Color.white;
        colors.selectedColor = Color.white;
        colors.pressedColor = new Color(1f, 1f, 1f, 0.65f);
        colors.disabledColor = new Color(1f, 1f, 1f, 0.5f);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        var navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;
        button.onClick.AddListener(onClick);
        return button;
    }

    private void Start()
    {
        AudioManager.I?.PlayBgm(Bgm.Title);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Return) ||
            Input.GetKeyDown(KeyCode.KeypadEnter))
            StartGame();
    }

    public void StartGame()
    {
        if (loading) return;
        if (string.IsNullOrWhiteSpace(nextScene) || !Application.CanStreamedLevelBeLoaded(nextScene))
        {
            Debug.LogError("[Title] Build Settings에 다음 씬을 등록하세요: " + nextScene);
            return;
        }
        loading = true;
        if (startButton != null) startButton.interactable = false;
        if (quitButton != null) quitButton.interactable = false;
        AudioManager.I?.Play(Sfx.Select);
        GameState.I?.ResetForNewGame();
        // 현재는 Village로 진입하면 기존 인트로 자동 재생. 중간 씬 추가 시
        // Inspector의 Next Scene만 바꾸고 그 씬을 Build Settings에 등록한다.
        SceneManager.LoadScene(nextScene, LoadSceneMode.Single);
    }

    public void QuitGame()
    {
        if (loading) return;
        loading = true;
        AudioManager.I?.StopBgm();
        AudioManager.I?.StopAmbience(0f);
#if UNITY_EDITOR
        // Editor에서는 앱 종료 대신 Play 모드를 나간다.
        UnityEditor.EditorApplication.isPlaying = false;
#else
        // WebGL은 Unity 플레이어만 종료하며 브라우저 페이지 자체는 유지된다.
        Application.Quit();
#endif
    }

    private void OnDestroy()
    {
        if (startButton != null) startButton.onClick.RemoveListener(StartGame);
        if (quitButton != null) quitButton.onClick.RemoveListener(QuitGame);
    }
}
