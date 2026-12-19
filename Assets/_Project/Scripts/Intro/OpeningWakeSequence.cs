// IntroCutscene 프리팹의 보조 컴포넌트.
// Village의 기존 빈집/출입문/대화 시스템을 재사용하므로 Village.unity 수정 불필요.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class OpeningWakeSequence : MonoBehaviour
{
    [Header("Village 빈집 (기존 To_EmptyIn 목적 좌표)")]
    [SerializeField] private Vector2 roomDestination = new Vector2(0f, 1f);
    [SerializeField] private Vector2 wakeLocalPosition = new Vector2(-1.4f, -0.7f);

    [Header("정 씨 기존 걷기 스프라이트 (왼쪽 방향)")]
    [SerializeField] private Sprite[] jeongSideFrames;
    [SerializeField, Min(0.1f)] private float jeongWalkSpeed = 4f;
    [SerializeField] private Sprite jeongUp, jeongDown;
    [SerializeField] private Sprite[] jeongUpClap, jeongDownClap, jeongSideClap;

    private IntroCutscene introAudio;
    private GameState state;
    private MapTransitionManager map;
    private DialogueSystem dialogueSystem;
    private PlayerController player;
    private GameObject room;
    private Transform roomDoor;
    private GameObject wakeMarker;
    private SpriteRenderer jeong;
    private RitualManager ritual;
    private bool ownsTutorial;
    private bool guideRitual;
    private Dir guideDirection;
    private Coroutine guideClap;
    private bool holdsTransitionDialogue;
    private bool holdsMotionLock;
    private bool previousMotionLock;
    private DialogueLine[] lines;
    private bool segmentCompleted;

    public bool RoomReady { get; private set; }

    /// <summary>컷신의 화면이 아직 검고 입력이 잠겨 있는 동안 필요한 객체 확인.</summary>
    public bool Prepare()
    {
        introAudio = GetComponent<IntroCutscene>();
        state = GameState.I;
        map = MapTransitionManager.I;
        dialogueSystem = DialogueSystem.I;
        player = FindObjectOfType<PlayerController>();
        ritual = RitualManager.I;
        lines = DialogueData.getLines("opening_wake");

        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            if (root.name == "EmptyHouseInterior")
            {
                room = root;
                break;
            }

        roomDoor = room != null ? room.transform.Find("EmptyIn") : null;
        if (state == null || map == null || dialogueSystem == null || player == null ||
            room == null || roomDoor == null || lines == null || lines.Length < 3)
        {
            Debug.LogWarning("[Wake] 빈집/플레이어/대화 설정이 없어 기존 마을 시작으로 진행합니다.");
            return false;
        }
        if (state.InDialogue || dialogueSystem.IsPlaying ||
            (ritual != null && ritual.IsActive))
        {
            Debug.LogWarning("[Wake] 다른 대화 또는 의식 진행 중이라 빈집 연출을 건너뜁니다.");
            return false;
        }

        // 안내가 끝날 때까지 자동 의식, 엇박 페널티 및 탐색 시간 정지.
        ownsTutorial = ritual != null && ritual.isActiveAndEnabled;
        if (ownsTutorial) ritual.SetOpeningTutorialMode(true);
        return true;
    }

    /// <summary>부모 인트로가 잠금을 해제한 직후 호출. 기존 문 이동 API 사용.</summary>
    public IEnumerator MoveIntoRoom()
    {
        RoomReady = false;
        if (state == null || state.InputLocked || state.InDialogue)
        {
            Debug.LogWarning("[Wake] 기존 입력 잠금 때문에 빈집 이동을 시작할 수 없습니다.");
            yield break;
        }

        // 실제 침구는 좌측에 있고 벽/침구 콜라이더를 피해 그 오른쪽 바닥에서 시작.
        wakeMarker = new GameObject("[OpeningWakeSpawn]");
        wakeMarker.transform.SetParent(room.transform, false);
        wakeMarker.transform.localPosition = new Vector3(wakeLocalPosition.x, wakeLocalPosition.y, 0f);

        map.MoveTo(player, room, roomDestination, wakeMarker.transform);
        if (!state.InputLocked && map.CurrentArea != room)
        {
            Debug.LogWarning("[Wake] MapTransitionManager가 빈집 이동을 시작하지 못했습니다.");
            yield break;
        }

        // MapTransitionManager가 잠금을 풀고 부모가 다시 얻기까지 하루 타이머 정지.
        state.InDialogue = true;
        holdsTransitionDialogue = true;
        float timeout = Time.unscaledTime + 5f;
        while (map != null && state != null &&
               (map.CurrentArea != room || state.InputLocked) &&
               Time.unscaledTime < timeout)
            yield return null;

        RoomReady = map != null && state != null && map.CurrentArea == room && !state.InputLocked;
        if (!RoomReady)
            Debug.LogWarning("[Wake] 빈집 전환이 끝나지 않았습니다.");
        else
            Debug.Log("[Wake] 빈집 시작 지점으로 이동 완료.");

        if (wakeMarker != null)
        {
            Destroy(wakeMarker);
            wakeMarker = null;
        }
    }

    /// <summary>부모가 방 전환 후 입력 잠금을 얻은 다음 임시 대화 플래그 해제.</summary>
    public void CompleteTransitionHold()
    {
        if (!holdsTransitionDialogue) return;
        holdsTransitionDialogue = false;
        if (state != null && (dialogueSystem == null || !dialogueSystem.IsPlaying))
            state.InDialogue = false;
    }

    /// <summary>검은 화면에서 방이 밝아진 뒤 기존 대화 UI로 오프닝 진행.</summary>
    public IEnumerator PlayOpeningDialogue()
    {
        if (!RoomReady || dialogueSystem == null || state == null) yield break;

        // 첫 두 줄: 낯선 방에서 깨어나 상황 파악.
        yield return PlaySegment(0, 2);
        if (!segmentCompleted)
        {
            Cleanup();
            yield break;
        }

        // 문 열리는 연출: 원본 정 씨 스프라이트가 문 옆에서 플레이어 쪽으로 접근.
        if (introAudio != null) introAudio.PlayOpeningDoor();
        if (CreateJeong())
        {
            Vector3 target = player.transform.position + new Vector3(1.7f, 0.1f, 0f);
            target.z = 0f;
            yield return WalkJeong(target);
        }

        // 나머지 기존 opening_wake 대사 (문이 열리고 정 씨가 국밥을 건네는 내용).
        yield return PlaySegment(2, lines.Length - 2);

        if (segmentCompleted)
        {
            if (ownsTutorial)
                yield return PlayGuidedTutorial();
            else if (jeong != null && roomDoor != null)
                yield return WalkJeong(new Vector3(roomDoor.position.x, roomDoor.position.y, 0f));
        }

        Cleanup();
        Debug.Log("[Wake] 오프닝 대화 종료. 탐색 시작.");
    }

    private IEnumerator PlaySegment(int offset, int count)
    {
        segmentCompleted = false;
        if (dialogueSystem == null || state == null || lines == null) yield break;

        var part = new DialogueLine[count];
        Array.Copy(lines, offset, part, 0, count);
        yield return PlayDialogueLines(part);
    }

    private IEnumerator PlayScript(string key)
    {
        segmentCompleted = false;
        var part = DialogueData.getLines(key);
        if (part == null || part.Length == 0)
        {
            Debug.LogWarning("[Wake] 대사 누락: " + key);
            yield break;
        }
        yield return PlayDialogueLines(part);
    }

    private IEnumerator PlayDialogueLines(DialogueLine[] part)
    {
        segmentCompleted = false;
        if (dialogueSystem == null || state == null) yield break;

        // 빈집의 눈뜨기/정 씨 등장/바깥 안내/의식 종료는 이미 화면에서 진행된다.
        // 해당 지문은 대사창에서 반복하지 않는다. 국그릇 지문만 요청에 따라 유지.
        var visible = new List<DialogueLine>();
        foreach (var line in part)
        {
            if (line == null) continue;
            bool keepBowl = line.type == "narration" &&
                (line.text ?? "").Contains("국그릇을 들고 들어온다");
            if (IntroCutscene.IsStandaloneStage(line) && !keepBowl) continue;
            var display = IntroCutscene.OpeningDisplayLine(line);
            if (!string.IsNullOrEmpty(display.text)) visible.Add(display);
        }

        if (visible.Count == 0)
        {
            // 광장에 나오거나 의식이 끝난 모습만 잠시 보여 주고, Z 입력 없이 이어진다.
            AcquireMotionLock();
            yield return new WaitForSecondsRealtime(0.65f);
            segmentCompleted = true;
            yield break;
        }
        part = visible.ToArray();

        // 기존 DialogueSystem은 InputLocked가 false여야 Z를 읽는다.
        ReleaseMotionLock();

        bool accepted = false;
        try
        {
            accepted = dialogueSystem.PlayLines(part, () =>
            {
                segmentCompleted = true;
                // 대화 직후 이동 애니메이션 / 다음 대사까지 빈 프레임 없이 잠금.
                AcquireMotionLock();
            }, true); // 빈집 오프닝에서만 타이핑 및 타이핑음 사용
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }

        if (!accepted)
        {
            Debug.LogWarning("[Wake] 오프닝 안내 대화 재생 실패.");
            yield break;
        }

        while (!segmentCompleted && dialogueSystem != null && dialogueSystem.IsPlaying)
            yield return null;
    }

    private bool CreateJeong()
    {
        if (room == null || roomDoor == null) return false;
        return CreateJeongAt(room.transform, new Vector3(roomDoor.position.x, roomDoor.position.y, 0f));
    }

    private bool CreateJeongAt(Transform parent, Vector3 position)
    {
        if (parent == null || player == null ||
            jeongSideFrames == null || jeongSideFrames.Length == 0 || jeongSideFrames[0] == null)
            return false;

        var actor = new GameObject("[OpeningJeong]");
        actor.transform.position = position;
        actor.transform.SetParent(parent, true); // 맵 스케일과 무관한 원본 캐릭터 크기.
        jeong = actor.AddComponent<SpriteRenderer>();
        jeong.sprite = jeongSideFrames[0];
        var playerRenderer = player.GetComponent<SpriteRenderer>();
        if (playerRenderer != null)
        {
            jeong.sharedMaterial = playerRenderer.sharedMaterial;
            jeong.sortingLayerID = playerRenderer.sortingLayerID;
            jeong.sortingOrder = playerRenderer.sortingOrder + 1;
        }
        else
            jeong.sortingOrder = 2;
        return true;
    }

    private IEnumerator WalkJeong(Vector3 target)
    {
        if (jeong == null) yield break;
        jeong.flipX = target.x > jeong.transform.position.x;
        float elapsed = 0f;
        int[] steps = { 0, 1, 0, 2 };
        if (introAudio != null && (jeong.transform.position - target).sqrMagnitude > 0.0025f)
            introAudio.StartCutsceneFootsteps(true);

        while (jeong != null && (jeong.transform.position - target).sqrMagnitude > 0.0025f)
        {
            float dt = Time.unscaledDeltaTime;
            jeong.transform.position = Vector3.MoveTowards(jeong.transform.position, target,
                Mathf.Max(0.1f, jeongWalkSpeed) * dt);
            elapsed += dt;
            int frame = steps[Mathf.FloorToInt(elapsed * 8f) % steps.Length];
            if (frame < jeongSideFrames.Length && jeongSideFrames[frame] != null)
                jeong.sprite = jeongSideFrames[frame];
            yield return null;
        }

        if (introAudio != null) introAudio.StopCutsceneFootsteps();
        if (jeong != null)
            jeong.sprite = jeongSideFrames[0];
    }

    private IEnumerator PlayGuidedTutorial()
    {
        yield return PlayScript("tutorial_exit");
        if (!segmentCompleted) yield break;

        if (jeong != null && roomDoor != null)
            yield return WalkJeong(new Vector3(roomDoor.position.x, roomDoor.position.y, 0f));
        DestroyTemporaryJeong();

        // 원래 출입문으로 직접 나와 정 씨와 합류한다.
        dialogueSystem.SetTutorialHint("정 씨를 따라 밖으로 나가세요.\n방향키 이동 · 문으로 이동");
        ReleaseMotionLock();
        while (map != null && state != null && (map.IsIndoors || state.InputLocked))
            yield return null;
        if (map == null || state == null || map.CurrentArea == null || player == null) yield break;
        AcquireMotionLock();
        dialogueSystem.SetTutorialHint(null);
        AudioManager.I?.PlayBgm(Bgm.Village);

        // 실제 마을 NPC는 손대지 않고 오프닝 전용 정 씨만 잠시 등장시킨다.
        Vector3 guidePosition = player.transform.position + new Vector3(-1.3f, 0.1f, 0f);
        guidePosition.z = 0f;
        if (CreateJeongAt(map.CurrentArea.transform, guidePosition))
            jeong.flipX = true;

        yield return PlayScript("tutorial_before");
        if (!segmentCompleted) yield break;
        yield return PlayScript("tutorial_ritual_hint");
        if (!segmentCompleted) yield break;

        RitualManager.Clapped += OnGuideClapped;
        bool success = false;
        while (!success && state != null && ritual != null && map != null && !map.IsIndoors)
        {
            bool finished = false;
            ReleaseMotionLock();
            if (!ritual.TryTriggerOpeningTutorial(ok =>
                {
                    if (this == null) return;
                    success = ok;
                    finished = true;
                    AcquireMotionLock();
                }, out Dir direction))
            {
                Debug.LogWarning("[Wake] 박수 연습 시작 실패. 탐색으로 진행합니다.");
                yield break;
            }

            guideDirection = direction;
            guideRitual = true;
            FaceGuide(direction);
            dialogueSystem.SetTutorialHint("박수 연습: " + DirectionLabel(direction) +
                " 방향키를 짧게 누르세요.\nSpace 한 번 눌러 박수 · 실패해도 괜찮아요");
            while (!finished && ritual != null && ritual.IsActive)
                yield return null;

            guideRitual = false;
            if (!finished) yield break;
            dialogueSystem.SetTutorialHint(null);
            if (!success)
            {
                yield return PlayScript("tutorial_retry");
                if (!segmentCompleted) yield break;
            }
        }
        if (!success) yield break;

        yield return PlayScript("tutorial_after");
        if (!segmentCompleted) yield break;

        // 안내를 마치면 정 씨는 국밥집 문 쪽으로 돌아간다.
        if (jeong != null && map.CurrentArea != null)
        {
            foreach (var door in map.CurrentArea.GetComponentsInChildren<MapTransitionPoint>(true))
            {
                if (door.name != "To_GukbapIn") continue;
                Vector3 target = door.transform.position;
                target.z = 0f;
                if (Vector3.Distance(jeong.transform.position, target) <= 12f)
                    yield return WalkJeong(target);
                break;
            }
        }
        DestroyTemporaryJeong();
        yield return PlayScript("explore_start");
    }

    private static string DirectionLabel(Dir direction)
    {
        switch (direction)
        {
            case Dir.Up: return "위";
            case Dir.Down: return "아래";
            case Dir.Left: return "왼쪽";
            default: return "오른쪽";
        }
    }

    private void FaceGuide(Dir direction)
    {
        if (jeong == null) return;
        Sprite frame = direction == Dir.Up ? jeongUp : direction == Dir.Down ? jeongDown : jeongSideFrames[0];
        if (frame != null) jeong.sprite = frame;
        jeong.flipX = direction == Dir.Right;
    }

    private void OnGuideClapped(int index)
    {
        if (!guideRitual || index != 2 || jeong == null) return;
        if (guideClap != null) StopCoroutine(guideClap);
        guideClap = StartCoroutine(GuideClapMotion());
    }

    private IEnumerator GuideClapMotion()
    {
        var frames = guideDirection == Dir.Up ? jeongUpClap :
            guideDirection == Dir.Down ? jeongDownClap : jeongSideClap;
        if (frames != null)
            foreach (var frame in frames)
            {
                if (jeong == null) yield break;
                if (frame != null) jeong.sprite = frame;
                yield return new WaitForSecondsRealtime(0.12f);
            }
        FaceGuide(guideDirection);
        guideClap = null;
    }

    private void DestroyTemporaryJeong()
    {
        if (jeong != null) Destroy(jeong.gameObject);
        jeong = null;
    }

    private void AcquireMotionLock()
    {
        if (holdsMotionLock || state == null) return;
        previousMotionLock = state.InputLocked;
        state.InputLocked = true;
        holdsMotionLock = true;
    }

    private void ReleaseMotionLock()
    {
        if (!holdsMotionLock) return;
        holdsMotionLock = false;
        if (state != null) state.InputLocked = previousMotionLock;
    }

    public void Cleanup()
    {
        if (introAudio != null) introAudio.StopCutsceneFootsteps();
        CompleteTransitionHold();
        ReleaseMotionLock();
        if (wakeMarker != null) Destroy(wakeMarker);
        wakeMarker = null;
        RitualManager.Clapped -= OnGuideClapped;
        if (guideClap != null) StopCoroutine(guideClap);
        guideClap = null;
        guideRitual = false;
        DestroyTemporaryJeong();

        if (ownsTutorial)
        {
            if (dialogueSystem != null) dialogueSystem.SetTutorialHint(null);
            if (ritual != null) ritual.SetOpeningTutorialMode(false);
        }
        ownsTutorial = false;
    }

    private void OnDestroy() => Cleanup();
}
