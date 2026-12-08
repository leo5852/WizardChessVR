# 플레이어 체험 (개발 1)

기물 탑승, 룸 스케일 보드, 본인 이동(걷기), 무기, 캡처 동작, 햅틱.
기준 기획서: #2 규칙 확정서, #3 본인 이동 모드와 지휘 모드, #4 UI 화면·스타일 가이드, #5 탑승·시점 전환·무기·캡처 동작, #6 입력 매핑, #10 편안함·성능.
진행 상황은 `Docs/Dev1-Progress.md`.

BoardView·GameFlow·ChessScene은 수정하지 않는다. 모두 `Assets/Scripts/Player/`, `Assets/Scripts/DevTools/`와 개인 테스트 씬 안에서 동작한다.

## 테스트 씬
메뉴 **WizardChess > 개발1: 탑승 테스트 씬 만들기**
- `ChessScene`을 `Assets/Scenes/Test/Test_Boarding.unity`로 복사하고(이미 있으면 그대로) `PlayerExperience` 오브젝트에 아래 컴포넌트를 붙여 연결한다.
- 블링크·바닥 표시용 머티리얼 `Assets/Resources/WizardChess/PlayerFade.mat`을 만든다.
- 여러 번 눌러도 된다. 빠진 컴포넌트와 비어 있는 연결만 채운다. **스크립트가 바뀌면 한 번 다시 누를 것.**

## Quest Link로 테스트할 때
메뉴 **WizardChess > 헤드셋(Quest Link)으로 테스트**를 체크한다. 팀 설정은 Play마다 XR Interaction Simulator를 자동으로 만드는데,
시뮬레이터가 실제 헤드셋을 덮어써서 고개를 돌려도 화면이 따라오지 않는다. 체크하면 Play 동안만 시뮬레이터를 만들지 않는다(설정 파일은 그대로, 선택은 내 컴퓨터에만 저장).
키보드·마우스로 테스트할 때는 체크를 해제한다.

