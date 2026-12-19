// 타이틀 전용. Play 후 버튼과 키보드 입력으로 기존 게임 진입.
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public sealed class JamTitleMenu : MonoBehaviour
{
    [SerializeField] private Sprite normal;
    [SerializeField] private Sprite hover;
    [SerializeField] private Sprite pressed;
    [SerializeField] private string nextScene = "Village";

    private Button startButton;
    private bool loading;

    private void Awake()
    {
        // 씬에 배치된 원본 UI 이미지 그대로 Button 동작만 추가한다.
        var image = GetComponent<Image>();
        if (normal != null) image.sprite = normal;

        startButton = GetComponent<Button>();
        if (startButton == null) startButton = gameObject.AddComponent<Button>();
        startButton.targetGraphic = image;
        startButton.transition = Selectable.Transition.SpriteSwap;
        startButton.spriteState = new SpriteState
        {
            highlightedSprite = hover,
            pressedSprite = pressed,
            selectedSprite = hover,
            disabledSprite = normal
        };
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
