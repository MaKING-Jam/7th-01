# 대사 · 회의 · 단서 데이터 (v2, 12/19)

`Assets/_Project/Resources/Data/`에 그대로 넣고 `Resources.Load<TextAsset>("Data/dialogue")`로 읽는다. 원본은 「전체 대본」이고, 이 파일들이 **게임에 들어가는 최종 텍스트**다. 대사를 고칠 땐 이 JSON을 고친다 (기획 담당).

**v1에서 바뀐 것:** 섬·기자·삼박구원회·울림/영력 설정, 박 영감 → 박 씨(30대), 납치 인트로 3컷, 1·2일차 마무리 회의(제물 지목), 이장님 집 대화, 취재 단서 6개, 히든 엔딩, 엔딩 문구 전부. `clues.json`에 `type`·`requires`·`bagcheck` 필드 추가.

## 대사 한 줄의 형식 (세 파일 공통)
```json
{"speaker":"정 씨","portrait":"jeong","text":"국밥 더 줄까요?","type":"line"}
```
| 필드 | 뜻 |
|---|---|
| `speaker` | 이름표에 표시할 이름. 빈 문자열이면 이름표 숨김 |
| `portrait` | `Portrait_{id}` 스프라이트 ID (`player/jeong/choi/park/han/chief`). 주인공 `나`는 `player` → `Portrait_player.png` (대사·속마음 둘 다). `null`이면 초상화 없음 (???·일반 주민·내레이션·안내) |
| `text` | 대사 |
| `type` | `line` 일반 대사 / `thought` 주인공 속마음 (이름 "나", 초상화 없음) / `narration` 상황 묘사 (이름표 없이) / `system` 안내·목표·단서 획득 (금색 글자 추천) |

## 연출 `fx` (선택 필드)
대사 한 줄에 `"fx": ["big","slow"]`처럼 붙어 있으면 그 줄을 보여줄 때 효과를 같이 건다. 없으면 기본(한 글자씩 타이핑, 보통 크기). 대본의 〔연출: …〕 표기와 같은 내용이다.

| 값 | 효과 | 구현 메모 |
|---|---|---|
| `shake` | 글자가 떨린다 | TMP 글자별 위치 1~2px 랜덤 진동 |
| `big` | 글자가 커진다 | TMP 크기 1.5배, 타이핑 없이 한 번에 |
| `small` | 글자가 작아진다 | TMP 크기 0.8배, 회색(K5) |
| `slow` | 타이핑이 느려진다 | 타이핑 속도 절반 |
| `red` | 빨간 글자 | RD 색 |
| `camshake` / `camshake_strong` | 카메라 흔들림 (보통 / 세게) | 0.2초 셰이크 |
| `zoom_player` / `zoom_headline` | 주인공 / 신문 제목으로 줌 | 0.5초, Pixel Perfect 유지 |
| `silence` | 배경음 끊고 잠깐 정적 | BGM 정지 + 0.5초 대기 |
| `vignette` | 화면 가장자리 어둡게 | 의심 연출 효과 재사용 |
| `fadeout` / `fadein` | 암전 / 밝아짐 | 검은 화면 페이드 0.5초 |
| `objection` | "반박!" 표시 | `FX_objection` + `SFX_objection` |
| `awaken` | 깨어남 | 초상화 좌우반전하며 오른쪽으로 이동 (아래 '초상화 위치' 참고) |

**대사 JSON 밖의 이벤트 연출 (코더 B):**
- 박수 의식 시작: `silence` → 이장님 "짝." `big` → 주민들이 고개 돌릴 때 `camshake`(약하게).
- 마지막 박수: 1번째 짝 `big`+`camshake`(약하게), 2번째 `big`+`camshake`, 3번째 짝짝짝짝 `big`+`red`+`shake`+`camshake_strong`.
- 회의 이장님 발언의 첫 문장은 `meeting.json`의 `line_fx` (`"0": ["vignette"]`).

## dialogue.json — 키 → 대사 배열

**시작**
| 키 | 언제 |
|---|---|
| `intro_cut1` → `intro_cut2` → `intro_cut3` | 납치 인트로 정지 화면 3장 (`BG_Intro_room`, `BG_Intro_harbor`, `BG_Intro_boat`) |
| `opening_black` → `opening_wake` → `tutorial_before` | 이어서 순서대로 |
| `tutorial_ritual_hint` | 튜토리얼 의식 시작 직후 (응답 시간 동안 표시) |
| `tutorial_after` → `explore_start` | 튜토리얼 의식 끝난 뒤 (첫 줄이 이장님 "오늘 울림이 좋네요.") |

