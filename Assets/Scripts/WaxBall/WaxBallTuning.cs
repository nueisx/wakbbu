using UnityEngine;

namespace WaxBall
{
    /// <summary>공을 쥐는 손(장갑을 낀 손). 반대 손은 리셋/캘리브레이션 핀치에 쓴다.</summary>
    public enum BallHand
    {
        Left,
        Right
    }

    /// <summary>장갑 모드에서 공 위치의 기준. Hand = Quest 손 추적의 손목, Controller = 팔에 묶은 컨트롤러.</summary>
    public enum GloveAnchorMode
    {
        Hand,
        Controller
    }

    /// <summary>
    /// 왁뿌볼 튜닝 값(상태 임계값, 파손 범위·속도, 섞임, 쪼개짐, Crunch 기준, 깨지는 시간 등)을 한 파일로 모은 설정.
    /// Assets/Settings/WaxBallTuning.asset 하나를 모든 씬(dev, Quest)의 컴포넌트가 참조한다.
    /// 값을 바꿀 때는 이 파일만 고친다(컴포넌트나 씬에 따로 저장된 값이 없으므로 씬마다 어긋나지 않는다).
    /// 연결이 비어 있는 컴포넌트는 아래 기본값(`Default`)을 쓴다.
    /// </summary>
    [CreateAssetMenu(fileName = "WaxBallTuning", menuName = "WaxBall/Tuning")]
    public class WaxBallTuning : ScriptableObject
    {
        private static WaxBallTuning fallback;

        /// <summary>연결된 설정이 없을 때 쓰는 기본값(저장되지 않는 인스턴스).</summary>
        public static WaxBallTuning Default
        {
            get
            {
                if (fallback == null)
                {
                    fallback = CreateInstance<WaxBallTuning>();
                    fallback.hideFlags = HideFlags.HideAndDontSave;
                }
                return fallback;
            }
        }

        // ---- 상태 머신 ----
        [Header("임계값 (Interaction 담당이 튜닝)")]
        [Range(0f, 1f)] public float pressThreshold = 0.15f;

        [Range(0f, 1f)] public float crackThreshold = 0.55f;

        [Range(0f, 1f)] public float breakThreshold = 0.85f;

        [Min(0.01f)] public float kneadAmountToMix = 4.5f;

        [Tooltip("접촉점을 쓰는 씬에서, 공 표면 중 파손된 면적 비율이 이 값 이상이면 Mixed가 된다(0.8 = 80%). 접촉점이 없는 씬은 kneadAmountToMix를 쓴다.")]
        [Range(0.1f, 1f)] public float mixAreaThreshold = 0.8f;

        [Tooltip("접촉점을 쓰는 씬에서, 깨진 판의 평균 섞임(깨진 면적 가중, 판마다 주무른 양 기준)이 이 값 이상이어야 Mixed가 된다(0.9 = 90%).")]
        [Range(0.1f, 1f)] public float mixAverageThreshold = 0.9f;

        [Header("Crunched (Broken 상태에서 손가락으로 주무를 때)")]
        [Tooltip("한 손가락의 세기 변화량이 이만큼 쌓일 때마다 그 손가락에 Crunched를 한 번 보낸다.")]
        [Min(0.01f)] public float crunchGripStep = 0.5f;

        [Tooltip("한 손가락의 Crunched 최소 간격(초). 이보다 빨리 쌓여도 간격이 지날 때까지 기다린다. 장갑 진동이 떨림이 되지 않게 한다.")]
        [Min(0f)] public float crunchMinInterval = 0.1f;

        [Tooltip("가장 천천히 주물렀을 때의 세기.")]
        [Range(0f, 1f)] public float crunchMinStrength = 0.2f;

        [Tooltip("이 속도(세기/초) 이상으로 주무르면 세기가 1이 된다.")]
        [Min(0.01f)] public float crunchFullSpeed = 2f;

        // ---- 파손 범위 ----
        [Header("파손 범위")]
        [Tooltip("이 세기(0~1) 이상으로 누르는 손가락만 파손을 만든다.")]
        [Range(0f, 1f)] public float damagePressureThreshold = 0.3f;

