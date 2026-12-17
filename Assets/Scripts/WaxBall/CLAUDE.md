# Assets/Scripts/WaxBall/CLAUDE.md

Unity / AR 구현 세부 안내서다. 팀 전체 개요, 상태 흐름, 이벤트 사용법, 역할 분담, Git 규칙은 레포 루트 `CLAUDE.md`를 먼저 본다.
이 폴더의 코드는 **장비 SDK(WEART, SenseGlove)에 직접 의존하지 않는다.** 장비 의존 코드는 `Assets/Scripts/Haptics/` 어댑터로 분리한다.

---

## 1. 이 폴더와 관련 파일

| 파일 | 역할 |
|---|---|
| `WaxBall/WaxBallTuning.cs` | **튜닝 값 설정 파일**(ScriptableObject). 상태 임계값, 파손 범위·속도, 섞임, 쪼개짐, Crunch 기준, 깨지는 시간을 한곳에 모음. 값은 `Assets/Settings/WaxBallTuning.asset` |
| `Assets/Editor/WaxBallTuningTools.cs` | 메뉴 `WaxBall > Apply Tuning To Open Scene`: 설정 파일을 만들고 열린 씬의 컴포넌트에 연결 |
| `WaxBall/WaxBallStateMachine.cs` | 상태 판정의 유일한 장소(공 전체 기준). `SetGrip()`, `SetFingerPressure()`, `ResetBall()`, `StateChanged`, `Crunched(finger, strength)`, `Grip`, `MixProgress` |
| `WaxBall/WaxFinger.cs` | `enum WaxFinger { Thumb, Index, Middle }` (WEART TouchDIVER G1이 지원하는 세 손가락) |
| `WaxBall/WaxBallContacts.cs` | 손가락 접촉점 입력 API(세 손가락, 위치 + 세기). 장비 의존 없음. 전체 grip 합치기(최댓값/평균) |
| `../Interaction/QuestControllerInput.cs` | Quest 컨트롤러 입력 어댑터(오른손 트리거 0~1 → `SetGrip`, A 버튼 → 리셋) |
| `../Interaction/QuestHandFingertips.cs`, `IFingertipSource.cs` | Quest 맨손 핸드트래킹에서 엄지·검지·중지 끝 위치와 손가락별 신뢰도를 읽는 어댑터와, 손가락 끝 위치를 주는 입력의 공통 모양(`IFingertipSource`, 나중에 장갑 tracking도 같은 모양으로 구현). 읽기만 하고 `SetContact`는 아직 부르지 않는다 |
| `../Interaction/FingertipFilter.cs`, `FilteredFingertips.cs` | 손가락 끝 위치 필터. One Euro 필터로 떨림을 누르고, 속도가 비정상이거나 다른 손가락과 겹친 값(가려진 손가락을 잘못 추정한 경우)을 걸러 직전 위치를 유지한다. 원본 입력 위에 얹는 `IFingertipSource`라서 장갑 tracking에도 그대로 쓴다 |
| `../Interaction/FingertipRecorder.cs` | 손가락 끝 원본·필터 위치를 CSV로 기록하는 테스트 도구. 오른손 컨트롤러 B 버튼으로 시작하고 정해진 동작 순서를 화면 안내대로 진행한다 |
| `../Interaction/FakeFingertipSource.cs` | 에디터 시험용 가짜 손(`IFingertipSource`). 진짜 핸드트래킹과 같은 경로로 들어간다. 떨림, 튀는 값, 엄지가 검지 자리에 찍히는 가려짐을 섞는 옵션이 있다 |
| `../Interaction/BallCenterEstimator.cs`, `BallCenterMath.cs` | 손가락 끝 세 점(또는 두 점)으로 공 중심을 구하고 Follow Hand / Fixed 모드로 가상 공을 옮긴다. 계산은 `BallCenterMath`(순수 함수) |
| `../Interaction/HandPinchGesture.cs`, `PinchHold.cs`, `PinchProgressRing.cs` | 공을 쥐는 손(Ball Hand)의 반대 손 엄지-검지 핀치 길게(기본 1초) = 리셋, 엄지-중지 핀치 길게 = 캘리브레이션 시작. 진행 원이 채워진다. 에디터에서는 P 키(리셋), O 키(캘리브레이션) |
| `../Interaction/HandContactAdapter.cs`, `FingertipPressure.cs` | 필터를 거친 손가락 끝과 공 중심으로 누르는 세기를 만들고 `WaxBallContacts.SetContact`로 넣는 어댑터와 세기 보정 파이프라인. 세기의 출처는 Inspector의 Pressure Source로 고른다(손가락별 굽힘값 / 손끝 침투 깊이). 캘리브레이션 포함 |
| `../Interaction/IFingerCurlSource.cs`, `QuestFingerCurl.cs` | 손가락별 굽힘값(0 = 편 손, 1 = 주먹) 입력 인터페이스와 Quest 손 관절 굽힘 구현. 장갑(WEART) 입력은 같은 인터페이스를 구현해서 갈아끼운다 |
| `../Interaction/FaceHeadset.cs` | 월드 공간 UI(디버그 텍스트)가 헤드셋을 향하게 함 |
| `Assets/Editor/WaxBallQuestSceneBuilder.cs` | 메뉴 `WaxBall > Create Quest WaxBall Scene`으로 Quest용 씬(`Dev_WaxBallQuest`)을 만듦 |
| `../Interaction/FakeFingerContacts.cs` | 에디터 테스트용 가짜 손가락 3개(Scene 뷰에서 드래그, 세기는 Slider grip). 기본 배치는 세 손가락으로 집는 모양(엄지가 검지·중지 반대편) |
| `WaxBall/WaxBallDamage.cs` | 손가락이 누른 자리(최대 16개)로 도달 반경을 키우고, 판별 깨짐·섞임을 계산해 판 표에 적는 파손 모델. 렌더링은 하지 않음. 균열을 붙일 손가락 선택 |
| `WaxBall/WaxBallCellMap.cs` | 큰 판(Voronoi 셀)을 CPU에서 셰이더와 똑같이 계산하는 판 표. 정수 해시, 판 번호, 판별 면적 비율, 판 상태 텍스처 |
| `WaxBall/WaxBallShellVisual.cs` | 상태와 grip을 읽어 셰이더 값(균열·파열·섞임)과 찌그러짐을 갱신. 균열 모양을 리셋마다 무작위로 뽑음 |
| `WaxBall/WaxBallTempVisual.cs` | 초기 임시 시각 효과(상태별 색). 지금 빌더는 쓰지 않는다 |
| `../Interaction/SliderGripInput.cs` | 에디터 테스트용 입력 어댑터(Slider → `SetGrip`, R 키/버튼 → 리셋) |
| `../Interaction/WaxBallStateDebugText.cs` | 상태, grip, 섞임 진행도, Crunch 횟수·세기를 화면에 표시 |
| `Assets/Editor/WaxBallDevSceneBuilder.cs` | 메뉴 `WaxBall > Create Dev Test Objects`로 테스트 오브젝트 구성 |
| `Assets/Shaders/WaxBall/WaxShell.shader` | 왁뿌볼 껍질 셰이더(URP) |
| `Assets/Materials/WaxShell.mat` | 껍질 머티리얼 |

시각·햅틱·소리 모듈은 **이벤트를 구독만 한다.** 상태 판정 로직은 `WaxBallStateMachine`에만 둔다.
연속값(찌그러짐 정도, 섞임 진행도)은 이벤트가 아니라 `Grip`, `MixProgress`를 매 프레임 읽는다.

---

## 2. 상태 머신 구현 세부

