using UnityEngine;

// 원본 프리팹은 Prefabs 폴더에 유지하고 Resources의 참조 에셋만 로딩한다.
public sealed class GameOverPrefabReference : ScriptableObject
{
    [SerializeField] private GameObject prefab;

    public static GameObject LoadPrefab()
    {
        var reference = Resources.Load<GameOverPrefabReference>("GameOverPrefabReference");
        return reference != null ? reference.prefab : null;
    }
}