        [Tooltip("파손 정도 0일 때의 반경(도). Cracked 직후의 작은 범위.")]
        [Range(5f, 60f)] public float minRadiusDegrees = 20f;

        [Tooltip("파손 정도 1일 때의 반경(도). 한 손가락만으로는 공 전체로 퍼지지 않는다.")]
        [Range(30f, 120f)] public float maxRadiusDegrees = 55f;

        [Tooltip("세기 1로 누르고만 있을 때 초당 늘어나는 파손 정도. 거의 0으로 두어 첫 깨짐 이후에는 주물러야 범위가 커진다.")]
        [Min(0f)] public float pressureDamageRate = 0.03f;

        [Tooltip("손가락 세기가 1만큼 변할 때(주무를 때) 늘어나는 파손 정도.")]
        [Min(0f)] public float kneadDamageGain = 0.4f;

        [Header("섞임 (판별 주무른 양)")]
        [Tooltip("한 판이 완전히 섞이기까지 필요한 주무른 양(세기 변화량 합). 판 하나에는 가장 많이 움직인 손가락 하나의 변화량만 쌓인다. 필드 이름은 예전 그대로다. " +
                 "기본 20(전체 기준 4.5의 약 4.4배)라서 몇 번 주무르는 동안 초록 판 + 흰 틈이 보인다.")]
        [Min(0.1f)] public float kneadAmountPerStamp = 20f;

        [Header("번지기 (아주 약하게)")]
        [Tooltip("같은 자리를 주물러 세기가 1만큼 변할 때 자리 반경이 더 넓어지는 각도(도). 0이면 꺼진다.")]
        [Min(0f)] public float spreadDegreesPerKnead = 2f;

        [Tooltip("번지기로 늘어나는 반경의 상한(도). 반경은 최대 55 + 10 = 65도다. 세 손가락이 같은 자리면 어디서 멈추는지는 에디터에서 확인한다.")]
        [Min(0f)] public float maxSpreadDegrees = 10f;

        [Header("접촉점 묶기")]
        [Tooltip("손가락이 자리에서 이 각도(도) 안에 있으면 같은 자리를 키우고, 벗어나면 새 자리를 만든다.")]
        [Range(5f, 60f)] public float rebindAngleDegrees = 25f;

        // ---- 시각 효과 ----
        [Header("찌그러짐·균열")]
        [Tooltip("Cracked까지 grip이 최대일 때의 찌그러짐.")]
        [Range(0f, 0.5f)] public float maxSquash = 0.04f;

        [Tooltip("껍질이 깨진 뒤(Broken 이후)의 최대 찌그러짐. 껍질이 안 버티므로 maxSquash보다 크다.")]
        [Range(0f, 0.7f)] public float brokenSquash = 0.08f;

        [Tooltip("Cracked에 막 들어갔을 때 균열이 이미 자라 있는 정도(0~1).")]
        [Range(0f, 1f)] public float minCrackAmount = 0.15f;

        [Header("파열")]
        [Tooltip("Broken에 들어갈 때 큰 판으로 갈라지는 데 걸리는 시간(초). 시각 효과만 늦춘다. StateChanged와 햅틱 이벤트는 즉시 발생한다.")]
        [Min(0.01f)] public float brokenRampDuration = 0.6f;

        [Tooltip("판이 더 잘게 쪼개지는 속도(1/초). 작을수록 천천히 쪼개진다.")]
        [Min(0.01f)] public float fragmentSpeed = 0.5f;

        [Tooltip("Broken에 막 들어갔을 때 이미 쪼개져 있는 정도(0~1).")]
        [Range(0f, 1f)] public float fragmentBase = 0f;

        [Tooltip("쥐는 힘(grip)이 쪼개짐에 주는 비중. 작을수록 트리거를 조금 움직여서는 쪼개지지 않는다.")]
        [Range(0f, 1f)] public float fragmentGripWeight = 0.05f;

