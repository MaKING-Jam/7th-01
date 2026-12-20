// 전역 이벤트 허브. 씬/오브젝트끼리 서로 참조하지 않고 이벤트로만 소식을 주고받는다.
//
// 구독(듣기):   void OnEnable()  { GameEvents.RitualStarted += OnRitual; }
//               void OnDisable() { GameEvents.RitualStarted -= OnRitual; }   ← 해제 꼭 하기!
// 발생(알리기): GameEvents.RaiseRitualStarted(Landmark.Well);
//
// event 는 선언한 클래스 밖에서 직접 Invoke 할 수 없어서, Raise○○ 메서드를 통해서만 쏜다.

using System;

public static class GameEvents
{
    public static event Action<Landmark> RitualStarted;   // 의식 시작, 바라볼 장소 (B가 쏨)
    public static event Action<bool>     RitualEnded;     // 성공 여부 (B가 쏨)
    public static event Action<int>      SuspicionChanged;// 새 의심 값 0~100 (GameState가 쏨)
    public static event Action<string, string, bool> StatusNotice; // 값, 이유, 경고 여부 (일시적 HUD)
    public static event Action<string>   ClueCollected;   // 설득 단서 ID (GameState가 쏨)
    public static event Action<string>   VillagerAwakened;// 주민 ID (GameState가 쏨)
    public static event Action           Caught;          // 의심 100 (GameState가 쏨)
    public static event Action<int>      DayStarted;      // v3: 1~3일차 시작 (GameState가 쏨)
    public static event Action<int>      DayEnded;        // v3: 하루 탐색 끝 → 회의 (B DayManager가 쏨)

    // ?.Invoke : 구독자가 아무도 없으면(null) 그냥 넘어감 → NullReferenceException 방지
    public static void RaiseRitualStarted(Landmark l)    => RitualStarted?.Invoke(l);
    public static void RaiseRitualEnded(bool success)    => RitualEnded?.Invoke(success);
    public static void RaiseSuspicionChanged(int value)  => SuspicionChanged?.Invoke(value);
    public static void RaiseStatusNotice(string value, string reason, bool warning) =>
        StatusNotice?.Invoke(value, reason, warning);
    public static void RaiseClueCollected(string id)     => ClueCollected?.Invoke(id);
    public static void RaiseVillagerAwakened(string id)  => VillagerAwakened?.Invoke(id);
    public static void RaiseCaught()                     => Caught?.Invoke();
    public static void RaiseDayStarted(int day)          => DayStarted?.Invoke(day);
    public static void RaiseDayEnded(int day)            => DayEnded?.Invoke(day);
}