- 임계값(`pressThreshold`, `crackThreshold`, `breakThreshold`, `kneadAmountToMix` 등)은 하드코딩하지 않고 **튜닝 설정 파일**(아래 "튜닝 값 규칙")에 둔다. 값은 Interaction 담당이 정한다.
- `SetGrip()`은 grip을 0~1로 clamp하고, 한 번에 큰 값이 들어와도 **중간 상태 이벤트를 빠뜨리지 않도록 한 단계씩** 진행한다.
- Broken 이후에는 grip 변화량을 `KneadAccumulated`에 누적하고, 접촉점이 없는 씬의 `MixProgress = KneadAccumulated / kneadAmountToMix`(0~1)이다. 접촉점 씬은 깨진 면적과 흔적별 평균 섞임으로 판정한다(`mixAreaThreshold`, `mixAverageThreshold`, 3장).
- **Crunched(WaxFinger finger, float strength)**: Broken 상태에서 **손가락별로** 세기(`SetFingerPressure`) 변화량이 `crunchGripStep`(기본 0.5, 한 번 쥐었다 펴면 손가락마다 3~5번)만큼 쌓일 때마다 그 손가락에 한 번 발생한다. WEART로 해당 손가락에만 진동을 주는 용도다.
  - 세기는 그 손가락의 세기 변화 속도로 정한다. `crunchFullSpeed`(기본 2/초) 이상이면 1, 가장 느리면 `crunchMinStrength`(기본 0.2).
  - C# `event Action<WaxFinger, float> Crunched`, Inspector `UnityEvent<WaxFinger, float> onCrunched`.
  - Broken에 막 진입한 순간의 변화는 세지 않는다. Mixed에서는 발생하지 않는다. `SetGrip`만으로는 발생하지 않는다.
  - 상태(`StateChanged`)와 `MixProgress`는 여전히 공 전체 grip(`SetGrip`) 기준이다.
- `ResetBall()`은 grip, 섞임 누적값, Crunched 누적값을 0으로 돌리고 `Idle`로 바꾼다. 어느 상태에서든, 횟수 제한 없이 호출할 수 있다.
- 런타임에 생성한 오브젝트가 생기면 리셋 시 반드시 정리한다(무한 반복해도 메모리가 누적되지 않게). 현재는 런타임 생성 오브젝트가 없다.
- 이 폴더의 코드는 `WaxBall` 네임스페이스를 쓴다.

---

### 튜닝 값 규칙 (`WaxBallTuning.asset`)

- 튜닝 값(상태 임계값, 파손 반경·속도, 섞임, 쪼개짐, Crunch 기준, 깨지는 시간, 찌그러짐 등)은 **`Assets/Settings/WaxBallTuning.asset` 한 파일**에만 있다. `WaxBallStateMachine`, `WaxBallDamage`, `WaxBallShellVisual`은 이 파일을 `Tuning` 칸으로 참조하고, dev 씬과 Quest 씬이 같은 파일을 쓴다.
- **앞으로 값을 바꿀 때는 이 파일만 고친다**(Project 창에서 파일을 눌러 Inspector에서 수정). 컴포넌트나 씬에는 튜닝 값이 저장되지 않으므로 씬마다 값이 어긋나거나, Reload 후 옛날 값으로 Play되는 일이 없다.
- 새 튜닝 값을 만들 때는 컴포넌트에 `[SerializeField]`로 두지 말고 `WaxBallTuning`에 필드를 추가하고(`Tooltip`, `Range` 포함), 컴포넌트에서는 `Tuning.필드`로 읽는다. 기본값은 필드 초기값이다.
- `Tuning` 칸이 비어 있으면 코드 기본값(`WaxBallTuning.Default`)을 쓴다. 씬에 연결하려면 씬을 열고 메뉴 `WaxBall > Apply Tuning To Open Scene`을 한 번 실행한 뒤 저장한다(두 씬 빌더도 자동으로 연결한다).
- 씬마다 다를 수밖에 없는 값(균열 시작 방향 `randomStartForward` 등 공 위치·방향에 묶인 것, 접촉 합치기 방식 `WaxBallContacts`)은 컴포넌트에 남긴다.

---

## 3. 시각 효과 설계 (`docs/references/README.md` 기준)

**구조: 얇고 말랑한 투명 고무 케이스(공기 없이 꽉 참, `docs/references/casing.png` 참고) > 색깔 있는 왁스 껍질(납작한 판) > 흰 점토.** 파편·파티클은 케이스 안에 갇혀서 **밖으로 튀지 않으므로 파편 오브젝트나 파티클 효과는 만들지 않는다.** 모든 표현은 `WaxShell` 셰이더와 `WaxBallShellVisual`로 한다.

**투명 고무 케이스 표현(모든 단계)**: 실제 케이스는 참고 이미지의 반질반질한 광택을 만들지만, **가상 공에서는 광택(하이라이트)을 쓰지 않는다.** 창 모양·광원 하이라이트와 표면 물결을 넣어 봤더니 흰 덩어리처럼 보여 부자연스러웠다. 케이스는 가장자리로만 표현한다.
- 가장자리 프레넬과 실루엣 가장자리의 밝고 투명한 테두리(idle 이미지 참고). 속성: `Fresnel Power`, `Fresnel Strength`, `Casing Edge`(0으로 하면 케이스 표현이 모두 사라짐)
- 하이라이트, 물결, 환경 반사는 만들지 않는다. 다시 넣으려면 먼저 사용자와 상의한다.
- 투명 메시를 한 겹 더 씌우지 않고 셰이더 안에서 처리한다. 반투명 오버드로로 Quest의 픽셀 채움 부담이 커지고, 패스스루 위 반투명 정렬 문제가 생기며, 안쪽과 같은 정점 변형을 중복해서 따라가야 하기 때문이다. 대신 실제 투명이 아니라 프레넬로 만든 테두리라 케이스 너머로 배경이 비치지는 않는다.

| 상태 | 모습 |
|---|---|
| Idle / Pressed | 매끈한 단색 공 + 가장자리의 투명한 테두리. 광택 없음. 균열 없음 |
| Cracked | 판은 거의 그대로. 삐뚤빼뚤한 균열 두 줄을 따라 흰 점토가 불룩하게 비집고 나옴. grip이 커질수록 균열이 길어지고 틈이 조금 넓어짐 |
| Broken | 큰 판 몇 개로 갈라지고 틈은 흰 점토. grip과 주무르기에 따라 큰 판 안에 작은 판 경계가 하나씩 생겨 더 잘게 쪼개짐. grip에 따라 손가락 쪽이 둥글게 들어감(실루엣은 매끈한 구) |
| Mixed | 흰색이 표면 대부분을 덮고 작은 초록 판 조각만 군데군데 박힘. `MixProgress`가 늘수록 판이 제각각 줄어들어 사라지고(mixed), 끝(mixed-02)에는 표면의 약 20%에 작고 납작한 초록 조각이 군데군데 남음. 점토는 깨끗한 흰색이고 고무에 눌려 **매끈하다**(주름 없음) |

공통 규칙
- 판은 매끈하고 반짝인다. **판마다 밝기를 다르게 하지 않는다.** 검은 균열선은 쓰지 않는다(틈은 흰 점토 색).
- 판 가장자리에는 밝은 테두리를 둬서 두께감을 준다. 테두리와 틈의 경계는 번지지 않고 또렷하게 끊기고(1px 안티에일리어싱만) 폭은 얇게(`Rim Width` 0.012) 둔다. 부드럽게 줄어들면 흰 선이 빛나 보인다.
- 균열과 틈 선은 화면에서 **1px 아래로 가늘어지지 않게** 보정한다(`Min Pixel Width`).
- **광택(하이라이트)과 환경 반사는 쓰지 않는다.** AR에서는 배경이 실제 방이고, 스카이박스 반사는 공 가운데에 지평선 띠를 만들었다.
- 점토는 **매끈하게** 그린다(부드러운 반구 음영과 틈 안쪽 그늘이 있고, 가장 어두운 곳도 연한 청백색 `Clay Shade`). 주름 노이즈는 쓰지 않고, 점토는 광원 색과 무관한 반구 음영을 쓴다(광원 색을 곱하지 않는다). 기본 방향성 조명이 따뜻한 크림색이라 광원 색을 곱하면 점토가 누렇게 보이기 때문이다. 판은 일반 방향성 음영을 쓴다.
- **실루엣 노이즈와 표면 요철(법선 흔들림)은 쓰지 않는다.** 고무 케이스가 감싸고 있어 실제로는 매끈한 구에 가깝고, 손에 든 스펀지 공도 둥글기 때문이다. 틈 가장자리 음영(`Clay Bulge`)도 기본 0.1로 작게 둔다. 형태 변화는 grip에 따라 손가락 쪽이 둥글게 들어가는 것(`dentStrength` 기본 0.5, 최대 grip일 때. 오목은 손가락 쪽 약 57도 안쪽, 깊이는 반지름의 약 4%)과 아주 작은 찌그러짐(`maxSquash` 0.04, `brokenSquash` 0.08)뿐이다. 실제 영상에서도 공이 위아래로 납작해지지 않는다.
- 껍질 색(`Shell Color`, 기본 청사과 초록)과 점토 색(`Clay Color`, 기본 흰색)은 머티리얼 Inspector에서 바꿀 수 있다.
- Quest 성능을 위해 단일 Forward 패스, 절차적 계산으로 그린다. 텍스처는 판별 상태를 담은 512칸짜리 작은 표(`_CellTex`) 하나뿐이고, 픽셀마다 Voronoi를 두 번 계산한다. Quest에서 성능을 확인해야 한다.