        [Tooltip("주무른 양(MixProgress, 접촉점 씬은 판마다 주무른 양)이 쪼개짐에 주는 비중. 클수록 여러 번 주물러야 점점 잘게 깨진다.")]
        [Range(0f, 1f)] public float fragmentKneadWeight = 0.7f;

        [Tooltip("접촉점 씬에서 남은 부분까지 채우기 시작하는 진행도(평균 섞임 / Mixed 기준값). 깨진 면적이 기준 이상일 때만 채운다.")]
        [Range(0.5f, 1f)] public float mixFillStart = 0.85f;

        [Tooltip("grip이 최대일 때 손가락 쪽이 둥글게 들어가는 정도.")]
        [Range(0f, 1f)] public float dentStrength = 0.5f;

        [Tooltip("오목한 정도가 grip을 따라가는 속도.")]
        [Min(1f)] public float dentFollowSpeed = 12f;

        // ---- 핸드트래킹 ----
        [Header("핸드트래킹: 손")]
        [Tooltip("공을 쥐는 손(장갑을 낀 손). 손끝 추적, 굽힘, 공 위치 고정, 기록, 장갑(WEART) 연결과 햅틱 출력, 에디터 가짜 손이 이 손을 따른다. 반대 손은 리셋(엄지-검지)과 캘리브레이션(엄지-중지) 핀치에 쓴다.")]
        public BallHand ballHand = BallHand.Left;

        [Header("핸드트래킹: 공")]
        [Tooltip("실물 스펀지 공의 지름(m). 가상 공의 지름과 같아야 한다. 스펀지 공을 고르는 중이라 임시로 7cm. 공 중심 계산(2b)에서 쓴다.")]
        [Range(0.03f, 0.15f)] public float ballDiameter = 0.07f;

        [Header("핸드트래킹: 손가락 끝 필터 (One Euro)")]
        [Tooltip("손가락 끝이 느리게 움직일 때의 차단 주파수(Hz). 작을수록 가만히 있을 때 덜 떨리지만 따라오는 게 늦다.")]
        [Min(0.1f)] public float fingertipMinCutoff = 1.5f;

        [Tooltip("손가락 끝이 빠를수록 차단 주파수를 올리는 정도(Hz per m/s). 클수록 빠른 움직임을 지연 없이 따라간다.")]
        [Min(0f)] public float fingertipBeta = 20f;

        [Tooltip("손가락 신뢰도가 Low일 때 느린 움직임의 차단 주파수(fingertipMinCutoff)에 곱하는 값. 작을수록 더 강하게 부드럽게 한다.")]
        [Range(0.05f, 1f)] public float fingertipLowConfidenceScale = 0.5f;

        [Header("핸드트래킹: 공 중심 계산 (Follow Hand)")]
        [Tooltip("손가락 끝 뼈가 공 표면에서 떨어져 있는 거리(m). 뼈 끝점은 손가락 살 안쪽에 있어서 공 표면에서 이만큼 바깥이다. 캘리브레이션(2c)으로 맞춘다.")]
        [Range(0f, 0.03f)] public float ballFingertipPadOffset = 0.008f;

        [Tooltip("세 손가락 끝 사이 거리가 (공 지름 + 보정) × 이 값보다 크면 공을 쥔 게 아니라고 본다(펴진 손에서 공이 튀지 않게).")]
        [Range(1f, 2f)] public float ballHoldSpanScale = 1.4f;

        [Tooltip("손가락 끝이 공을 눌러 안쪽으로 들어가면 세 점을 지나는 원이 작아지고 중심 추정이 손바닥 쪽으로 밀린다(눌림 1mm에 약 2mm). " +
                 "이 원의 반지름이 쥐는 동안의 기준(가장 컸을 때)의 이 비율보다 작아지면 중심 갱신을 멈추고 마지막 중심을 유지한다. 1에 가까울수록 일찍 멈춘다.")]
        [Range(0.7f, 1f)] public float ballCenterSqueezeTolerance = 0.96f;