**탐색**
| 키 | 언제 |
|---|---|
| `{jeong,choi,park,han}_first` / `_again` | 주민에게 처음 말 걸 때 / 두 번째부터 |
| `han_give_shoes` | 한 씨 대화, 단서 2개 이상 & `wet_shoes` 없음 → 대사 후 `wet_shoes` 획득 |
| `jeong_give_diary` | 정 씨 대화, 단서 4개 이상 & `diary` 없음 → 대사 후 `diary` 획득 |
| `choi_well_linger` | 우물가 근처에 5초 이상 머물면 최 씨가 한 번 말함 (선택) |
| `park_altar` | 사당 제단 조사 시 첫 번째에만 (그 뒤 `clue_ritual_order`) |
| `clue_{id}` | 단서 획득 메시지 (설득 5개 + 취재 6개 `clue_press_*`) |
| `phone_locked` / `phone_open` | 휴대폰 보관함 조사: 장부 없을 때 / 장부 있을 때(그 뒤 `clue_press_phone`) |
| `chief_talk[0..2]` | 이장님이 집에 있을 때 들어가면 대화 3번 해야 나감. i번째 대화마다 하루 시간 15초 소모 **(초안)** |
| `chief_away` / `chief_return` | 이장님 부재 시간 시작 / 끝나기 직전 안내 **(초안)** |
| `ritual_chief_after` | 의식이 성공으로 끝났을 때 이장님 입버릇 (선택, 가끔만) |
| `ritual_fail_low` / `_mid` / `_high` | 의식 실패, 의심 50 미만 / 50 이상 / 80 이상. 실패는 의심만 오름 (바로 끌려가지 않음) |
| `ritual_offbeat` | 의식 아닐 때 박수 |

**1·2일차 마무리 회의** (하루 탐색 시간이 끝나면, 단서 개수와 상관없이)
| 키 | 언제 |
|---|---|
| `day_meeting_open` | 종소리 → 대청 입장 |
| `day_review_good` / `day_review_bad` | 오늘의 울림 리뷰. 그날 의식을 한 번도 안 놓쳤으면 good, 한 번이라도 놓쳤으면 bad |
| `bagcheck_intro` → 미니게임 → `bagcheck_pass` / `bagcheck_caught` | 소지품 검사 (2순위). 취재 단서가 없으면 `bagcheck_none`. 규칙은 `meeting.json`의 `bagcheck` |
| `day1_sacrifice` / `day2_sacrifice` | 의심 < 70: 그날의 취업 성공 발표. 일반 주민 1명 지목 → 다음 날 그 주민 빼고 배치 |
| `day_meeting_sacrifice_player` | 의심 ≥ 70: 플레이어 지목 → 바로 `ending_sacrifice` |
| `day_meeting_close` → 삼박 → `day_meeting_close_after` | 이장님 "삼박으로 마치겠습니다" → 박수 3번(의식과 같은 판정, 놓치면 의심 상승) → 마무리 인사 |
| `day2_morning` / `day3_morning` | 다음 날 아침 (빈자리 + 일차 안내) |

**소지품 검사 미니게임 (`meeting.json` → `bagcheck`, 기본값)**
- 화면: 위에 이장님, 가운데 가방 칸(가진 취재 단서), 아래 안주머니.
- 이장님이 짝·짝·짝 박자로 고개를 돌린다. 주민 쪽을 볼 때 안전, 주인공 쪽을 볼 때 위험. 주인공 쪽으로 돌기 직전 손이 멈칫(예고).
- Space를 누르고 있는 동안 취재 단서 1개가 안주머니로 (1개당 1초).
- 이장님이 주인공을 보는 순간 Space를 누르고 있으면 들킴 → 옮기던 단서 압수, 의심 +50.
- 제한 8초. 끝났을 때 가방에 남은 취재 단서는 압수 (의심은 한 번만 +50). 장부는 검사 대상 아님.

**3일차 토론과 마지막 박수**
| 키 | 언제 |
|---|---|
| `meeting_call` | 3일차 하루 끝 (광장) |
| `hall_intro` | Hall 씬 시작. 그 뒤 소지품 검사(2순위) → 토론 |
| `meeting_wrong` | 회의에서 틀린 단서 (의심 +20과 함께) |
| `meeting_ritual` | 라운드 사이 의식 시작 대사 |
| `final_start` | 마지막 박수 시작 |
| `final_wave_shout[i]` | i번째 웨이브(0부터) 시작 때 이장님 외침. 0번은 비어 있음 |
| `final_break[i]` | 게이지가 i+1번째로 깨질 때 고개 돌리는 주민 대사 (정 → 최 → 박) |
| `final_han_clap` | 못 깨운 주민이 따라 쳐서 게이지 회복될 때 (한 씨 기준. 다른 주민이면 이름만 바꿔 쓰기) |
| `final_player_clap` | 플레이어가 Space로 박수 → 게이지 회복 |
| `final_collapse` | 게이지 0 → 탈출 엔딩 직전 |

