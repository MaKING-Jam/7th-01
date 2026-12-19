// 타이틀 전용. Play 후 버튼과 키보드 입력으로 기존 게임 진입.
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public sealed class JamTitleMenu : MonoBehaviour
{
    [SerializeField] private TMP_Text label;
    [SerializeField] private string nextScene = "Village";

    private Button startButton;
    private bool loading;

    private void Awake()
    {
        // 박스 이미지는 없고, 흰색 갈무리 텍스트 자체가 클릭/호버 대상이다.
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.color = Color.white;
            label.raycastTarget = true;
        }

        startButton = GetComponent<Button>();
        if (startButton == null) startButton = gameObject.AddComponent<Button>();
        startButton.targetGraphic = label;
        startButton.transition = Selectable.Transition.ColorTint;
        var colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = Color.white;
        colors.selectedColor = Color.white;
        colors.pressedColor = new Color(1f, 1f, 1f, 0.65f);
        colors.disabledColor = new Color(1f, 1f, 1f, 0.5f);
        colors.fadeDuration = 0.08f;
        startButton.colors = colors;
        var navigation = startButton.navigation;
        navigation.mode = Navigation.Mode.None;
        startButton.navigation = navigation;
        startButton.onClick.AddListener(StartGame);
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
        AudioManager.I?.Play(Sfx.Select);
        GameState.I?.ResetForNewGame();
        // 현재는 Village로 진입하면 기존 인트로 자동 재생. 중간 씬 추가 시
        // Inspector의 Next Scene만 바꾸고 그 씬을 Build Settings에 등록한다.
        SceneManager.LoadScene(nextScene, LoadSceneMode.Single);
    }

    private void OnDestroy()
    {
        if (startButton != null) startButton.onClick.RemoveListener(StartGame);
    }
}