        [Tooltip("중심 갱신을 멈춘 동안 새로 계산한 중심이 멈춘 중심에서 이 거리(m) 넘게 벗어나는 상태가 fingertipRejectFrames 넘게 이어지면, 눌림만으로는 설명이 안 되는 어긋남(잘못된 중심에 멈춘 경우)으로 보고 멈춤을 풀고 새 중심으로 다시 시작한다. 눌림 12mm의 밀림이 약 25mm라 그보다 크게 둔다.")]
        [Range(0.02f, 0.1f)] public float ballCenterFrozenMaxShift = 0.035f;

        [Tooltip("엄지 끝이 검지나 중지 끝에서 (공 지름 × 이 값)보다 가까우면 가려진 엄지를 엉뚱한 자리에 추정한 것으로 보고 중심 계산에서 뺀다. 공을 쥔 엄지는 맞은편에 있어서 공 지름에 가까이 떨어진다.")]
        [Range(0.2f, 0.9f)] public float ballThumbMinGapScale = 0.5f;

        [Tooltip("공 중심(손목 좌표계)의 느린 움직임 차단 주파수(Hz). 작을수록 여러 프레임을 길게 평균한다.")]
        [Min(0.1f)] public float ballCenterMinCutoff = 1f;

        [Tooltip("공 중심이 빠를수록 차단 주파수를 올리는 정도(Hz per m/s).")]
        [Min(0f)] public float ballCenterBeta = 10f;

        [Tooltip("공 중심이 이 속도(m/s)를 넘게 움직인 프레임은 튄 값으로 보고 직전 위치를 유지한다.")]
        [Min(0.1f)] public float ballCenterMaxSpeed = 1.5f;

        [Header("핸드트래킹: 누르는 세기 (침투 깊이)")]
        [Tooltip("캘리브레이션 전에 쓰는 기본값. 손가락 끝이 공 안쪽으로 이만큼(m) 들어가면 세기 1이다. 캘리브레이션을 하면 손가락마다 잰 값으로 바뀐다.")]
        [Range(0.004f, 0.04f)] public float pressureFullDepth = 0.012f;

        [Tooltip("침투가 이 깊이(m) 안이면 세기 0으로 본다. 위치 떨림이 세기로 새지 않게 하는 여유다.")]
        [Range(0f, 0.01f)] public float pressureDeadZone = 0.002f;

        [Tooltip("세기 필터의 느린 변화 차단 주파수(Hz). 작을수록 떨림이 덜 새지만 따라오는 게 늦다.")]
        [Min(0.5f)] public float pressureMinCutoff = 1.5f;

        [Tooltip("세기가 빨리 변할수록 차단 주파수를 올리는 정도. 클수록 빠르게 쥐는 것을 지연 없이 따라간다.")]
        [Min(0f)] public float pressureBeta = 2f;

        [Tooltip("세기가 이 값(0~1)보다 작게 바뀌면 무시한다. Crunch는 세기 변화량을 쌓아서 터지므로, 떨림이 쌓여 Crunch가 폭주하지 않게 한다.")]
        [Range(0f, 0.1f)] public float pressureChangeDeadband = 0.02f;

        [Tooltip("세기가 1초에 최대 이만큼(0~1) 바뀐다. 한 프레임짜리 값 튐이 세기를 확 올리지 못하게 한다.")]
        [Min(1f)] public float pressureMaxSlew = 12f;

        [Tooltip("손가락 끝이 공 표면(기준 반지름)에서 이 거리(m)보다 바깥에 있으면 공에 닿지 않은 것으로 본다(접촉점을 지운다).")]
        [Range(0.002f, 0.04f)] public float contactMargin = 0.012f;

        [Header("핸드트래킹: 캘리브레이션")]
        [Tooltip("1단계(가볍게 쥐고 가만히)를 재는 시간(초).")]
        [Min(1f)] public float calibrationLightSeconds = 3f;

        [Tooltip("2단계(꽉 쥐고 가만히)를 재는 시간(초).")]
        [Min(1f)] public float calibrationFirmSeconds = 3f;

        [Tooltip("꽉 쥘 때와 가볍게 쥘 때의 침투 차이(m)가 이보다 작으면 실패로 보고 이전 값을 유지한다.")]
        [Range(0.001f, 0.02f)] public float calibrationMinRange = 0.004f;