**엔딩**
| 키 | 언제 |
|---|---|
| `ending_escape` | 탈출 (주민 3명 이상 깨움 + 마지막 박수 버팀) |
| `ending_hidden` | 탈출 + 히든 조건 충족 → `ending_escape` 다음에 이어서 |
| `ending_sacrifice` | 제물 (1·2일차 의심 70 이상 지목 / 마지막 박수 게이지가 다시 차서 지목) |
| `gameover` | 탐색 중 의심 100 |

## meeting.json
- `statements`: 발언 5개, **이 순서대로**. `round` 1(정·최) → `meeting_ritual` → 2(박·한) → `meeting_ritual` → 3(이장님). 회의를 한 번에 몰아서 할지 라운드로 나눌지는 토 19:00 통합 빌드 보고 결정.
- `lines`: 발언 문장 3개. 한 문장씩 넘기며, 각 문장에서 Z(추궁)·X(단서 제시) 가능.
- `contradiction`: 모순 문장의 인덱스(0부터). **정답 단서를 이 문장에서 내밀어야만 반박 성공**. 다른 문장에서 내밀면 오답(의심 +20). 마지막 문장 다음엔 첫 문장으로 돌아가서 다시 들을 수 있게.
- `press`: 문장 인덱스(문자열) → 추궁 대사. 없는 문장은 `press_default`.
- `answer`: 정답 단서 ID. 맞으면 `rebuttal` → `confession` 재생 → `awaken`(주민 ID) 처리.
- 이장님(`chief`)은 `awaken: null`, `then: "final_clap"` → 고백 대사 후 마지막 박수 시작.
- 회의는 단서 개수와 상관없이 열린다: 1·2일차 밤 = 마무리 회의, 3일차 밤 = 토론. 3일차에 단서를 다 못 모았으면 그 단서로 깨우는 주민은 못 깨운다.
- 정답 단서가 없는 발언(기본값): 발언을 한 바퀴 다 들은 뒤 "넘기기"로 다음 발언으로 갈 수 있다. 그 주민은 안 깨어난 채로 남는다. 이장님 발언을 반박 못 하면 고백 대사 없이 바로 `final_start`.
- 탈출 조건: 4명 중 3명 이상 깨움 + 마지막 박수 버팀. 못 깨운 주민은 마지막 박수에서 따라 쳐서 게이지를 채운다 → 2명 이상 못 깨우면 사실상 제물 엔딩.
- `sacrifice_threshold`: 1·2일차 마무리 회의에서 플레이어가 지목되는 의심 값 (기본 70).
- `confession`: 반박 뒤 바로 인정하지 않는다. 부정 → 주인공(`나`)이 한 번 더 찌름 → 흔들림 순서로, 중간에 `나`의 대사가 섞여 있다. 마지막 줄이 `"○○ 씨가 깨어났다"` system 줄.

## 초상화 위치·깨어남 연출 (대사창 공통)
- 신도(아직 안 깨어난 주민, 이장님)는 대사창 **왼쪽**, 주인공(`나`)은 **오른쪽**.
- 회의에서 `"○○ 씨가 깨어났다"` system 줄이 나오는 순간, 그 주민 초상화가 **좌우반전하며 오른쪽으로** 넘어간다.
- 그 뒤로 깨어난 주민이 말할 때는 계속 오른쪽 (마지막 박수 `final_break`, 탈출 엔딩 등).
- 판정: 말하는 사람이 `나`이거나 이미 깨어난 주민이면 오른쪽, 아니면 왼쪽. JSON에 위치 필드는 따로 없음.

## clues.json (배열)
| 필드 | 뜻 |
|---|---|
| `id` | 단서 ID |
| `type` | `persuade` 설득 단서(회의 제시 창에 나옴) / `press` 취재 단서(제시 창에 안 나옴, 소지품 검사 대상) / `both` 둘 다 (장부) |
| `name`, `desc`, `icon` | 인벤토리·제시 창 표시 |
| `where` | 획득 위치 메모 |
| `condition` | 대화 단서 조건(`clues>=2` 등), `chief_away` = 이장님 부재 시간에만 |
| `requires` | 먼저 갖고 있어야 하는 단서 ID (휴대폰 → `ledger`) |
| `bagcheck` | 소지품 검사에서 들킬 수 있는지 |
| `get_dialogue` | 획득 메시지 키. 휴대폰은 `locked_dialogue`·`open_dialogue` 추가 |

**히든 엔딩:** 탈출 시점에 `type`이 `press` 또는 `both`인 단서를 **4개 이상**(후보 7개) 갖고 있으면 `ending_escape` 뒤에 `ending_hidden`.
