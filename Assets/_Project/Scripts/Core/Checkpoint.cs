// A가 장소 입구마다 배치 (Collider2D 범위에 플레이어가 들어오면 저장).

using UnityEngine;

/// <summary>
/// 체크포인트. 플레이어가 이 범위에 들어오면 "마지막으로 들어온 장소"로 기록.
/// 게임오버 후 여기서 다시 시작한다.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Checkpoint : MonoBehaviour
{
    /// <summary>체크포인트를 한 번이라도 밟았는지.</summary>
    public static bool HasPosition { get; private set; }

    /// <summary>마지막으로 밟은 체크포인트의 부활 위치.</summary>
    public static Vector2 LastPosition { get; private set; }

    [SerializeField] 
    private Transform respawnPoint;   // 비워 두면 이 오브젝트 위치에서 부활

    private void Reset()
    {
        // 컴포넌트를 처음 붙일 때 Collider를 트리거로 자동 설정
        GetComponent<Collider2D>().isTrigger = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerController>() == null) return;

        HasPosition = true;
        LastPosition = respawnPoint != null ? (Vector2)respawnPoint.position : (Vector2)transform.position;
    }

    // Play 누를 때마다 이전 기록 비우기
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        HasPosition = false;
    }
}