### 파손 범위: 누른 자리만 깨진다 (`WaxBallDamage`)

실제로는 손가락으로 누른 부분의 왁스만 깨진다. 접촉점(`WaxBallContacts`)을 쓰는 씬에서는 다음과 같이 동작한다.

- **자리(spot)**: 상태가 Cracked 이상일 때, `damagePressureThreshold`(기본 0.3) 이상으로 누르는 손가락 아래에 자리가 생긴다. 자리는 공 로컬 방향 하나와 파손 정도(0~1, 도달 반경)를 가진다. 자리는 **반경을 키우는 데만** 쓰고 깨진 결과는 판에 남는다. 16개까지 기억하고, 넘치면 손가락이 붙어 있지 않은 자리 중 가장 오래 안 쓴 자리를 잊는다(판은 이미 깨져 있어 화면과 면적은 그대로이고 반경 성장만 다시 시작한다).
- **범위가 커지는 조건**: 세게 누르면(초당 `pressureDamageRate`) 파손 정도가 늘고, 주무르면(세기 변화량 × `kneadDamageGain`) 더 늘어난다. 반경은 `minRadiusDegrees`(20도)에서 `maxRadiusDegrees`(55도)까지 커지고 줄지 않는다.
- **손가락을 떼도 깨진 판은 남는다.** 리셋(Idle)에서만 모두 지운다. 손가락이 자리에서 `rebindAngleDegrees`(25도) 안이면 같은 자리를 키우고, 벗어나면 새 자리를 만든다.
- **번지기(아주 약하게)**: 같은 자리를 주무르면(세기 변화량 1당 `spreadDegreesPerKnead`, 기본 2도) 그 자리의 반경이 조금 더 넓어진다. 상한은 `maxSpreadDegrees`(기본 10도)이고 0이면 꺼진다. 한 자리만으로는 80%에 닿지 못한다.
- **처음엔 작게**: `pressureDamageRate` 0.03(거의 0)이라 누르고만 있으면 첫 깨짐 이후 범위가 거의 안 커지고, 주무를 때(`kneadDamageGain` 0.4)만 커진다. 반경은 최대 55 + 번지기 10 = 65도다. 세 손가락이 같은 자리를 쥘 때 어디서 멈추는지, 여러 자리로 옮겨 쥐면 80%에 닿는지는 에디터에서 확인하고 수치를 맞춘다(판 단위라 값이 계단식으로 오른다).
- **깨진 면적과 섞임은 따로다.** `DamagedRatio`는 "깨진 판이 차지하는 면적 비율"이고, 판마다 쌓은 주무른 양이 "쪼개짐과 흰색 정도"(섞임)다.
  - **판 표**: `WaxBallCellMap`이 큰 판(Voronoi 셀)을 CPU에서도 똑같이 계산한다. 셀 점 위치와 `cellHash`가 정수 해시(PCG3D)라서 CPU와 GPU가 같은 판을 얻는다(`sin` 기반 해시는 GPU마다 달라 쓸 수 없다). 판 번호는 격자 좌표 `(x+4) + 8*(y+4) + 64*(z+4)`(0~511)이라 `_PlateScale`은 2.5까지만 쓴다. 표면 4096점으로 판 목록, 중심 방향, 면적 비율(`AreaRatio`, 합 1)을 만든다.
  - **면적**: 깨진 판(깨짐 0.5 이상)의 `AreaRatio` 합이 `DamagedRatio`다.
  - **판별 주무른 양**: Broken 이후, 깨진 판 위에 닿은 손가락(그 손가락 자리의 반경 안)의 세기 변화량이 그 판의 `knead`에 쌓인다. 한 판에는 프레임마다 가장 많이 움직인 손가락 하나의 변화량만 쌓인다. 판의 섞임 = `knead / kneadAmountPerStamp`(0~1, 기본 20, 필드 이름은 예전 그대로 두고 뜻만 "판별"로 바뀌었다). 새로 깬 판은 섞임 0이라 항상 초록 판 + 흰 틈에서 시작한다.
  - **평균 섞임**(`AverageMix`): 깨진 판의 섞임을 면적(`AreaRatio`)으로 가중해 평균을 낸다. `MixProgress`는 접촉점 씬에서 이 값이다(Broken 전에는 0). 디버그 텍스트의 `Mix` 줄도 이 값이다.
  - **Mixed 조건**: `DamagedRatio ≥ mixAreaThreshold`(기본 0.8) 그리고 `AverageMix ≥ mixAverageThreshold`(기본 0.9). 둘 다 `WaxBallStateMachine` Inspector에서 조절한다. 접촉점이 없는 씬은 예전처럼 전체 주무른 양(`kneadAmountToMix`)으로 판정한다.
  - **셰이더**: 판 줄어듦과 쪼개짐은 이 픽셀의 판(A)과 경계 건너편 판(B)의 섞임을 판 표(`_CellTex`의 G)에서 읽어 따른다. Mixed 직전(면적 기준 이상, 평균 섞임이 기준의 `mixFillStart`=0.85 이상)에는 `_MixFill`이 남은 부분까지 채운다.
- **균열 두 줄의 시작점**: 첫 균열은 **가장 세게 누른 손가락 아래**에서, 두 번째 균열은 그 자리가 아닌 곳에서 **두 번째로 세게 누른 손가락 아래**에서 시작한다. 한 번 붙은 균열은 옮기지 않는다(자리를 잊어도 시작점은 남는다). 세기가 같으면 검지, 중지, 엄지 순으로 먼저 붙는다(가짜 손가락은 `Pressure Scale`이 엄지 1.0, 검지·중지 0.9라서 첫 균열은 엄지 = 기본 배치에서 공 앞쪽, 두 번째는 검지다). 붙은 손가락이 없는 균열은 보이지 않는다.
- **셰이더: 판(셀) 단위 파손**: 파손은 판 단위다. `WaxBallDamage`가 판마다 깨짐(0~1)을 계산해 판 표의 R에 적고, 셰이더는 자기 판의 칸만 읽는다(흔적 개수 한도 없음). 판 중심 방향이 자리 반경 안에 들고, `영향 × 깨짐 진행(brokenRamp)`이 판마다 정해진 문턱(0.15 + 0.7 × `cellHash`)을 넘으면 그 판이 깨진다. 그래서 손가락에 가까운 판부터 하나씩, 통째로 깨지고 깨진 곳과 멀쩡한 곳의 경계는 항상 판 테두리다. 한 번 깨진 판은 되돌아가지 않는다. 틈은 이 픽셀의 판 A와 경계 건너편 판 B 중 하나라도 깨졌을 때 생긴다. 작은 판 경계는 A가 깨져 있고 A의 섞임이 문턱을 넘은 곳에만 나타난다. 영향 계산 루프가 셰이더에서 CPU로 옮겨 가서 픽셀당 비용은 표 읽기 2번이다.
- **접촉점이 없는 씬(Slider만 사용)**: `WaxBallContacts.HasReceivedContact`가 false이면(접촉점 입력이 한 번도 안 들어온 경우) 공 전체가 깨지는 예전 방식으로 동작하고, 균열 시작점은 리셋마다 무작위다. 개발 씬에서 이 방식을 보려면 Play 전에 `FakeFingers` 오브젝트를 끈다. 한 번 접촉점이 들어오면 그 실행 동안은 계속 접촉점 방식이다.
- 디버그 텍스트의 `Damage: Local, 깨진 판/전체 판 plates`, `Damaged: 45%`(깨진 판 면적), 그리고 `Cracks: Index / Middle`로 깨진 판 수와 균열이 붙은 손가락을 확인한다.
- **판 위치 확인(Debug Cells)**: 머티리얼의 `Debug Cells`를 켜면 판마다 색을 칠하고, CPU가 계산한 판 표와 비교한다(자홍색 = 셀 값이 다름, 청록색 = 판 번호가 표 범위 밖, 붉은 판 + 노란 점 = 확인용 표식 점이 든 판). 공을 선택하면 Scene 뷰에 판 중심 점(Gizmo)도 나온다. 확인이 끝나면 끈다(셰이더 변형이 하나 늘어난다).
- 손가락마다 둥글게 들어가는 효과(세 손가락 각자)는 아직 첫 번째 균열의 위치 하나만 따른다(다음 단계).

### 셰이더 값과 `WaxBallShellVisual`

