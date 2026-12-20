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
    private bool pressedStart;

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
        var audio = AudioManager.I;
        if (audio != null) audio.PlayBgm(Bgm.Title);
    }

    private void Update()
    {
        if (loading) return;
        if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Return) ||
            Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            StartGame();
            return;
        }

        // 크레딧에서 돌아온 뒤 EventSystem의 클릭 처리가 누락되어도 동일한 시작 버튼을 누를 수 있다.
        // 시작 글자 안에서 누르고 뗀 경우만 허용하며, 정상 Button.onClick과의 중복은 loading으로 차단한다.
        if (Input.GetMouseButtonDown(0)) pressedStart = PointerOnStart();
        if (Input.GetMouseButtonUp(0))
        {
            bool clicked = pressedStart && PointerOnStart();
            pressedStart = false;
            if (clicked) StartGame();
        }
    }

    private bool PointerOnStart()
    {
        if (label == null || startButton == null || !startButton.isActiveAndEnabled ||
            !startButton.interactable) return false;
        var canvas = label.canvas;
        Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;
        return RectTransformUtility.RectangleContainsScreenPoint(label.rectTransform, Input.mousePosition, camera);
    }

    public void StartGame()
    {
        if (loading) return;
        if (string.IsNullOrWhiteSpace(nextScene) || !Application.CanStreamedLevelBeLoaded(nextScene))
        {
            Debug.LogError("[Title] Build Settings에 다음 씬을 등록하세요: " + nextScene);
            return;
        }
        SetLoading(true);
        try
        {
            // 새 게임 상태를 먼저 초기화하고, 선택 효과음 실패는 씬 진입을 막지 않게 분리한다.
            GameState.EnsureInstance().ResetForNewGame();
            try
            {
                var audio = AudioManager.I;
                if (audio != null) audio.Play(Sfx.Select);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Title] 선택 효과음 재생 실패: " + ex.Message);
            }

            Debug.Log("[Title] 새 게임 시작 → " + nextScene);
            // 정상 실행과 크레딧 복귀 이후 모두 동일한 단일 씬 로드 경로.
            // Village의 기존 자동 인트로가 이어서 재생된다.
            var operation = SceneManager.LoadSceneAsync(nextScene, LoadSceneMode.Single);
            if (operation == null)
                throw new System.InvalidOperationException("씬 로드 요청 실패: " + nextScene);
        }
        catch (System.Exception ex)
        {
            // 초기화 / 로드 실패로 시작 버튼이 영구적으로 잠기지 않도록 복구.
            SetLoading(false);
            Debug.LogError("[Title] 게임 시작 실패: " + ex);
        }
    }

    private void SetLoading(bool value)
    {
        loading = value;
        pressedStart = false;
        if (startButton != null) startButton.interactable = !value;
        if (quitButton != null) quitButton.interactable = !value;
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