        [Header("핸드트래킹: 굽힘 기준 세기")]
        [Tooltip("굽힘값(0 = 편 손, 1 = 주먹)의 이 크기 안쪽 변화는 세기 0으로 본다. 굽힘 떨림이 세기로 새지 않게 하는 여유다.")]
        [Range(0f, 0.1f)] public float curlDeadZone = 0.01f;

        [Tooltip("캘리브레이션 전에 쓰는 굽힘값. 손을 편 상태.")]
        [Range(0f, 1f)] public float curlDefaultOpen = 0.2f;

        [Tooltip("캘리브레이션 전에 쓰는 굽힘값. 공을 가볍게 쥔 상태(세기 0). 사람마다 크게 달라서 캘리브레이션을 권한다. 값은 추정이다.")]
        [Range(0f, 1f)] public float curlDefaultLight = 0.45f;

        [Tooltip("캘리브레이션 전에 쓰는 굽힘값. 공을 꽉 쥔 상태(세기 1). 값은 추정이다.")]
        [Range(0f, 1f)] public float curlDefaultFirm = 0.6f;

        [Tooltip("손가락 굽힘이 (편 손 ~ 가볍게 쥠) 구간의 이 비율을 넘어야 그 손가락이 공을 쥐고 있다고 본다. 펴진 손가락이 세기를 내지 않게 한다.")]
        [Range(0f, 1f)] public float curlGripFraction = 0.5f;

        [Tooltip("굽힘값을 세기로 인정하는 손끝의 공 표면 안쪽 깊이 한계(m). 손끝이 공 표면에서 contactMargin보다 바깥이거나 이 깊이보다 안쪽(주먹 속)이면 허공에서 쥔 것으로 보고 세기를 지운다.")]
        [Range(0.005f, 0.06f)] public float curlContactMaxPenetration = 0.025f;

        [Tooltip("세 손끝 중 가장 먼 두 점의 거리가 공 지름의 이 비율보다 작으면(주먹) 공을 쥔 것이 아니라고 본다.")]
        [Range(0.2f, 1f)] public float curlMinSpanScale = 0.6f;

        [Tooltip("굽힘 캘리브레이션 0단계(손 펴고 가만히)를 재는 시간(초).")]
        [Min(1f)] public float calibrationOpenSeconds = 2f;

        [Tooltip("굽힘 캘리브레이션에서 꽉 쥘 때와 가볍게 쥘 때의 굽힘값 차이가 이보다 작으면 실패로 보고 이전 값을 유지한다.")]
        [Range(0.005f, 0.2f)] public float curlCalibrationMinRange = 0.03f;

        [Header("핸드트래킹: 왼손 핀치 제스처")]
        [Tooltip("왼손 엄지-검지 핀치를 이 시간(초) 동안 누르고 있으면 리셋한다. 누르는 동안 진행 원이 채워진다.")]
        [Min(0.2f)] public float pinchHoldSeconds = 1f;

        [Header("핸드트래킹: 튀는 값 거르기")]
        [Tooltip("손가락 끝이 손목 기준으로 한 프레임 사이에 1cm 넘게, 그리고 이 속도(m/s)를 넘게 움직인 프레임은 튄 값으로 보고 직전 위치를 유지한다(손 전체가 움직이는 것은 해당 없음). 한 프레임짜리 튐은 필터 앞의 중앙 값이 이미 없앤다.")]
        [Min(0.5f)] public float fingertipMaxSpeed = 1.5f;

        [Tooltip("두 손가락 끝이 이 거리(m)보다 가까우면 겹친 것으로 보고, 최근에 더 많이 움직인 쪽을 의심 값으로 거른다.")]
        [Min(0f)] public float fingertipMinSeparation = 0.01f;

        [Tooltip("의심 값이 이 프레임 수 넘게 계속되면 진짜 움직임으로 인정하고 새 위치에서 다시 시작한다(필터가 고착되지 않게).")]
        [Range(1, 30)] public int fingertipRejectFrames = 6;