`WaxBallShellVisual`이 `MaterialPropertyBlock`으로 매 프레임 넘기는 값:

| 값 | 의미 |
|---|---|
| `_CrackAmounts` | 균열 두 줄의 진행도(x: 첫 번째, y: 두 번째, 0~1). Cracked에서 grip에 따라 커지고, 한 번 간 값은 되돌아가지 않음(리셋에서만 0). 손가락에 붙지 않은 균열은 0 |
| `_LocalDamage`, `_CellTex` | 접촉점을 쓰는 씬이면 1. 판별 상태 표(32x17 RGBAHalf, 포인트 샘플링, 512칸 + 맨 아래 줄 표시). R: 깨짐, G: 섞임, B/A: 확인용(Debug Cells). `WaxBallDamage`가 값이 바뀔 때만 적는다 |
| `_BrokenAmount` | 파열 정도(0~1). Broken 진입 시 `brokenRampDuration`(기본 0.6초) 동안 1로 올라가며 큰 판으로 갈라짐. 시각 효과만 늦추고 `StateChanged`와 햅틱 이벤트는 즉시 발생 |
| `_Fragment` | 판이 쪼개진 정도(0~1). `fragmentBase`(0) + `fragmentGripWeight`(0.05) × grip + `fragmentKneadWeight` × `MixProgress`(접촉점 씬은 셰이더가 판마다 섞임으로 더함)를 목표로 `fragmentSpeed`(기본 0.5/초)로 따라가고 줄지 않음. 주무른 양이 대부분을 좌우하므로 여러 번 주물러야 점점 잘게 깨진다 |
| `_MixAmount` | `MixProgress`(0~1). 접촉점이 없는 씬에서 판 줄어듦을 정한다(전체 주무른 양). Mixed 진입 시 1이 되므로 Mixed 상태는 mixed-02 모습(작은 초록 조각이 군데군데 남음)이다 |
| `_MixFill`, `_FragmentKnead` | 접촉점 씬에서: Mixed 직전 남은 부분 채움 정도, 주무른 양이 쪼개짐에 더하는 비중(`fragmentKneadWeight`) |
| `_DentDir`, `_DentAmount` | 둥글게 들어가는 방향(오브젝트 공간)과 정도. 정도는 Broken 이후 grip을 부드럽게 따라간다 |
| `_Crack1A/B`, `_Crack2A/B` | 균열 두 줄의 모양 파라미터 |

균열 파라미터(`A = 시작점 xyz + 길이 배율`, `B = 방향 각도, 휘어짐, 시드, 폭 배율`)는 **리셋(Idle)마다 줄마다 따로 무작위로 뽑는다.** 접촉점을 쓰는 씬에서는 시작점(`A.xyz`)만 손가락 아래 흔적 위치로 대체된다. 두 줄은 방향, 길이, 휘어짐, 폭이 서로 달라야 한다.
- 기본 시작점은 카메라 쪽(`randomStartForward`) 원뿔(`randomStartConeAngle`) 안에서 뽑고, 두 시작점은 `minStartSeparation` 이상 떨어진다.
- 나중에 손가락 위치로 바꾸려면 `SetCrackStarts(방향1, 방향2)`(공 로컬 방향)를 호출한다. 호출하면 리셋해도 유지되고, `ClearCrackStarts()`로 해제한다. 오목하게 눌리는 중심도 첫 번째 시작점을 따른다.

찌그러짐: `maxSquash`(Cracked까지)보다 `brokenSquash`(Broken 이후)가 크다. 껍질이 더 이상 버티지 않기 때문이다.

Mixed 구현: 작은 판(Voronoi 셀)마다 무작위 값을 둔다. 셀의 `Piece Fraction`(기본 0.45)만 **남는 판**이고, 이 판은 `Piece Inset`(기본 0.03)만큼 가장자리가 줄어든 작은 조각이 된다. 나머지 판은 `MixProgress`에 따라 셀마다 다른 시점(약 0.3~0.95)에 점토에 묻혀 사라진다. 큰 판 사이 틈은 섞일수록 가늘어져서 남은 조각을 자르지 않는다. 조각이 차지하는 면적은 대략 `Piece Fraction` × (줄어든 판의 면적 비율)로 약 20%를 목표로 한다. 판이 줄어든 자리는 기존 틈 처리(흰 점토, 밝은 테두리, 1px 보정)를 그대로 쓴다.

셰이더 튜닝 값(수치는 눈으로 보고 조정): `Crack Length`, `Gap Width`, `Plate Scale`, `Fine Scale Multiplier`, `Plate Gap Width`(가장 넓을 때, 0.2), `Plate Gap Width Min`(갓 깨졌을 때, 0.05 — 틈은 판의 섞임 0.4까지 이 값에서 위 값으로 넓어진다), `Clay Shade`, `Piece Fraction`(남는 조각 수), `Piece Inset`(조각 크기, 클수록 작음), `Clay Bulge`, `Rim Width`, `Rim Brightness`, 케이스 표현(`Fresnel Power`, `Fresnel Strength`, `Casing Edge`).

---

## 4. 개발 환경 (Unity 세부)

| 항목 | 값 |
|---|---|
| Unity | **2022.3.62f3** (다른 버전으로 열지 말 것) |
| 렌더 파이프라인 | URP 14.0.12 |
| XR | Meta XR All-in-One SDK 201.0.0, Oculus XR Plugin 4.5.6 |
| 기타 패키지 | TextMeshPro, Timeline, Visual Scripting, Unity UI |
| Build Target | **Android** (Meta Quest 3, 패스스루 AR) |
| 필수 Unity 모듈 | Android Build Support, Android SDK & NDK Tools, OpenJDK |

- URP Lit 머티리얼 색은 `_BaseColor`로 바꾼다(`_Color` 아님). `WaxShell`은 자체 셰이더라서 `_ShellColor`, `_ClayColor`를 쓴다.
- Quest 빌드 시 `Build And Run`을 사용하고, Meta Quest Developer Hub로 기기를 확인한다.
- Unity가 자동으로 지우거나 만드는 파일(`Assets/StreamingAssets/RuntimeActionBindings.json` 등)은 커밋 전에 확인한다. 의도하지 않은 삭제는 `git restore`로 복원한다.

---

## 5. 테스트 씬과 빌더

- 테스트 씬은 `Assets/Scenes/dev_waxball.unity`(개인 `Dev_*` 씬, 파일명은 소문자)다. 공용 씬 수정은 한 사람만 한다.
- 메뉴 **`WaxBall > Create Dev Test Objects`** 가 공, Slider, 리셋 버튼, 디버그 텍스트를 만든다. 실행하기 전에 기존 `WaxBall`, `DevCanvas`, `SliderGripInput`을 지우므로 여러 번 실행해도 중복되지 않는다.
- 공은 **지름 7cm**(`BallDiameter`)로 만들고, 메인 카메라를 공 앞 **35cm**(`CameraDistance`)에 두며 near clip을 0.01로 낮춘다(실제 Quest 시점과 비슷하게). near clip이 0.3 그대로면 공이 잘려 보인다.
- **화면에 보이는 UI 문자열(디버그 텍스트, 버튼 등)은 영어로 쓴다.** 예: `Crunch: 65 (Index, 1.00)`. 코드 주석·문서·커밋 메시지는 한국어다.
- 장비 없이 Slider로 `Idle → … → Mixed → 리셋` 전체 흐름과 Crunched를 확인할 수 있어야 한다. R 키 또는 리셋 버튼으로 리셋한다.
- Unity에서 `Cmd+Z`로 빌더 결과를 되돌리면 UI 자식 오브젝트가 흩어질 수 있다. 되돌리지 말고 메뉴를 다시 실행한다.

---

### Quest 실기기 씬 (`Dev_WaxBallQuest.unity`)