## 한 판의 흐름 (지금 구현)
1. 대국 시작(`GameFlow.OnGameStarted`) → 보드를 플레이 영역 가운데 바닥에 깐다. 칸 = 영역 짧은 변 ÷ 8 (에디터는 2m×2m로 보고 25cm).
2. 내 진영 킹·퀸·룩·비숍·나이트 칸이 옅은 파란색 → 포인터를 올리면 진한 파란색 + "퀸 d1" → 트리거로 클릭 → 블링크로 탑승.
3. 내 턴: 갈 수 있는 칸 회색 점, 잡을 수 있는 칸 회색 링, 서 있는 칸 검은 테두리, 내 기물 칸 파란색(걸어가 있으면 "내 자리").
4. 원하는 칸에 서서 **A**: 갈 수 있으면 수 확정, 아니면 "갈 수 없는 칸" + 짧게 두 번 진동.
5. 갈 수 있는 칸이 플레이 영역 밖이면 "보드 맞추기" → 방 가운데 노란 고리까지 걸어가면 깜빡이며 보드를 영역 안으로 다시 맞춤.
6. 잡기 (기획 #5):
   - **걸어서 잡기**: 그 칸에서 A → 바로 "창을 앞으로 곧게 찌르세요" 같은 안내 + 바닥 궤적 화살표 → 휘두르면 강한 진동 + 돌 조각으로 부서짐.
   - **지휘로 잡기**(폰 제외): 그 기물로 갈아타며 잡힐 기물 정면 0.7m로 블링크 → 휘두르기 → 도착 칸으로 블링크. 이후 그 기물에 탄 채로 계속(교체 횟수 안 셈).
   - **폰으로 잡기·상대가 잡기**: 자동 공격. 내 폰 공격은 A로 건너뛴다.
   - 실패·시간 제한 없음. 약하게 휘두르면 기물만 흔들리고, 5초가 지나면 화살표가 밝아지고 안내가 다시 뜬다.
7. 상대가 내 탑승 기물을 잡으면 강한 진동 → 0.5초 페이드 → "탑승한 기물을 잃었습니다" → 탈 기물 다시 고르기(킹뿐이면 자동). 고를 때까지 내 턴이 시작되지 않음.

## 조작 (Quest / 에디터)
| 동작 | Quest | 에디터 |
|---|---|---|
| 탈 기물 고르기 | 포인터 + 오른손 트리거 | 시뮬레이터 레이 |
| 수 확정 (서 있는 칸) | 오른손 **A** | **F5** |
| 탑승 교체 | 지휘 패널 길게 누르기 (개발 2 연결 예정) | 개발자 도구 창 "고르기/교체" |
| 잡기 동작 | 무기 휘두르기 (룩: **왼손 그립**으로 시위 당겼다 놓기) | **F4** 즉시 성공, **F6** 누르고 있다 떼기 = 시위 |
| 폰 공격 건너뛰기 | 오른손 **A** | **F5** |

스틱 이동·회전·텔레포트·중력·몸 충돌체는 대국 중 모두 꺼진다(기획 #6·#10).

## 스크립트
| 파일 | 역할 |
|---|---|
| `PlayerBoarding` | 탑승 상태의 중심. 대국 시작 시 보드 배치 + 탑승 기물 선택, 블링크(어둡게 0.15 → 0.1 → 밝게 0.15초, 보드를 옮겨 새 칸을 발밑에, 방향 유지), 턴당 1회 교체 `TrySwap`, 잃었을 때 페이드 → 갈아타기 선택, 보드 맞추기, 이동 기능 끄기, 무기 쥐기. `IMovePresenter`로 내 기물 이동(캐슬링 룩 포함)을 따라감 |
| `RoomBoardPlacer` | 플레이 영역 읽기(`PlayArea`), 보드 크기·방향·위치 맞추기, `MoveSquareUnder`(블링크), `Recenter`(보드 맞추기), 방 가운데 표시 |
| `PlayArea` | Quest 경계(XRInputSubsystem 경계 점) → 월드 사각형. 못 읽으면 대체 크기 |
| `FloorMarkers` | 바닥 칸 표시(파란 칸·옅은 파란·회색 점·링·검은 테두리·노란·빨간) + 칸 위 글자. 보드의 자식이라 블링크 때 같이 움직임 |
| `MarkerMeshes` | 바닥 표시용 평면 메시와 반투명 머티리얼 |
| `BoardingInput` | 탈 기물 고르기 입력: 후보 포인터 올림(진한 파란색, 이름, 약한 진동), 클릭 → `TryBoard` |
| `WalkMoveInput` | 본인 이동: 점·링·테두리·내 자리 표시, A 확인 판정·피드백, 보드 밖 안내 |
| `NearPieceFader` | 가까운 기물 숨기기(기획은 "흐리게", 반투명 머티리얼 전까지 숨김) |
| `PlayerHint` | 임시 안내 바: 정면 1.5m, 15° 아래, 느리게 따라오기(30° 넘게 1초 → 0.5초에 미끄러짐). HUD 담당 안내 바로 교체 예정 |
| `ScreenFader` | 블링크용 화면 가림 |
| `PlayerHaptics` | 진동 약·중·강 세 단계, `Error()` = 짧게 두 번 |
| `CaptureCinematic` | 잡기 연출(`IMovePresenter`). 걸어서·지휘·자동 공격 세 갈래, 잡힐 기물 대역 세우기, 지휘 잡기 이중 블링크 |
| `SwingGestureDetector` | 기물별 동작 판정(`GestureFor`, 매 프레임 `Evaluate` → None/Weak/Success). 손 속도는 XR Origin 기준 |
| `CaptureGuide` | 궤적 화살표(룩은 과녁 고리), 깜빡임, 5초 뒤 강조 |
| `ShatterEffect` | 돌 조각 부서짐(기물별 모양: 빛기둥·두 동강·뒤로 무너짐·쓸려감·날아감). 조각은 플레이어 쪽으로 날아오지 않음 |
| `WeaponFactory`, `PieceWeaponSet` | 무기 만들기. 프리팹이 없으면 기획 길이대로 도형 임시 무기. 프리팹 규칙: 손잡이가 원점, 앞이 +Z, 자식 `Tip`(포인터·빛줄기 시작), 활은 `BowTop`·`BowBottom` |
| `WeaponPointer` | 오른손 원거리 레이 시작점을 무기 끝으로, 캡처 중 끄기 |
| `BowString` | 룩 활 시위(왼손 따라 당겨짐), 빛줄기 |
| `BoardGeometry` | 칸 좌표 ↔ 월드·로컬 위치, 칸의 기물 오브젝트 찾기 |

## 사운드 (기획 #9)
사운드 시스템은 개발 2의 `Assets/Scripts/Audio/`(`Sound`, `SoundIds`, `SoundLibrary`, `GameSounds`, `SkyVoice`)를 쓴다.
소리 파일은 `Resources/WizardChess/SoundLibrary`에서 ID별로 연결되고, 파일 자체는 서브모듈 `Assets/_Licensed`에 있다.

개발 1 쪽에서 내는 소리:

| 소리 | 어디서 |
|---|---|
| FX-01-IN / FX-01-OUT 블링크 | `PlayerBoarding` (어두워질 때 / 밝아질 때) |
| FX-02 휘두르기 | `CaptureCinematic` (성공, 자동 공격) |
| FX-03 깨짐 | `ShatterEffect.Spawn`, 탑승 기물 잃음 |
| FX-04 시위 당기기, FX-05 쏘기 | `CaptureCinematic`, `BowString.FireBeam` |
| FX-06 걷기 | `PlayerFootsteps` |
| CH-10 불가 | `WalkMoveInput`, 폰 탑승 시도 |
| CH-01 이동, CH-02 착지, CH-04 캐슬링, CH-05 프로모션, AI-01 생각 | `Audio/BoardSounds` (씬에 GameFlow가 있으면 자동 생성) |

## 다른 팀원이 쓸 함수 (`PlayerBoarding`)

- `CaptureCinematic.IsPlaying` (static): 캡처 연출 중이면 true. 기획 #6 "캡처 중에는 A·B·Y 무시" → 지휘 패널의 Y(열기)·B(뒤로)는 이 값이 true면 무시.
- `IsBoardedSquare(x, y)`: 지휘 패널에서 내 탑승 기물을 지정했을 때 "직접 이동하세요" 판정용
- `WhyCannotSwap(x, y)` / `TrySwap(x, y)`: 패널 길게 누르기. 이유 문자열은 그대로 안내 바에 띄우면 됨("이번 턴에는 이미 갈아탔습니다" 등)
- `SwapUsedThisTurn`, 이벤트 `SwapAvailabilityChanged(bool)`: 손목 표시의 교체 아이콘 회색 처리
- 이벤트 `Boarded(x, y)`, `BoardedPieceLost`, `SelectionStarted(reason)`, `SelectionEnded`: 손목 표시 탑승 아이콘, 지휘 패널 닫기 등
- 탈 기물 고르는 동안 `BoardInputAdapter`는 잠시 꺼진다(끝나면 다시 켬)

## 기물 크기
보드 오브젝트를 균일하게 키워서 칸을 맞추므로 기물도 같은 비율로 커진다. 크기는 BoardView의 **King Height In Squares**(칸 대비 킹 높이, 기본 1.6 → 칸 25cm면 킹 40cm)로 조절한다. 기획 #5 "기물이 나와 비슷하거나 더 커 보인다"의 실제 수치는 기획자 확인 필요.

## 개발자 도구 (체스판 편집)
메뉴 **WizardChess > 개발자 도구 (체스판 편집)**. 씬에 `DevBoardTools`가 있어야 한다(테스트 씬 메뉴가 붙여 줌).
- **Play 전**: 프리셋을 고르거나 판을 직접 그려서 "이 배치로 게임 시작" → 씬에 저장(Ctrl+S).
- **Play 중**: "지금 판에 적용"(= `GameFlow.StartNewGame`, 진영 유지), "현재 게임 판 가져오기", 합법수 버튼으로 내 수 바로 두기.
- **탑승**: 칸 입력 후 "고르기/교체"(고르는 중이면 그 칸 선택, 아니면 탑승 교체 규칙대로), "강제 탑승"(규칙 무시).
- **AI 수 직접 고르기**: 켜면 AI 차례에 멈추고 창에 AI의 합법수가 버튼으로 나온다. "AI에게 맡기기"로 원래 AI에 넘김.
- 단축키(Play 중): **F11** 시작 배치로 리셋, **F10** AI 수동 모드 켜기/끄기.
- AI 수동 모드만 GameFlow의 `ai` 칸을 리플렉션으로 바꿔 끼운다. 개발 전용이며 릴리스 빌드에서는 꺼진다.