        [Tooltip("Broken 이후 퍼짐(mixSpreadPerKnead)과 섞임(판별 주무른 양)이 쌓이는 속도 배율. 1이면 예전 속도, 0.33이면 1/3.")]
        [Range(0.05f, 1f)] public float kneadSpeedScale = 0.33f;

        [Header("균열 갈래")]
        [Tooltip("Cracked에서 첫 번째 균열(가장 센 손가락 자리) 주변으로 퍼지는 곁가지 수(0~2). 시작점에서 서로 다른 방향으로 가는 금이 늘어 2~3갈래로 보인다. 0이면 줄 하나.")]
        [Range(0, 2)] public int crackBranches = 2;

        [Tooltip("곁가지 길이: 본 균열 길이에 대한 비율.")]
        [Range(0.2f, 1f)] public float crackBranchLength = 0.6f;

        [Header("섞일수록 전체로 퍼짐")]
        [Tooltip("Broken 이후 주무를 때 세기 변화량 1당 \"공 전체로 퍼진 정도\"(0~1)가 늘어나는 양. 퍼진 정도가 올라가면 손가락에서 먼 판(윗면, 앞면 포함)도 문턱이 낮은 것부터 깨진다. 0이면 꺼진다(손가락 주변만 깨짐).")]
        [Range(0f, 0.3f)] public float mixSpreadPerKnead = 0.06f;

        [Tooltip("깨진 판이 손가락에서 멀어도 주무르는 만큼 섞이는 비율(가장 많이 움직인 손가락의 변화량 × 이 값). 0이면 손가락 근처 판만 섞인다. 공 전체가 점토와 섞인 모습이 되려면 0보다 커야 한다.")]
        [Range(0f, 1f)] public float mixSpreadKneadShare = 0.7f;

        [Header("장갑 모드: 공 위치 기준")]
        [Tooltip("Hand: Quest 손 추적의 손목(신뢰도 Low여도 사용, 끊기면 마지막 위치 유지). 쥐는 자세는 왼손 손바닥 위, 공은 손바닥 위, 엄지는 공 앞(사용자 쪽), 검지·중지는 공 뒤. Controller: 팔에 묶은 컨트롤러.")]
        public GloveAnchorMode gloveAnchorMode = GloveAnchorMode.Hand;

        [Tooltip("Hand 방식에서 손목 떨림을 줄이는 필터 차단 주파수(Hz). 낮을수록 부드럽지만 공이 늦게 따라온다.")]
        [Range(1f, 30f)] public float gloveHandSmoothingHz = 8f;

        [Tooltip("Hand 방식에서 트리거를 누르면 공이 붙는 자리: 손목에서 손바닥 중앙(가운뎃손가락 밑마디) 쪽으로 이만큼(m). 손바닥 위 자세 기준이다.")]
        [Range(0f, 0.12f)] public float gloveHandPalmForward = 0.10f;

        [Tooltip("Hand 방식에서 공이 붙는 자리의 높이: 손바닥 위(월드 위쪽)로 공 반지름에 더하는 값(m). 0이면 공 아랫면이 손바닥 높이에 닿는다. 음수면 손바닥에 파묻힌다.")]
        [Range(-0.03f, 0.05f)] public float gloveHandPalmLift = 0f;

        [Header("장갑 모드: 가상 공")]
        [Tooltip("화면에 그리는 가상 공 지름(m)의 기본값. 진짜 공(ballDiameter)보다 크게 해서 진짜 공이 가상 공 밖으로 비치지 않게 한다(기본 7.5cm).")]
        [Range(0.03f, 0.15f)] public float virtualBallDiameter = 0.075f;

        [Tooltip("Quest에서 오른손 옆 그립 + 스틱 좌우로 지름을 바꿀 때 한 번에 바꾸는 크기(m). 정한 값은 PlayerPrefs에 저장되어 Virtual Ball Diameter보다 우선한다.")]
        [Range(0.001f, 0.01f)] public float gloveDiameterStep = 0.005f;