- 메뉴 **`WaxBall > Create Quest WaxBall Scene`** 이 패스스루가 켜진 `Dev_QuestBuildTest`를 복사해 만든다(여러 번 실행해도 같은 파일을 다시 구성한다). 에디터용 Slider 씬(`dev_waxball`)은 건드리지 않는다.
- 공은 **지름 7cm, 눈앞 35cm**(`(0, 0, 0.35)`)에 있다. 추적 원점이 EyeLevel이라 앱을 켠 순간 머리 위치가 원점이다.
- **입력**: 오른손 컨트롤러 **트리거(0~1) = grip**, **A 버튼 = 리셋**. 리셋 뒤에는 트리거를 한 번 놓을 때까지 grip이 0이라 쥔 채로 리셋해도 새 공이 바로 깨지지 않는다.
- **디버그 텍스트**는 공 오른쪽 12cm에 월드 공간으로 작게(15cm 폭, 글자 약 9mm) 뜨고 헤드셋을 향한다. 상태, grip, 섞임, Crunch, 깨진 판 수, FPS를 표시한다.
- 접촉점 입력이 없으므로 기본은 **공 전체가 깨지는 방식**(셰이더가 가장 무거운 경우)이다. 가짜 손가락(`FakeFingers`)은 꺼 두었다. 켜면 고정된 세 손가락 자리 주변에서만 깨지는 접촉점 방식을 Quest에서 볼 수 있다.
- 큐브와 `Global Volume`(포스트 프로세싱)은 지웠다. 이 씬을 만들면 Build Settings에서 이 씬만 켜진다.
- **핸드트래킹(맨손, 장갑 없이)**: 프로젝트 설정 `Assets/Oculus/OculusProjectConfig.asset`의 `handTrackingSupport`는 `ControllersAndHands`(1)다(빌드 때 `HAND_TRACKING` 권한이 매니페스트에 들어간다). 씬 빌더가 양손 앵커(`LeftHandAnchor`, `RightHandAnchor`) 아래에 `OVRHandPrefab`을 넣고 뼈대 표시(`OVRSkeletonRenderer`)만 켠다(손 메시는 꺼서 패스스루의 실제 손을 가리지 않는다). 공을 쥐는 손(Ball Hand, 기본 왼손)의 엄지(빨강)·검지(초록)·중지(파랑) 끝에 지름 1.2cm 구가 뜨고, 신뢰도가 낮으면 회색, 추적이 끊기면 사라진다. 디버그 텍스트에 `Hand`(추적 여부, 손 전체 신뢰도), `Tips`(손가락별 H/L/-), `Gap`(엄지에서 검지·중지 끝까지 cm)이 나온다. 컨트롤러를 내려놓으면 시스템이 손 추적으로 바꾸고, 이때는 트리거와 A 버튼이 없어 grip과 리셋이 동작하지 않는다(접촉점 연결은 다음 단계). 헤드셋 설정에서 핸드트래킹이 켜져 있어야 한다.
- **손가락 끝 필터(2a)**: 큰 구는 원본, 작은 흰 구는 필터 결과이고 필터가 값을 거르면 주황색이 된다. 신뢰도 H/L은 2단계뿐이고 가려진 손가락은 SDK가 추정해서 High로 나올 수 있어서(검지 근처에 엄지가 찍히는 경우), 신뢰도 대신 속도 제한과 손가락 겹침 검사로 거른다. 수치(`fingertip*`)와 공 지름(`ballDiameter`, 기본 7cm, 스펀지 공이 정해지면 바꾼다)은 `WaxBallTuning`의 "핸드트래킹" 섹션에 있다. 디버그 텍스트에 `Gap`(r 원본, f 필터), `Rej`(거른 프레임 수), `Rec`(기록 상태)가 나온다. 기록은 B 버튼으로 시작해 8가지 동작을 약 84초 동안 진행하고 `fingertips_날짜_시간.csv`로 저장한다(Quest에서는 `/sdcard/Android/data/<패키지명>/files/`).
- **공 중심과 Follow Hand(2b)**: 손가락 끝이 반지름 `ballDiameter/2 + ballFingertipPadOffset`인 구 위에 있다고 보고 중심을 구한다(세 점이면 외접원 중심에서 손바닥 쪽으로 `sqrt(r^2 - 외접원 반지름^2)`, 두 점이면 중점에서 손바닥 쪽으로). 손목 좌표계에서 One Euro 필터(`ballCenter*`)로 여러 프레임 평균하고 속도 제한으로 튄 값을 거른다. 세 손가락 끝 사이가 공 지름의 `ballHoldSpanScale`배보다 벌어져 있으면(펴진 손) 쥔 것이 아니라고 보고 마지막 중심을 손목에 붙인 채 유지한다. **공이 눌려 손가락이 안쪽으로 들어가면 중심 추정이 손바닥 쪽으로 밀린다**(눌림 1mm에 약 2mm). 그래서 세 점의 외접원 반지름이 쥐는 동안의 기준보다 `ballCenterSqueezeTolerance`(0.96) 아래로 줄면 중심 갱신을 멈추고 마지막 중심을 유지한다(디버그 텍스트 `frozen`). `Fixed`는 가상 공을 두고, 접촉점은 추정 중심 기준 상대 위치로 공 주변에 옮겨 넣는다(`ToBallSpace`).
- **에디터 가짜 손**: 메뉴 `WaxBall > Add Fake Hand Pipeline To Dev Scene`(먼저 `Create Dev Test Objects`). `FakeHandCenter`(진짜 공 중심)를 Scene 뷰에서 옮기면 공이 따라온다. Slider(grip)는 손가락 끝을 안쪽으로 누르는 정도(`squeezeDepth`)다. `FakeHand`의 Inspector에서 떨림, 튀는 값, `thumbOnIndex`를 켜 필터를 시험한다(시험 도구 설정이라 `WaxBallTuning`이 아니라 이 컴포넌트에 있다). 리셋 핀치는 P 키를 1초 누른다. Quest 씬 빌더도 같은 구성(Follow Hand, 왼손 핀치 리셋과 왼손 위 진행 원)을 만든다. 에디터 가짜 손에서는 Slider가 손가락이 누르는 정도이고 grip은 접촉점 세기에서 나온다(Slider가 grip을 직접 넣지 않는다).
- **누르는 세기와 SetContact(2c)**: `HandContactAdapter`가 손가락 끝이 공 표면(기준 반지름 = 지름/2 + `ballFingertipPadOffset`)에서 안쪽으로 들어간 깊이(침투)를 재서 세기로 바꾼다. 침투를 (rest ~ full) 범위로 0~1로 바꾸고(`pressureDeadZone` 안은 0), One Euro 필터(`pressureMinCutoff`, `pressureBeta`), 작은 변화 무시(`pressureChangeDeadband`, Crunch가 세기 변화량을 쌓아 터지므로 떨림이 쌓이지 않게), 변화 속도 제한(`pressureMaxSlew`)을 차례로 거친다. 손가락 신뢰도가 Low이면 직전 세기를 유지한다. 공을 쥐고 있지 않거나(estimator.Holding이 0.15초 넘게 false) 손가락 끝이 표면에서 `contactMargin`보다 바깥이면 그 손가락의 접촉점을 지운다. 접촉점은 `BallCenterEstimator.ToBallSpace`로 가상 공 기준 위치로 옮겨서 넣는다. 접촉이 생기면 grip은 접촉점 세기에서 나온다(`WaxBallContacts` Drive Grip, 접촉이 있는 동안에만 grip을 넣고 없으면 트리거 `QuestControllerInput`이 grip을 넣는다).
- **굽힘 기준 세기와 WEART 입력 자리**: `HandContactAdapter`의 Pressure Source가 `FingerCurl`이면 세기를 손가락 끝 침투가 아니라 **손가락별 굽힘값**(0~1, 0 = 쫙 편 손, 1 = 꽉 쥔 주먹)에서 만든다. 침투 깊이는 손끝 떨림(몇 mm)과 공이 눌리는 양이 비슷해서 세기를 구분하기 어려웠기 때문이다(Quest 실측). 굽힘값은 손가락마다 따로 세기로 바뀌어 `SetContact`에 들어가고(평균 내지 않는다, 누른 손가락 근처만 깨지게), 전체 grip은 `WaxBallContacts`가 접촉점 세기를 합쳐서(Max 또는 Average) 따로 만든다. 굽힘값 입력은 `IFingerCurlSource`(`bool TryGetCurl(WaxFinger finger, out float curl, out bool highConfidence)`)이고 `HandContactAdapter`의 `Curl Source`에 끼운다. 지금은 `QuestFingerCurl`(손가락마다 뼈 다섯 점의 관절 세 곳 굽힘 각도 합 / 270도). 6cm 공을 쥐면 굽힘이 1까지 가지 않으므로 캘리브레이션을 **손 펴기(`calibrationOpenSeconds`) → 공 가볍게 쥐기(세기 0) → 공 꽉 쥐기(세기 1)** 순서로 하고(반대 손 엄지-중지 핀치 길게, 에디터 O 키), 손가락별로 저장한다(PlayerPrefs `WaxBall.CurlCalibration`, 침투 방식과 따로). **허공에서 주먹을 쥐어도 깨지지 않게** 손끝이 공 표면 근처(바깥 `contactMargin` ~ 안쪽 `curlContactMaxPenetration`)에 있고, 세 손끝이 공 지름 × `curlMinSpanScale` 이상 벌어져 있고, 그 손가락이 편 손보다 `curlGripFraction`만큼 더 굽혀졌을 때만 세기로 인정한다. 그래서 장갑을 써도 **손끝 위치는 Quest 핸드트래킹이 필요하다**(장갑 굽힘은 세기만 준다). 에디터 가짜 손은 `H` 키(누르는 동안 편 손), `F` 키(허공 주먹)로 이 조건을 시험한다.
- **WEART 굽힘값 붙이는 법(햅틱 담당)**: `Assets/Scripts/Haptics/`에 `MonoBehaviour`를 하나 만들고 `Interaction.IFingerCurlSource`를 구현한다. `TryGetCurl`에서 `WeArtThimbleTrackingObject.Closure.Value`(엄지, 검지, 중지 각각 0~1)를 `WaxFinger.Thumb/Index/Middle` 순서로 돌려주고, 장갑이 연결되지 않았으면 false, 신뢰도 개념이 없으면 `highConfidence`는 true를 준다. 그 컴포넌트를 씬에 두고 `HandContactAdapter`의 `Glove Curl Source`에 끼우면 세기 계산, 캘리브레이션, 접촉 판정이 그대로 동작한다(어댑터 코드는 바꾸지 않는다). 기록 도구 `FingertipRecorder`의 `Weart Curl` 칸에도 끼우면 CSV `wearCurl` 열에 같은 값이 Quest 값과 나란히 기록된다. WEART SDK를 부르는 코드는 `Haptics/`에만 둔다. 팀원의 grip 스크립트(세 손가락 평균 → `SetGrip`)는 손가락별 입력(`SetContact`)과 같이 쓰면 grip이 둘로 들어가므로, 어느 쪽이 `SetGrip`을 맡을지 정한다(기본은 `WaxBallContacts`의 Drive Grip).

  예시(`Assets/Scripts/Haptics/WeArtFingerCurl.cs`, 아직 컴파일해서 확인하지 않은 참고용이다. 이름과 필드는 `Packages/com.weart.sdk`에서 읽은 것이다):

  ```csharp
  using Interaction;
  using UnityEngine;
  using WaxBall;
  using WeArt.Components;
  using WeArt.Core;

  namespace WaxHaptics
  {
      // 장갑 굽힘값(WeArtThimbleTrackingObject.Closure.Value, 0 = 편 손, 1 = 주먹)을 IFingerCurlSource로 내보낸다.
      public class WeArtFingerCurl : MonoBehaviour, IFingerCurlSource
      {
          [SerializeField] private WaxBallTuning tuning; // 장갑을 낀 손은 WaxBallTuning의 Ball Hand를 따른다

          private WeArtThimbleTrackingObject[] thimbles;
          private HandSide handSide;

          private void Awake()
          {
              var t = tuning != null ? tuning : WaxBallTuning.Default;
              handSide = t.ballHand == BallHand.Left ? HandSide.Left : HandSide.Right;

              // WaxHapticsPlayer가 손가락별 WeArtHapticObject를 만드는 것과 같은 방식이다.
              thimbles = new[]
              {
                  Create(ActuationPoint.Thumb),   // WaxFinger.Thumb  = 0
                  Create(ActuationPoint.Index),   // WaxFinger.Index  = 1
                  Create(ActuationPoint.Middle),  // WaxFinger.Middle = 2
              };
          }

          private WeArtThimbleTrackingObject Create(ActuationPoint point)
          {
              var go = new GameObject("Tracking_" + point);
              go.transform.SetParent(transform, false);
              var thimble = go.AddComponent<WeArtThimbleTrackingObject>();
              thimble.HandSide = handSide;
              thimble.ActuationPoint = point;
              return thimble;
          }

          public bool TryGetCurl(WaxFinger finger, out float curl, out bool highConfidence)
          {
              curl = 0f;
              highConfidence = true; // 장갑은 신뢰도 값이 없으니 항상 true

              // 장갑이 연결되어 캘리브레이션을 마치기 전에는 값이 없는 것으로 돌려준다.
              var controller = WeArtController.Instance;
              if (controller == null || !controller.IsCalibrated) return false;

              int i = (int)finger;
              if (thimbles == null || i < 0 || i >= thimbles.Length) return false;

              curl = Mathf.Clamp01(thimbles[i].Closure.Value);
              return true;
          }
      }
  }
  ```

  클래스 이름을 `WaxHaptics.WeArtFingerCurl`로 두면 `WaxBall > Add WEART To Quest Scene`이 `WeArtGlove`에 붙이고 `HandContactAdapter`의 `Glove Curl Source`와 `FingertipRecorder`의 `Weart Curl`에 자동으로 연결한다(손으로 할 때는 이 칸에 끼운다).
