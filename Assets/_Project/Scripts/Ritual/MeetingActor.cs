// 씬에 직접 붙이지 않음: HallCrowd가 회의장(ChiefHall/MeetingActors)의 그림 오브젝트마다 실행 중에 붙임.
// A가 만든 회의장 주민은 SpriteRenderer만 있는 오브젝트라, 고개 돌리기·박수·깨어남·퇴장을 이 스크립트가 대신 함.

using System.Collections;
using UnityEngine;

/// <summary>
/// 회의장 주민 한 명. 지금 붙은 그림 이름(Char_{key}_{방향}_01)으로 누구인지 알아내고,
/// CharacterSpriteLibrary에서 같은 사람의 다른 그림을 찾아 바꿔 끼움.
/// side 그림은 왼쪽을 보고 있어서 오른쪽은 좌우반전 (Villager와 같은 규칙, 이장님은 right 그림이 따로 있음).
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class MeetingActor : MonoBehaviour
{
    /// <summary>jeong / choi / park / han / chief / extra</summary>
    public string Id { get; private set; } = "extra";
    public bool IsNamed => Id == "jeong" || Id == "choi" || Id == "park" || Id == "han";
    public bool IsChief => Id == "chief";
    public bool IsAwake { get; private set; }
    public bool HasLeft { get; private set; }
    public Dir Facing { get; private set; } = Dir.Up;

    SpriteRenderer sr;
    CharacterSpriteLibrary lib;
    string key;          // 그림 이름의 사람 부분 (jeong, villager1 ...)
    Coroutine routine;
    bool gazeActive;
    Dir gazeBefore;
    bool leaving;

    private void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        lib = CharacterSpriteLibrary.Load();

        // 그림 이름 "Char_jeong_up_01" → key "jeong", 방향 up
        string n = sr.sprite != null ? sr.sprite.name : "";
        var parts = n.Split('_');
        if (parts.Length >= 3 && parts[0] == "Char")
        {
            key = parts[1];
            Facing = parts[2] == "down" ? Dir.Down : parts[2] == "side" ? Dir.Left : parts[2] == "right" ? Dir.Right : Dir.Up;
        }
        else
        {
            key = gameObject.name.ToLower();
        }

        Id = key == "jeong" || key == "choi" || key == "park" || key == "han" || key == "chief" ? key : "extra";
    }

    // ── 공개 동작 ──────────────────────────────────────────

    /// <summary>방향 바꾸기 (서 있는 그림).</summary>
    public void Face(Dir d)
    {
        // 마지막 박수나 다른 명시적인 방향 변경이 들어오면 응시 복원이 덮어쓰지 않게.
        if (gazeActive)
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
            gazeActive = false;
        }
        Facing = d;
        Show("01", false);
    }

    /// <summary>깨어남: 주인공 쪽으로 고개를 돌리고 그대로 유지.</summary>
    public void Awaken(Vector3 lookAt, float delay = 0f)
    {
        if (IsAwake)
        {
            return;
        }

        IsAwake = true;

        // 설득 상태만 기록하고 현재 방향은 유지
        awakeDir = Facing;
    }

    Dir awakeDir;

    private void OnEnable()
    {
        // 회의장이 꺼졌다 다시 켜져도(다음 날 회의) 깨어난 주민은 주인공 쪽을 봄
        if (IsAwake && !HasLeft && sr != null) Face(awakeDir);
    }

    /// <summary>해당 위치 반대쪽으로 고개를 돌림 (마지막 박수에서 이장님에게 등 돌리기).</summary>
    public void LookAwayFrom(Vector3 worldPos)
    {
        Face(SnapToDir(transform.position - worldPos));
    }

    /// <summary>회의에서 잘못 제시한 단서나 삼박 실패에 반응하여 주인공 응시.</summary>
    public void LookAtPlayerFor(Transform target, float delay, float hold, bool clapPose)
    {
        if (target == null || IsChief || HasLeft || leaving || !isActiveAndEnabled) return;
        Run(GazeRoutine(target, delay, hold, clapPose));
    }

    IEnumerator GazeRoutine(Transform target, float delay, float hold, bool clapPose)
    {
        gazeBefore = Facing;
        gazeActive = true;
        yield return new WaitForSecondsRealtime(delay);
        if (target != null)
        {
            Facing = SnapToDir(target.position - transform.position);
            if (clapPose) Show("clap_02", true);
            else Show("01", false);
        }
        yield return new WaitForSecondsRealtime(hold);
        RestoreGaze();
    }

    void RestoreGaze()
    {
        if (!gazeActive) return;
        gazeActive = false;
        Face(gazeBefore);
    }

    void OnDisable()
    {
        if (!gazeActive) return;
        if (routine != null) StopCoroutine(routine);
        routine = null;
        RestoreGaze();
    }

    /// <summary>박수 한 번 (손 모았다 펴기).</summary>
    public void PlayClapOnce()
    {
        if (HasLeft || leaving) return;
        Run(ClapRoutine());
    }

    /// <summary>delay초 뒤 출구로 걸어가서 사라짐. 가로 먼저, 그다음 세로.</summary>
    public void WalkOut(Vector3 exit, float delay)
    {
        if (HasLeft || leaving) return;
        leaving = true;
        Run(LeaveRoutine(exit, delay));
    }

    // ── 진행 ───────────────────────────────────────────────

    IEnumerator AwakenRoutine(Dir d, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        Face(d);
    }

    IEnumerator ClapRoutine()
    {
        Show("clap_01", true);
        yield return new WaitForSeconds(0.12f);
        Show("clap_02", true);
        yield return new WaitForSeconds(0.12f);
        Show("01", false);
    }

    IEnumerator LeaveRoutine(Vector3 exit, float delay)
    {
        yield return new WaitForSeconds(delay);
        Vector3 corner = new Vector3(exit.x, transform.position.y, transform.position.z);
        yield return WalkTo(corner);
        yield return WalkTo(new Vector3(exit.x, exit.y, transform.position.z));
        HasLeft = true;
        gameObject.SetActive(false);
    }

    IEnumerator WalkTo(Vector3 target)
    {
        const float speed = 1.7f;   // 칸/초 (일반 주민 배회 1.125보다 조금 빠르게)
        float animT = 0f;
        while (true)
        {
            Vector3 to = target - transform.position;
            float step = speed * Time.deltaTime;
            if (to.magnitude <= step) { transform.position = target; yield break; }

            Facing = SnapToDir(to);
            animT += Time.deltaTime;
            // 걷기 02 → 01 → 03 → 01 (Villager와 같은 순서)
            int f = (int)(animT / 0.15f) % 4;
            Show(f == 0 ? "02" : f == 2 ? "03" : "01", false);

            transform.position += to.normalized * step;
            yield return null;
        }
    }

    // ── 그림 ───────────────────────────────────────────────

    /// <summary>frame: "01"/"02"/"03" 또는 "clap_01"/"clap_02".</summary>
    void Show(string frame, bool clap)
    {
        if (lib == null || sr == null) return;

        // 이장님만 right 그림이 따로 있음. 나머지는 side를 좌우반전.
        string dir;
        bool flip = false;
        switch (Facing)
        {
            case Dir.Up: dir = "up"; break;
            case Dir.Down: dir = "down"; break;
            case Dir.Left: dir = IsChief ? "left" : "side"; break;
            default:
                if (IsChief) dir = "right";
                else { dir = "side"; flip = true; }
                break;
        }

        Sprite s = lib.Get($"Char_{key}_{dir}_{frame}");
        if (s == null && clap) s = lib.Get($"Char_{key}_{dir}_01");   // 박수 그림이 없으면 서 있는 그림
        if (s == null) return;
        sr.sprite = s;
        sr.flipX = flip;
    }

    void Run(IEnumerator r)
    {
        if (!isActiveAndEnabled) return;
        if (routine != null) StopCoroutine(routine);
        RestoreGaze();
        routine = StartCoroutine(r);
    }

    static Dir SnapToDir(Vector3 v)
    {
        if (Mathf.Abs(v.x) > Mathf.Abs(v.y)) return v.x > 0 ? Dir.Right : Dir.Left;
        return v.y > 0 ? Dir.Up : Dir.Down;
    }
}