        [Tooltip("Depth API 가림 여유(m): 가상 공 표면보다 이만큼 이상 앞에 있는 실제 물체만 공을 가린다. 진짜 공 표면이 가상 공을 흐리게 가리는 것을 막는다.")]
        [Range(0f, 0.1f)] public float depthOcclusionMargin = 0.03f;

        [Tooltip("오른쪽 스틱으로 공 위치를 미세 조정하는 속도(m/s). 스틱을 끝까지 밀었을 때 값이다(0.015 = 초당 15mm).")]
        [Range(0.002f, 0.05f)] public float gloveNudgeSpeed = 0.015f;

        [Header("장갑 모드: 접촉 자리와 세기")]
        [Tooltip("엄지가 닿는 자리(공 로컬 방향). 공은 위치 맞추기 순간의 머리 방향(-z = 사용자 쪽)을 기준으로 손목(또는 컨트롤러)과 같이 돈다. 엄지는 공 앞쪽 위(사용자 눈에 보이는 윗면 쪽). y가 클수록 윗면에 가깝다(손바닥 위 자세에서 위에서 내려다본다).")]
        public Vector3 gloveThumbDirection = new Vector3(0f, 0.8f, -0.6f);

        [Tooltip("검지가 닿는 자리(공 로컬 방향). 검지와 중지는 공 뒤쪽 위(윗면 쪽).")]
        public Vector3 gloveIndexDirection = new Vector3(0.35f, 0.8f, 0.5f);

        [Tooltip("중지가 닿는 자리(공 로컬 방향).")]
        public Vector3 gloveMiddleDirection = new Vector3(-0.35f, 0.8f, 0.5f);

        [Tooltip("장갑 모드: 리셋한 뒤 이 시간(초) 동안만 입력을 무시하고 그 뒤에는 바로 진행한다. 공을 계속 쥐고 있어서 손을 풀 때까지 기다리면 영원히 안 깨진다.")]
        [Range(0.2f, 5f)] public float gloveResetIgnoreSeconds = 1.5f;

        [Tooltip("허공 주먹 기준: 장갑 세기 캘리브레이션의 \"꽉 쥐기\" Closure보다 이만큼 이상 클 때만 공 없는 주먹으로 보고 그 손가락의 세기를 0으로 한다. 캘리브레이션 전에는 허공 주먹 판정을 하지 않는다.")]
        [Range(0.02f, 0.5f)] public float gloveAirFistMargin = 0.1f;

        [Tooltip("장갑 굽힘 캘리브레이션을 안 했을 때 쓰는 값: 가볍게 쥘 때의 Closure. 세기 0.3에 해당한다.")]
        [Range(0.05f, 0.95f)] public float gloveDefaultLight = 0.35f;

        [Tooltip("장갑 굽힘 캘리브레이션을 안 했을 때 쓰는 값: 꽉 쥘 때의 Closure. 세기 1에 해당한다.")]
        [Range(0.05f, 0.95f)] public float gloveDefaultFirm = 0.65f;

        [Tooltip("장갑 굽힘 캘리브레이션에서 가볍게 쥐는 시간과 꽉 쥐는 시간(초).")]
        [Min(1f)] public float gloveCalibrationSeconds = 3f;

        [Tooltip("Closure 값을 부드럽게 하는 시간(초, 지수 필터의 시간 상수). 이 값으로 부드럽게 한 Closure를 세기와 주무르기 계산에 쓴다.")]
        [Range(0.02f, 0.6f)] public float gloveSmoothSeconds = 0.2f;

        [Tooltip("떨림 무시 구간: 부드럽게 한 Closure가 마지막으로 인정한 값에서 이 값 미만으로 움직이면 변화로 세지 않는다(손가락별). 넘으면 넘은 만큼만 따라간다. 주무르기(섞임)와 Crunch 모두 이 값을 거친 세기로 계산한다.")]
        [Range(0f, 0.2f)] public float gloveJitterDeadZone = 0.05f;

        [Tooltip("트리거로 공을 붙인 직후(ALIGN → FOLLOW) 이 시간(초) 동안은 장갑 입력을 무시한다.")]
        [Range(0f, 5f)] public float gloveAttachIgnoreSeconds = 1.5f;
    }
}