- **공을 쥐는 손(Ball Hand)**: `WaxBallTuning`의 `ballHand`(Left / Right, 기본 Left, 장갑을 끼는 손) 하나로 정한다. 공을 쥐는 손의 손끝 추적(`QuestHandFingertips`), 굽힘(`QuestFingerCurl`), 공 위치 고정, 기록, 장갑(WEART) 연결의 손 방향(`WeArtAutoConnect`)과 햅틱 출력(`WaxHapticsPlayer`), 에디터 가짜 손(`FakeFingertipSource`, 좌우를 뒤집음)이 이 값을 따른다. 반대 손은 리셋(엄지-검지)과 캘리브레이션(엄지-중지) 핀치에 쓰고 진행 원도 그 손 위에 뜬다. 컨트롤러 트리거(grip)와 A 버튼, B 버튼(기록)은 컨트롤러 입력이라 손과 무관하다. 씬 빌더는 양손의 `OVRHand` / `OVRSkeleton`을 다 연결해 두므로 값만 바꾸면 되고 씬을 다시 만들 필요가 없다.
- **장갑(WEART) 씬 구성**: 메뉴 `WaxBall > Add WEART To Quest Scene`(먼저 `Create Quest WaxBall Scene`)이 SDK `WEART.prefab`(SDK 메뉴 `WEART/Add Weart Startup Components`와 같은 프리팹, WeArtController와 연결 화면 포함), `WeArtGlove`(`WeArtAutoConnect`, `WorldCanvasPoke`), 공의 햅틱 출력(`WaxHapticsPlayer`, `WaxBallHapticsAdapter`)을 넣고, 팀이 `WaxHaptics.WeArtFingerCurl`을 만들어 두었으면 `HandContactAdapter`의 `Glove Curl Source`에 자동으로 붙인다. `Glove Curl Source`가 비어 있으면 Quest 굽힘값(`Curl Source`)을 쓰고, 채우면 장갑만 쓰며 캘리브레이션도 따로 저장한다(`WaxBall.CurlCalibration.Glove`). Device Generation(TD / TD_Pro)은 씬의 `WeArtController` Inspector에서 바꾼다. 연결은 누르지 않고 되게 했다: 저장된 장갑은 SDK가 자동 연결하고, 없으면 `WeArtAutoConnect`가 처음 찾은 장갑에 `graceSeconds` 뒤 자동 연결하며 기억해 둔다. 안 되면 연결 화면의 버튼을 Quest 손가락(검지 끝)으로 콕 눌러서 연결한다(`WorldCanvasPoke`). 예전에 다른 손으로 저장한 장갑이 있으면 `WeArtAutoConnect`의 `Forget Remembered Gloves`(컴포넌트 메뉴)로 저장 목록을 지운다. 디버그 텍스트에 `Glove:` 줄로 연결 상태가 나온다. 캘리브레이션(`StartDeviceAndCalibration`) 연결은 아직 하지 않았다.
- **공 위치를 손목 기준으로(`BallCenterEstimator` 모드 `WristAnchored`)**: 공을 편하게 쥔 자리의 중심을 손목 좌표계로 한 번 저장(캘리브레이션의 "가볍게 쥐기"가 끝날 때, 그리고 리셋할 때. `BallCenterEstimator`가 `WaxBallStateMachine.BallReset` 이벤트를 구독해서 캘리브레이션 성공 여부와 상관없이 저장한다. 핀치 리셋도 에디터 R 키도 `ResetBall()`을 부르므로 같다. 쥐고 있지 않으면 저장하지 않는다)하고, 이후 가상 공은 손가락 끝이 아니라 손목을 따라 움직인다. 가려진 엄지가 엉뚱한 곳에 찍혀도 공이 흔들리지 않는다. 저장하기 전에는 `FollowHand`처럼 손끝으로 구한 중심을 쓴다(디버그 텍스트 `NO anchor` / `anchored`). 앵커는 세션마다 쥐는 자리가 달라서 저장하지 않는다. 또 엄지가 검지나 중지에서 (공 지름 × `ballThumbMinGapScale`) 안으로 붙으면 가려진 엄지를 잘못 채운 것으로 보고 그 프레임은 엄지를 중심 계산에서 빼며(디버그 `no-thumb`), 이미 중심이 있으면 갱신하지 않고 유지한다.
- **리셋 후 다시 쥐기**: `WaxBallStateMachine.ResetBall()`은 리셋할 때 입력 grip이 `pressThreshold` 이상이면 `AwaitingRelease`를 켠다. 손을 풀어 grip이 `pressThreshold` 아래로 한 번 내려가기 전까지는 들어오는 grip을 0으로 보고(Idle에 머문다), `WaxBallContacts.TryGetContact`도 접촉 없음으로 돌려줘서 시각 파손도 다시 진행되지 않는다. 쥔 채로 리셋하면 곧바로 다시 Broken이 되던 문제를 막는다.
- **균열 손가락 표시(Cracks)**: 균열은 공 전체에 두 곳만 붙고(첫 균열은 가장 센 손가락, 두 번째는 그 자리가 아닌 곳에서 두 번째로 센 손가락), 세기가 같으면 검지, 중지, 엄지 순으로 먼저 붙는다. 가짜 손은 세 손가락 세기가 같아서 엄지가 두 균열에서 빠지는 것이 설계대로의 결과다(버그 아님). 디버그 텍스트의 `Crunch`는 손가락별 횟수(`T I M`)를 보여 주고, Broken에서는 `Crunch acc` 줄에 손가락별 진행도(1이 되면 터짐, 접촉이 없으면 `(-)`)가 나온다. Crunch는 세기가 **변해야** 쌓이므로 세기를 고정하면 판은 계속 깨져도(누른 시간에 따른 파손) 횟수는 늘지 않는다.
- **캘리브레이션(침투 방식)**: 반대 손 엄지-중지 핀치 길게(에디터 O 키)로 시작한다. 1단계 "가볍게 쥐고 가만히"(`calibrationLightSeconds` 3초)의 침투 평균이 손가락별 rest, 2단계 "꽉 쥐고 가만히"(`calibrationFirmSeconds` 3초)의 평균이 full이다. 각 단계 처음 0.7초는 재지 않고, 공을 쥔 상태가 1초 넘게 끊기거나 침투 차이가 `calibrationMinRange`(4mm)보다 작으면 실패하고 이전 값을 쓴다. 재는 동안은 공이 깨지지 않게 접촉점을 넣지 않는다. 결과는 PlayerPrefs(`WaxBall.PressureCalibration`)에 저장한다(`HandContactAdapter` 컴포넌트 메뉴 `Clear Saved Calibration`으로 지운다). 캘리브레이션 전에는 rest 0, full `pressureFullDepth`(12mm)를 쓴다. 중심 추정이 눌릴 때 멈춘 중심의 오차(최대 약 4~5mm)는 손가락마다 다르게 침투에 실리는데, 캘리브레이션이 이것을 손가락별 rest/full에 흡수한다. 그래서 실제 손에서는 캘리브레이션을 꼭 한다.

