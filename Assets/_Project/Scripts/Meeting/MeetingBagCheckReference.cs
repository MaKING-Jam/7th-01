using UnityEngine;

// 원본 BagCheck.prefab을 Prefabs에 그대로 두고, Resources의 작은 참조 에셋으로 로딩.
// 씬 편집 없이 WebGL 빌드에서도 원본 프리팹을 참조할 수 있다.
public sealed class MeetingBagCheckReference : ScriptableObject
{
    [SerializeField] private GameObject prefab;

    public static BagCheckController EnsureAvailable()
    {
        // 담당자가 수동 배치한 검사 프리팹이 있으면 절대로 중복 생성하지 않는다.
        if (BagCheckController.I != null)
        {
            if (BagCheckController.I.isActiveAndEnabled) return BagCheckController.I;
            Debug.LogWarning("[Meeting] 기존 소지품 검사 컴포넌트가 비활성화되어 있습니다.");
            return null;
        }

        var existing = FindObjectOfType<BagCheckController>(true);
        if (existing != null)
        {
            if (existing.isActiveAndEnabled) return existing;
            // 팀원이 배치한 비활성 오브젝트를 임의로 변경하거나 복제하지 않는다.
            Debug.LogWarning("[Meeting] 배치된 소지품 검사 프리팹이 비활성화되어 있습니다.");
            return null;
        }

        var reference = Resources.Load<MeetingBagCheckReference>("MeetingBagCheckReference");
        if (reference == null || reference.prefab == null ||
            reference.prefab.GetComponent<BagCheckController>() == null)
        {
            Debug.LogError("[Meeting] 기존 BagCheck.prefab 참조를 불러오지 못했습니다.");
            return null;
        }

        GameObject instance = Instantiate(reference.prefab);
        instance.name = "[BagCheck]";
        var bag = instance.GetComponent<BagCheckController>();
        if (bag == null || !bag.isActiveAndEnabled)
        {
            Destroy(instance);
            Debug.LogError("[Meeting] BagCheck 프리팹 초기화 실패.");
            return null;
        }

        return bag;
    }
}
