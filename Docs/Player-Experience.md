# 플레이어 체험 (개발 1, feature/player)

기물 탑승, 1인칭 스케일 전환, 걷기 이동, 무기, 처치 동작, 햅틱.
BoardView·GameFlow·ChessScene은 수정하지 않는다. 모두 `Assets/Scripts/Player/`와 개인 테스트 씬 안에서 동작한다.

## 테스트 씬
메뉴 **WizardChess > 개발1: 탑승 테스트 씬 만들기**
- `ChessScene`을 `Assets/Scenes/Test/Test_Boarding.unity`로 복사하고 `PlayerExperience` 오브젝트에 아래 컴포넌트를 붙여 연결한다.
- 블링크용 머티리얼 `Assets/Resources/WizardChess/PlayerFade.mat`을 만든다.
- 여러 번 눌러도 된다. 이미 있으면 빠진 것만 채운다.

## 조작 (Quest 오른손 / 에디터 키보드)
| 동작 | 버튼 |
|---|---|
| 탑승 | 레이저로 내 기물(폰 제외) 선택 → **A** (F5) |
| 기물 교체 | 탑승 중 다른 내 기물을 레이저로 선택 → **A** |
| 걷기 이동 | 실제로 걸어서 초록 칸 위에 서기 → 노란 표시 → **A** |
| 먼 칸 이동 | 레이저로 초록 칸 선택 (BoardInputAdapter 그대로) |
| 처치 | 캡처 수를 두면 안내대로 무기 휘두르기 (8초 지나면 자동 처치) |
| 하차 | **B** (F6) |

## 스크립트
| 파일 | 역할 |
|---|---|
| `PlayerBoarding` | 탑승/하차/교체. XR Origin을 `칸 크기 / 1m`배로 축소(칸 0.1m → 0.1배, 실제 1m = 한 칸), 상대 진영 바라보기, 머리를 칸 중앙에, 이동 기능 끄기, near clip·레이저 굵기 보정, 내 기물 숨기기, 무기 쥐기. `IMovePresenter`로 내 기물 이동을 따라가고, 잡히면 하차 |
| `BoardGeometry` | 칸 좌표 ↔ 월드 위치, 칸의 기물 오브젝트 찾기. BoardView가 만든 `Square_xx` 오브젝트를 읽어서 계산 |
| `ScreenFader` | 블링크(화면 어둡게/밝게). 카메라에 자동으로 붙음 |
| `WalkMoveInput` | 머리가 있는 칸이 합법 목적지면 표시하고 A로 `GameFlow.TrySubmitPlayerMove` |
| `BoardingInput` | A 탑승·교체, B 하차. 선택은 `BoardInputAdapter.OnSelectionChanged` 사용 |
| `SwingGestureDetector` | 오른손 속도를 XR Origin 기준(실제 m/s)으로 재서 찌르기/내려치기/베기/휘두르기 판정 |
| `CaptureCinematic` | 캡처 연출(`IMovePresenter`). 내가 탄 기물의 캡처는 처치 동작 대기, 나머지(폰·AI·지휘)는 자동 공격 |
| `PlayerHint` | 시야 아래 안내 문구 (월드 공간 TMP) |
| `PlayerHaptics` | 컨트롤러 진동 |
| `PieceWeaponSet` | 기물별 무기 프리팹 칸 (비우면 도형 무기) |

## 기물별 처치 동작
나이트 창 = 앞으로 찌르기 · 룩 망치 = 내려치기 · 퀸/킹 검 = 옆으로 베기 · 비숍 지팡이 = 아무 방향. 기준 속도 1.6 m/s (`SwingGestureDetector.speedThreshold`).

## 무기 모델을 넣을 때
`PlayerBoarding > Weapons`에 프리팹을 넣는다. 실제 크기(m)로 만들고, 손잡이를 원점에, 날 끝을 +Z로. 콜라이더·Rigidbody·Grab Interactable은 자동으로 제거된다.

## 개발자 도구 (체스판 편집)
메뉴 **WizardChess > 개발자 도구 (체스판 편집)**. 씬에 `DevBoardTools`가 있어야 한다(테스트 씬 메뉴가 붙여 줌, 없으면 창의 버튼으로 추가).
- **Play 전**: 프리셋을 고르거나 판을 직접 그려서 "이 배치로 게임 시작" → 씬에 저장(Ctrl+S).
- **Play 중**: "지금 판에 적용"으로 판 통째로 교체, "현재 게임 판 가져오기", 합법수 버튼으로 내 수 바로 두기, 칸 입력으로 탑승/하차.
- **AI 수 직접 고르기**: 켜면 AI 차례에 멈추고 창에 AI의 합법수가 버튼으로 나온다. "AI에게 맡기기"로 원래 AI에 넘김.
- 단축키(Play 중): **F9** 시작 배치로 리셋, **F10** AI 수동 모드 켜기/끄기.
- 프리셋: 표준 시작, 처치 연습(기물 5종 모두 바로 캡처 가능), 내 기물이 잡힘, 걷기 이동(킹), 체크메이트 한 수 전, 승진 직전, 캐슬링, 앙파상.
- GameFlow·BoardView에 판을 바꾸는 공개 함수가 없어 리플렉션으로 내부 값을 바꾼다. 개발 전용이며 릴리스 빌드에서는 꺼진다. GameFlow에 공식 함수가 생기면 `DevBoardTools.Restart`만 교체하면 된다.

## BoardView 관련 메모 (개발 2와 공유)
- 연출은 동시에 시작되고 BoardView는 이동 0.4초 뒤 잡힌 기물을 지운다. `CaptureCinematic`은 시작할 때 잡힌 기물을 끄고 똑같은 대역을 세워 연출하므로 BoardView 수정이 필요 없다.
- BoardView에 `SquareSize`, `GetSquareWorldPosition`, `TryWorldToSquare`, `GetPieceObject`가 공개되면 `BoardGeometry` 안쪽만 그 함수로 바꾸면 된다.

## 알려진 제한
- 일반 방에서 실제로 걸을 수 있는 건 1~2칸. 방 중앙에서 1m 넘게 벗어나면 레이저 이동을 안내한다.
- 탑승하지 않은 상태의 A 버튼은 스타터 리그의 점프와 겹칠 수 있다(탑승 중에는 이동 기능을 꺼서 겹치지 않음).