**양쪽 눈 확인 (Multiview)**: Quest는 Multiview로 양쪽 눈을 한 번에 그린다. 커스텀 셰이더에는 스테레오 인스턴싱 매크로가 필수이고 `WaxShell.shader`에 넣어 두었다(없으면 한쪽 눈이 비거나 양쪽이 같은 그림이 된다). 새 셰이더를 만들 때도 같은 매크로를 넣는다. 확인은 헤드셋을 쓰고 공을 가까이 본 채 한쪽 눈씩 번갈아 감아서, 두 눈에 같은 위치와 균열이 보이고 입체감이 있는지, 깜빡이거나 이중으로 보이는지 본다.

**성능 확인**: 디버그 텍스트의 FPS는 프레임 간격이라 GPU 여유까지 알려 주지 않는다. **OVR Metrics Tool**(헤드셋 안 오버레이)이나 Meta Quest Developer Hub의 Performance Analyzer로 앱 FPS, GPU 사용률, 프레임 타임을 본다. 셰이더가 가장 무거운 경우(공 전체가 깨진 Broken에서 Mixed로 가는 구간, 공을 가까이)에서 90Hz 기준 GPU 프레임 타임이 약 11ms 안인지, 72/90 FPS 아래로 떨어지지 않는지 확인한다. 부담이면 Voronoi 계산을 줄인다.

## 6. 실물 공 정렬과 grip 보정 (Unity 담당 구현)

- 가상 왁뿌볼은 실물 스펀지 공과 **같은 위치·크기**로 보여야 한다. 실물 공 지름을 재서 가상 공 크기를 맞춘다.
- 공 위치를 맞추는 방법(미확정):
  - (A) 손 기준 고정: 쥐는 동안 가상 공을 손바닥 기준 위치에 붙인다. 가장 단순하다.
  - (B) 시작 위치 보정: 시작할 때 공을 정해진 자리(받침대 등)에 두고 맞춘 뒤 손을 따라간다.
  - (C) 실물 공 추적: 마커나 컨트롤러 부착 등. 가장 정확하지만 복잡하다.
- **grip 보정(calibration)**: 실물 공을 쥐고 최소(살짝 잡음)~최대(꽉 쥠) 값을 기록해 0~1로 매핑한다. 공을 쥔 손은 굽힘 범위가 맨손보다 좁다.
- 실물 공이 손가락을 가려 **Quest 핸드트래킹이 불안정할 수 있다.** 장갑 자체 tracking 사용 여부를 정할 때 테스트한다.
- 공이 손을 따라 움직이거나 회전하면 균열 위치도 공과 함께 돈다(셰이더가 오브젝트 공간 기준).

---

## 7. 현재 우선순위 (Unity 담당)

1. [완료] 장비와 독립적인 상태 시스템 (Slider → grip → 상태 판정 → 이벤트 → 리셋 버튼), `Crunched` 이벤트
2. 시각 효과 고도화: Idle/Cracked/Broken/Mixed 구현 완료(Unity 확인 중), Quest 성능 확인
3. Quest 빈 씬 Build And Run 성공 (개발자 모드 해결 후)
4. 스펀지 공을 쥔 상태에서 Quest 핸드트래킹 안정성 테스트 → grip 변환 + 보정
5. 가상 공을 실물 공 위치에 정렬, 균열 시작점을 손가락 위치로 연결
6. 장갑 입력 연결

---

## 8. 나중 계획 메모 (아직 구현하지 않음)

### (a) 실물 공 위치 정합: 손가락 끝 세 점과 공 반지름으로 공 중심 계산
- 정합 방식은 **손가락 끝 3점과 공 반지름으로 공 중심을 계산**하는 방식으로 할 예정이다(6장 (A)·(B)·(C) 중 별도 마커 없이 손가락만 쓰는 방식).
  - 엄지, 검지, 중지 끝 세 점이 모두 공 표면에 닿아 있다고 보고, 세 점에서 실물 공 반지름만큼 떨어진 점을 공 중심으로 잡는다. 세 점을 지나는 반지름 R인 구의 중심은 두 곳(세 점이 이루는 평면의 양쪽)이므로, 손바닥 쪽에 있는 해를 고른다.
  - 손가락 끝 위치는 Quest 핸드트래킹이나 장갑 tracking에서 얻고, 반지름은 사용할 스펀지 공의 지름에서 얻는다(스펀지 공 사양은 미확정).
- **공의 회전은 추적하지 않는다.** 공은 항상 방향이 고정(회전 없음)이고 위치만 따라간다. 깨진 판과 균열 위치는 공 로컬 좌표라서 공이 움직이면 같이 움직이지만, 공이 회전하는 것은 반영하지 않는다.

### (b) 햅틱 제안 (햅틱 담당과 협의)
- **처음 깨질 때**(`StateChanged`로 Broken 진입): 지금 **닿아 있는 세 손가락 모두** 진동한다.
- **주무를 때**(`Crunched(finger, strength)`): **깨진 손가락만** 진동한다.
- 구현에 새 이벤트는 필요 없다. 어댑터가 `Broken` 진입 시 접촉 중인 손가락 전체에, 이후에는 `Crunched`가 알려 주는 손가락에만 진동을 주면 된다.

