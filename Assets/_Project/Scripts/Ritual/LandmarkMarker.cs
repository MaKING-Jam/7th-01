using UnityEngine;

/// <summary>
/// 박수 의식 때 주민들이 바라보는 장소 표시.
/// 빈 오브젝트에 붙이고 Landmark 값을 고른 뒤, 그 장소 위치에 둔다. (A가 씬에 4곳 배치)
/// Hall 씬에서는 이장님 자리에 ChiefHouse 하나만 두면 "이장님을 보고 박수"가 된다.
/// </summary>
public class LandmarkMarker : MonoBehaviour
{
    [SerializeField]
    private Landmark landmark;

    /// <summary>이 마커가 나타내는 장소.</summary>
    public Landmark Landmark => landmark;

    // 씬 뷰에서만 보이는 노란 원 (게임 화면·빌드에는 안 나옴)
    private void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, 0.5f);
    }
}
