// Title 씬 전용 (코더 B 씬). Title 씬의 빈 오브젝트 "TitleController"에 붙임.
// '게임 시작' 버튼 On Click() → TitleController.StartGame

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 타이틀 화면. 타이틀 BGM 재생, 시작 버튼을 키보드로도 고를 수 있게 첫 선택,
/// 시작 버튼을 누르면 게임 상태를 초기화하고 인트로가 있는 씬으로 이동.
/// </summary>
public class TitleController : MonoBehaviour
{
    [SerializeField] private Button startButton;
    [SerializeField] private string introScene = "Village";   // 인트로가 들어 있는 씬 (A와 확정되면 바꿈)

    private bool started;

    private void Start()
    {
        AudioManager.I?.PlayBgm(Bgm.Title);

        // 처음부터 선택 상태 → 키보드(Enter)로 바로 시작 가능, Selected Sprite(_hover)가 보임
        if (startButton != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(startButton.gameObject);
    }

    private void Update()
    {
        // 마우스로 빈 곳을 클릭하면 선택이 풀려 키보드가 안 먹음 → 다시 잡아 줌
        if (!started && startButton != null && EventSystem.current != null
            && EventSystem.current.currentSelectedGameObject == null)
            EventSystem.current.SetSelectedGameObject(startButton.gameObject);
    }

    /// <summary>'게임 시작' 버튼 On Click()에 연결. 두 번 눌려도 한 번만 시작.</summary>
    public void StartGame()
    {
        if (started) return;
        started = true;
        if (startButton != null) startButton.interactable = false;

        AudioManager.I?.Play(Sfx.Select);
        GameState.I.ResetForNewGame();
        SceneManager.LoadScene(introScene);
    }
}