## 9. Claude Code 작업 시 주의 (이 폴더)

- 화면에 보이는 UI 문자열은 영어로 쓴다.
- 스크립트 파일이나 클래스 이름을 바꾸지 말 것(.meta GUID와 씬 참조가 끊긴다). 꼭 바꿔야 하면 먼저 확인받는다.
- `.meta` 파일을 지우거나 새로 만들지 말 것.
- 셰이더 속성 이름을 바꾸면 `WaxBallShellVisual`과 머티리얼의 저장된 값이 어긋난다. 함께 고친다.
- 튜닝 값은 `WaxBallTuning.asset`에만 둔다(2장 "튜닝 값 규칙"). 컴포넌트에 새 튜닝 값을 `[SerializeField]`로 만들지 않는다.
- 환경 반사, 파편 오브젝트, 파티클은 넣지 않는다(3장 이유 참고).
- 새 셰이더에는 스테레오 인스턴싱 매크로(`UNITY_VERTEX_INPUT_INSTANCE_ID`, `UNITY_VERTEX_OUTPUT_STEREO`, `UNITY_SETUP_INSTANCE_ID`, `UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO`, `UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX`)를 반드시 넣는다. Quest는 Multiview를 쓴다.

---

## 장갑 모드 (GloveGrip)

손가락 인식(핸드트래킹) 없이 **컨트롤러 + 장갑 굽힘값**만으로 쓰는 모드. 장갑을 낀 손은 Quest 손 인식이 불안정해서 만들었다.
씬 만들기 순서: `WaxBall/Create Quest WaxBall Scene` → `WaxBall/Add WEART To Quest Scene` → `WaxBall/Add Glove Grip To Quest Scene`.

- **공 위치** (`GloveBallAnchor`): Tuning의 `Glove Anchor Mode`로 고른다. **Hand(기본)** = Quest 손 추적의 Ball Hand 손목 위치·방향(신뢰도 Low여도 사용, `gloveHandSmoothingHz`로 부드럽게, 끊기면 마지막 위치 유지). 쥐는 자세는 고정: 손바닥 위, 공은 손바닥 위, 엄지는 공 앞(사용자 쪽), 검지·중지는 공 뒤. **Controller** = 팔에 묶은 컨트롤러(손과 컨트롤러 동시 사용을 켠다). ALIGN(공이 공중에 고정)에서 진짜 공을 겹치고 반대 손 트리거를 누르면 기준(손목/컨트롤러) 기준으로 저장되어 FOLLOW가 된다. 저장값은 PlayerPrefs(`WaxBall.GloveBallAnchor.Hand` / `WaxBall.GloveBallAnchor`). 앱을 켤 때는 저장한 위치를 불러오지 않고 항상 ALIGN으로 시작한다. 디버그 `Ball:` 줄에 기준(Hand/Controller)과 추적 상태(tracked/low/lost)가 나온다.
- **크기**: `WaxBallTuning.virtualBallDiameter`(기본 7.5cm, 진짜 공보다 크게). Quest에서 옆 그립 + 스틱 좌우로 0.5cm씩 바꾸고 `PlayerPrefs`(`WaxBall.GloveBallDiameter`)에 저장한다. 화면 `Ball:` 줄에 지름(cm)이 나온다.
- **세기·접촉** (`GloveGrip`): `IFingerCurlSource`(WeArtFingerCurl)의 Closure만 쓴다. 접촉 자리는 공 로컬 방향(`gloveThumbDirection` 등): 손바닥 위 자세에서 위에서 내려다보므로 엄지는 앞쪽 위, 검지·중지는 뒤쪽 위(공 윗면 쪽), 허공 주먹(AIR)은 장갑 캘리브레이션 "꽉 쥐기" 값보다 `gloveAirFistMargin`(0.1) 이상 클 때만 접촉 없음(캘리브레이션 전에는 판정 안 함). Closure는 `gloveSmoothSeconds`(0.2초)로 부드럽게 한 뒤 떨림 무시 구간(`gloveJitterDeadZone` 0.05, 손가락별)을 거쳐서 세기·주무르기·Crunch에 쓴다. 트리거로 공을 붙인 직후 `gloveAttachIgnoreSeconds`(1.5초)는 입력을 무시한다. 세기 캘리브레이션이 실패하면 이전 값을 그대로 쓰고 `previous values kept`를 표시한다. 퍼짐·섞임 속도는 `kneadSpeedScale`(0.33)로 줄인다. 공 전체 grip은 손가락별 세기의 최댓값(Max)이라 한 손가락만 반응해도 깨진다. 리셋 뒤에는 손을 풀 때까지 기다리지 않고 `gloveResetIgnoreSeconds`(1.5초) 동안만 입력을 무시한다. 캘리브레이션은 PlayerPrefs(`WaxBall.GloveCalibration`).
- **손 가림** (`WaxBallDepthOcclusion`): Meta Depth API. **기본 꺼짐, 씬 빌더가 붙이지 않는다(한계로 남김).** 코드와 `WaxShell` 가림 지원은 남아 있어서 쓰려면 `EnvironmentDepthManager`와 이 컴포넌트를 직접 붙이고 Occlusion On을 켠다.
- **진동 켜기/끄기** (`HapticsToggle`, Haptics 폴더).
- **소리** (`WaxAudio.WaxBallAudio`, `Assets/Scripts/Audio/`): 상태·Crunched 이벤트를 구독해 공 위치에서 3D로 재생한다. wav는 `Assets/Audio/WakbbuAudio/`. 씬에는 `WaxBall/Add Sound To Scene`으로 붙인다.
- **WEART 화면 정리** (`WeArtUiPlacer`): WEART 가상 손(`WEARTLeftHand`/`WEARTRightHand`)은 렌더러만 끈다. 장갑 연결 화면(`BleConnectionPanel`)은 시작 1.5초 뒤 눈앞 1m(머리 좌우 방향, 똑바로)에 놓고, 장갑이 연결되면 Canvas만 꺼서 숨긴다(끊기면 다시 보임).
- **장갑 연결 끊김** (`GloveConnectionWatch`): 연결됐던 장갑이 끊기면 상태 줄에 `Glove LOST`, 다시 붙으면 `calibrate again` 안내(SDK가 calibrated를 지우므로 스틱 클릭이 처음 캘리브레이션처럼 동작).
- **FOLLOW → ALIGN**: 트리거를 1초 길게 눌러야 돌아간다(`GloveBallAnchor.holdToAlignSeconds`). ALIGN → FOLLOW는 한 번 누르면 된다.
- **시각(장갑 모드)**: Broken 이후 주무를수록 깨진 판이 손가락에서 먼 판까지 퍼지고(`mixSpreadPerKnead`) 깨진 판 전체가 조금씩 섞인다(`mixSpreadKneadShare`). Cracked 균열은 첫 균열 시작점에서 곁가지 `crackBranches`(기본 2)갈래가 더 뻗는다.
- 끄는 것: `BallCenterEstimator`, `HandContactAdapter`, `HandPinchGesture`(컴포넌트만 꺼 둔다). 트리거는 grip으로 쓰지 않는다.

### 오른손 컨트롤러 버튼 (Ball Hand = Left일 때)
| 버튼 | 동작 |
|---|---|
| A | 리셋(새 공) |
| 옆 그립 누른 채 A | 소리 켜기/끄기 (에디터: M 키) |
| B | 진동 켜기/끄기 |
| 트리거 | ALIGN → FOLLOW: 한 번 누르면 손바닥 위에 붙음. FOLLOW → ALIGN: 1초 길게 누름 |
| 옆 그립 누른 채 트리거 | 디버그 글자 켜기/끄기 (기본 꺼짐, 꺼져 있으면 왼쪽 아래에 State/Haptics/Sound/Glove 한 줄. 에디터: D 키) |
| 스틱 | 공 위치 미세 조정: 좌우·앞뒤 (머리 방향 기준) |
| 옆 그립 누른 채 스틱 위아래 | 공 위치 위아래 |
| 스틱 누르기 | WEART 캘리브레이션 시작 |
| 옆 그립 누른 채 스틱 누르기 | 장갑 세기 캘리브레이션 (가볍게 3초 → 꽉 3초) |
| 옆 그립 누른 채 B | 기록(CSV) 시작 |
| 옆 그립 누른 채 스틱 좌우 | 가상 공 지름 ∓0.5cm (저장됨) |
| 스틱 클릭 | WEART 캘리브레이션 (앱을 켠 뒤 처음 한 번만 동작) |
