using System.Collections;
using UnityEngine;
using WaxBall;
using WeArt.Components;
using WeArt.Core;
using Texture = WeArt.Core.Texture;

namespace WaxHaptics
{
    public enum HapticFinger { Thumb = 0, Index = 1, Middle = 2 }

    /// <summary>
    /// 왁뿌볼 햅틱 출력 담당. WEART SDK 호출은 전부 이 파일 안에서만 한다.
    /// 흐름: 쥐는 순간부터 단단함(일정한 Force + "톡") → 세게 쥘수록 "틱..틱" 균열 조짐
    ///       → 파삭(센 연타와 동시에 저항이 확 풀림 = 쑥 꺼짐) → 깨진 뒤 손가락별 바삭.
    /// </summary>
    public class WaxHapticsPlayer : MonoBehaviour
    {
        [Header("장갑")]
        [Tooltip("어느 손에 낀 장갑에 출력할지는 WaxBallTuning의 Ball Hand를 따른다. 설정 파일이 비어 있으면 아래 Hand Side를 쓴다.")]
        [SerializeField] private WaxBallTuning tuning;
        [SerializeField] private HandSideFlags handSide = HandSideFlags.Left;
        [Tooltip("비워 두면 실행할 때 손가락별 WeArtHapticObject를 자동으로 만든다")]
        [SerializeField] private WeArtHapticObject thumb;
        [SerializeField] private WeArtHapticObject index;
        [SerializeField] private WeArtHapticObject middle;

        [Header("★ 12/17 Quest 피드백 반영 (이 칸이 우선)")]
        [Tooltip("① 쥐는 동안 껍질 저항. 너무 세면 손가락이 덜 굽혀져서 깨짐이 늦게 온다")]
        [Range(0f, 1f)] public float hardForce = 0.5f;
        [Tooltip("① 깨지기 직전(Cracked→Broken 사이) 저항을 여기까지 줄여서 손가락이 바로 굽혀지게 함 → 깨짐 딜레이 감소")]
        [Range(0f, 1f)] public float hardForceNearBreak = 0.15f;
        [Tooltip("③ 깨질 때 연타 횟수 (\"빡빡빡빡빡\")")]
        [Range(1, 10)] public int breakPulses = 5;
        [Tooltip("③ 연타 한 번 길이(초)")]
        [Range(0.02f, 0.3f)] public float breakPulseLen = 0.08f;
        [Tooltip("③ 연타 사이 쉬는 시간(초)")]
        [Range(0f, 0.2f)] public float breakPulseGap = 0.04f;
        [Tooltip("③ 소리 \"와르르\" 모양: 첫 연타가 제일 세고 마지막 연타는 이 배율까지 약해짐")]
        [Range(0f, 1f)] public float breakEndScale = 0.4f;
        [Tooltip("③ 연타 간격이 한 번마다 이만큼(초) 늘어남 → \"빡! 빡 빡 . 빡 . . 빡\"")]
        [Range(0f, 0.1f)] public float breakGapGrow = 0.03f;
        [Tooltip("④ 주무를 때 잘게 단계: 소리 \"바삭\"처럼 한 번만, 이 길이(초)")]
        [Range(0.02f, 0.3f)] public float kneadFineSec = 0.06f;
        [Tooltip("④ 주무를 때 말랑 단계 한 번 길이(초)")]
        [Range(0.05f, 0.5f)] public float kneadSoftSec = 0.2f;
        [Tooltip("② 금 갈 때(Cracked) 소리 \"딱\"과 같이 오는 진동 한 번. 0이면 끔")]
        [Range(0f, 100f)] public float crackClickVolume = 80f;
        [Range(0.02f, 0.2f)] public float crackClickLen = 0.06f;
        [Tooltip("④ 주무를 때 진동 최소 세기 (0~100). 처음엔 확실히 느껴지게")]
        [Range(0f, 100f)] public float kneadMinVolume = 50f;
        [Tooltip("④ 다 섞였을 때 세기 배율. 섞임 0→1 동안 1 → 이 값으로 점점 줄어듦")]
        [Range(0f, 1f)] public float kneadEndScale = 0.35f;

        [Header("① 쥐기 시작: 단단한 껍질")]
        [Tooltip("껍질의 단단함. 쥐는 동안 이 힘으로 일정하게 버틴다")]
        [HideInInspector] public float shellMaxForce = 0.8f; // 사용 안 함 → hardForce
        [Tooltip("이 grip부터 껍질에 닿은 것으로 본다 (팀 상태머신 Pressed 기준)")]
        [Range(0f, 1f)] public float pressStartGrip = 0.15f;
        [Tooltip("끄면 껍질 저항(Force)을 안 쓰고 진짜 공의 저항에만 맡긴다")]
        public bool useShellForce = true;
        [Tooltip("껍질에 처음 닿을 때 한 번 \"톡\" (기본 꺼짐)")]
        public bool useContactTick = false;
        public TextureType contactTexture = TextureType.Click;
        [Range(0f, 100f)] public float contactVolume = 60f;
        [Range(0.02f, 0.2f)] public float contactSec = 0.04f;

        [Header("② 버티는 중: 균열 조짐 (틱..틱)")]
        [Tooltip("기본 꺼짐. 켜면 깨지기 전 틱..틱 균열 조짐")]
        public bool useCreak = false;
        [Tooltip("이 grip부터 틱 소리가 나기 시작 (팀 상태머신 Cracked 기준)")]
        [Range(0f, 1f)] public float crackStartGrip = 0.55f;
        [Tooltip("깨지는 grip (팀 상태머신 Broken 기준). 여기 가까울수록 틱이 빨라짐")]
        [Range(0f, 1f)] public float breakGrip = 0.85f;
        public TextureType creakTexture = TextureType.SoftClick;
        [Range(0f, 100f)] public float creakVolume = 40f;
        [Range(0.02f, 0.2f)] public float creakSec = 0.03f;
        [Tooltip("균열 시작할 때 틱 간격(초)")]
        [Range(0.05f, 1f)] public float creakSlowInterval = 0.45f;
        [Tooltip("깨지기 직전 틱 간격(초)")]
        [Range(0.02f, 0.5f)] public float creakFastInterval = 0.08f;

        [Header("③ 파삭: 깨지는 순간")]
        public TextureType breakTexture = TextureType.Click;
        [Range(0f, 100f)] public float breakVolume = 100f;
        [Tooltip("파삭 연타 횟수 (\"딱-딱-딱\")")]
        [HideInInspector] public int breakPulseCount = 2; // 사용 안 함 → breakPulses
        [Tooltip("연타 한 번의 길이(초)")]
        [HideInInspector] public float breakPulseSec = 0.08f; // 사용 안 함 → breakPulseLen
        [Tooltip("연타 사이 쉬는 시간(초)")]
        [HideInInspector] public float breakGapSec = 0.03f; // 사용 안 함 → breakPulseGap
        [Tooltip("파삭과 동시에 저항을 0까지 빼는 시간(초). 짧을수록 '쑥' 꺼지는 느낌")]
        [Range(0f, 1f)] public float forceReleaseSec = 0f;

        [Header("④ 섞이는 중: 주무를 때 (섞임 진행도 0→1에 따라 바뀜)")]
        [Tooltip("막 깨졌을 때: 굵은 껍질 조각")]
        public TextureType crunchTexture = TextureType.CrushedRock;
        [Tooltip("섞이는 중: 잘게 부서진 조각")]
        public TextureType fineTexture = TextureType.Granite;
        [Tooltip("거의 다 섞임: 말랑한 왁스")]
        public TextureType softTexture = TextureType.ProfiledRubber;
        [Tooltip("이 진행도부터 잘게 부서진 느낌")]
        [Range(0f, 1f)] public float fineFrom = 0.35f;
        [Tooltip("이 진행도부터 말랑한 느낌")]
        [Range(0f, 1f)] public float softFrom = 0.75f;
        [Range(0f, 100f)] public float crunchMinVolume = 20f;
        [Range(0f, 100f)] public float crunchMaxVolume = 100f;
        [Tooltip("다 섞였을 때 세기 배율 (처음 대비)")]
        [Range(0f, 1f)] public float softVolumeScale = 0.3f;
        [Tooltip("막 깨졌을 때 한 번 진동 길이(초)")]
        [Range(0.02f, 0.5f)] public float crunchBurstSec = 0.06f;
        [Tooltip("다 섞였을 때 한 번 진동 길이(초) - 길수록 뭉개지는 느낌")]
        [Range(0.02f, 0.5f)] public float softBurstSec = 0.12f;
        [Header("④-2 단계별 리듬 (주무를 때 느낌 차이를 크게)")]
        [Tooltip("굵은 바삭: 한 번 '탁' 길이(초)")]
        [Range(0.02f, 0.3f)] public float coarsePulseSec = 0.09f;
        [Tooltip("잘게: '타다닥' 몇 번")]
        [Range(1, 6)] public int finePulseCount = 3;
        [Tooltip("잘게: 한 번 길이(초)")]
        [Range(0.01f, 0.1f)] public float finePulseSec = 0.02f;
        [Tooltip("잘게: 사이 쉬는 시간(초)")]
        [Range(0.01f, 0.1f)] public float fineGapSec = 0.02f;
        [Tooltip("잘게: 세기 배율")]
        [HideInInspector] public float fineVolumeScale = 0.7f; // 사용 안 함 → kneadEndScale
        [Tooltip("말랑: 길게 '우웅' 길이(초)")]
        [Range(0.1f, 1f)] public float softLongSec = 0.35f;

        [Header("④-3 깨진 뒤 ~ 다 섞일 때까지 손끝 저항")]
        [Tooltip("깨진 직후 남는 약한 저항 ('덜 말랑'). 섞일수록 0으로 줄어든다")]
        [Range(0f, 1f)] public float brokenFirmForce = 0.3f;
        [Tooltip("다 섞여도 쥐고 있는 동안 남는 최소 저항")]
        [Range(0f, 1f)] public float brokenMinForce = 0.1f;
        [Tooltip("말랑 단계(Soft From 이후) 진동 세기 배율 - 아주 약하게")]
        [HideInInspector] public float softEndVolumeScale = 0.3f; // 사용 안 함 → kneadEndScale
        [Tooltip("켜면 다 섞인 뒤(100%)에는 진동을 끔. 끄면 주무르는 동안 말랑 진동이 계속 남")]
        public bool silentWhenMixed = false;
        [Tooltip("깨진 뒤 손끝에 남기는 약한 저항 (0이면 없음)")]
        [Range(0f, 1f)] public float afterBreakForce = 0f;

        [Header("⑤ 다 섞인 뒤: 점토")]
        public TextureType mixTexture = TextureType.ProfiledRubber;
        [Range(0f, 100f)] public float mixVolume = 30f;

        public float CurrentForce { get; private set; }
        public bool MixOn { get; private set; }
        public bool Holding { get; private set; }
        /// <summary>섞임 진행도 0(막 깨짐) ~ 1(다 섞임)</summary>
        public float MixProgress { get; private set; }
        public string MixStage => MixProgress >= 1f ? "MIXED" : MixProgress >= softFrom ? "SOFT" : MixProgress >= fineFrom ? "FINE" : "COARSE";

        private WeArtHapticObject[] _fingers;
        private readonly Coroutine[] _bursts = new Coroutine[3];
        private Coroutine _breakRoutine;
        private bool _forceSentOnce;
        private Coroutine _releaseRoutine;
        private float _nextCreakTime;

        private void Awake()
        {
            if (tuning != null) handSide = tuning.ballHand == BallHand.Left ? HandSideFlags.Left : HandSideFlags.Right;
            if (!thumb) thumb = CreateFinger("Haptic_Thumb", ActuationPointFlags.Thumb);
            if (!index) index = CreateFinger("Haptic_Index", ActuationPointFlags.Index);
            if (!middle) middle = CreateFinger("Haptic_Middle", ActuationPointFlags.Middle);
            _fingers = new[] { thumb, index, middle };
        }

        private WeArtHapticObject CreateFinger(string objName, ActuationPointFlags point)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            var h = go.AddComponent<WeArtHapticObject>();
            h.HandSides = handSide;
            h.ActuationPoints = point;
            return h;
        }

        // ---------- ①② 쥐기 ----------

        /// <summary>
        /// 깨지기 전 매 프레임 호출. grip(0~1)에 따라
        /// 닿는 순간 "톡" + 일정한 단단함, 균열 구간에서는 점점 빨라지는 "틱".
        /// </summary>
        public void SetPressByGrip(float grip)
        {
            bool holding = grip >= pressStartGrip;

            if (holding && !Holding)
            {
                // 껍질에 처음 닿음: 바로 단단하게 + "톡"
                if (useContactTick)
                    for (int i = 0; i < 3; i++) StartBurst(i, contactTexture, contactVolume, contactSec);
                _nextCreakTime = 0f;
            }
            Holding = holding;

            // 저항은 두 단계로만 바꾼다(매 프레임 조금씩 바꾸면 장갑에 명령이 몰려 진동이 늦게 온다)
            SetHold(holding, grip >= crackStartGrip);

            if (holding && useCreak && grip >= crackStartGrip && Time.time >= _nextCreakTime)
            {
                float t = Mathf.InverseLerp(crackStartGrip, breakGrip, grip);
                float interval = Mathf.Lerp(creakSlowInterval, creakFastInterval, t);
                _nextCreakTime = Time.time + interval * Random.Range(0.7f, 1.3f);
                StartBurst(Random.Range(0, 3), creakTexture, creakVolume, creakSec);
            }
        }

        /// <summary>
        /// 깨지기 전 저항. 상태머신 상태로 바로 부른다 (Pressed 이상 = holding, Cracked = nearBreak).
        /// 화면·소리와 같은 순간에 바뀌고, 값이 두 개뿐이라 장갑에 명령이 몰리지 않는다.
        /// </summary>
        public void SetHold(bool holding, bool nearBreak)
        {
            if (_breakRoutine != null || _releaseRoutine != null) return;
            Holding = holding;
            SetForceAll(holding && useShellForce ? (nearBreak ? hardForceNearBreak : hardForce) : 0f);
        }

        /// <summary>금이 갈 때(Cracked 진입): 소리 "딱"·균열 화면과 같은 순간에 짧게 한 번.</summary>
        public void PlayCrack()
        {
            if (crackClickVolume <= 0f || _breakRoutine != null) return;
            for (int i = 0; i < 3; i++) StartPattern(i, breakTexture, crackClickVolume, crackClickLen, 1, 0f);
        }

        public void SetForceAll(float value)
        {
            value = Mathf.Round(Mathf.Clamp01(value) * 20f) / 20f; // 0.05 단위로 끊어서 메시지 폭주 방지
            if (_fingers != null && Mathf.Approximately(value, CurrentForce) && _forceSentOnce) return; // 같은 값이면 안 보냄
            _forceSentOnce = true;
            CurrentForce = value;
            foreach (var h in _fingers)
            {
                h.EnablingActuating(true);
                var f = h.Force;
                f.Value = value;
                f.Active = value > 0f;
                h.Force = f;
            }
        }

        // ---------- ③ 파삭 ----------

        /// <summary>깨지는 순간: 센 연타와 동시에 저항을 확 뺀다 (버티던 게 쑥 꺼지는 느낌).</summary>
        public void PlayBreak()
        {
            for (int i = 0; i < 3; i++)
            {
                if (_bursts[i] != null) StopCoroutine(_bursts[i]);
                _bursts[i] = null;
            }
            if (_breakRoutine != null) StopCoroutine(_breakRoutine);
            if (_releaseRoutine != null) StopCoroutine(_releaseRoutine);
            Holding = false;
            _releaseRoutine = StartCoroutine(ReleaseForce());
            _breakRoutine = StartCoroutine(BreakRoutine());
        }

        private IEnumerator ReleaseForce()
        {
            float start = CurrentForce;
            if (forceReleaseSec > 0f && start > 0f)
            {
                for (float t = 0f; t < forceReleaseSec; t += Time.deltaTime)
                {
                    SetForceAll(Mathf.Lerp(start, 0f, t / forceReleaseSec));
                    yield return null;
                }
            }
            SetForceAll(0f);
            _releaseRoutine = null;
        }

        private IEnumerator BreakRoutine()
        {
            for (int p = 0; p < breakPulses; p++)
            {
                float k = breakPulses > 1 ? (float)p / (breakPulses - 1) : 0f;
                float vol = breakVolume * Mathf.Lerp(1f, breakEndScale, k);           // 첫 번째가 제일 셈 (소리 시작과 같은 순간)
                foreach (var h in _fingers) SetTexture(h, true, breakTexture, vol);
                yield return new WaitForSeconds(breakPulseLen);
                foreach (var h in _fingers) SetTexture(h, false, breakTexture, vol);
                if (p < breakPulses - 1) yield return new WaitForSeconds(breakPulseGap + breakGapGrow * p); // 뒤로 갈수록 간격이 넓어짐
            }
            if (MixOn) foreach (var h in _fingers) SetTexture(h, true, mixTexture, mixVolume);
            _breakRoutine = null;
        }

        // ---------- ④ 바삭 ----------

        /// <summary>섞임 진행도(0~1)를 갱신. 팀 상태머신의 MixProgress를 그대로 넣으면 된다.</summary>
        public void SetMixProgress(float progress, bool touching = true)
        {
            MixProgress = Mathf.Clamp01(progress);
            if (_releaseRoutine != null || _breakRoutine != null || Holding) return; // 파삭(쑥 꺼짐) 끝난 뒤부터
            float top = Mathf.Max(brokenFirmForce, afterBreakForce);
            // 섞임에 따라 3단계로만 바꿈 (연속으로 바꾸면 명령이 몰려 진동이 소리보다 늦어진다)
            float firm = MixProgress < fineFrom ? top : MixProgress < softFrom ? (top + brokenMinForce) * 0.5f : brokenMinForce;
            SetForceAll(touching ? firm : 0f);
        }

        /// <summary>
        /// 주무를 때 해당 손가락만 짧게. strength(0~1)가 세기.
        /// 섞임 진행도에 따라 굵은 바삭 → 잘게 부서짐 → 말랑으로, 세기는 약해지고 길이는 길어진다.
        /// </summary>
        public void PlayCrunch(HapticFinger finger, float strength)
        {
            if (_breakRoutine != null) return; // 파삭 연타 중에는 주무름 진동이 끼어들어 연타를 끊지 않게
            float p = MixProgress;
            float baseVol = Mathf.Lerp(kneadMinVolume, crunchMaxVolume, Mathf.Clamp01(strength))
                            * Mathf.Lerp(1f, kneadEndScale, p);                              // 주무를수록 점점 약해짐 (단계 바뀔 때 뚝 끊기지 않게)
            int i = (int)finger;
            if (p >= 1f && silentWhenMixed) return;                                                    // 다 섞임: 진동 없음 (공 자체가 말랑)
            if (p >= softFrom)
                StartPattern(i, softTexture, baseVol, kneadSoftSec, 1, 0f);      // 말랑: 한 번, 조금 길게
            else if (p >= fineFrom)
                StartPattern(i, fineTexture, baseVol, kneadFineSec, 1, 0f);      // 잘게: 소리 "바삭"처럼 한 번
            else
                StartPattern(i, crunchTexture, baseVol, coarsePulseSec, 1, 0f);                        // 굵게: 센 "탁"
        }

        private void StartBurst(int i, TextureType type, float volume, float sec) => StartPattern(i, type, volume, sec, 1, 0f);

        private void StartPattern(int i, TextureType type, float volume, float sec, int count, float gap)
        {
            if (_bursts[i] != null) StopCoroutine(_bursts[i]);
            if (_fingers[i].Texture.Active) SetTexture(_fingers[i], false, type, volume); // 다시 시작되게 끊었다 켬
            _bursts[i] = StartCoroutine(Pattern(i, type, volume, sec, count, gap));
        }

        private IEnumerator Pattern(int i, TextureType type, float volume, float sec, int count, float gap)
        {
            for (int k = 0; k < count; k++)
            {
                SetTexture(_fingers[i], true, type, volume);
                yield return new WaitForSeconds(sec);
                SetTexture(_fingers[i], false, type, volume);
                if (k < count - 1 && gap > 0f) yield return new WaitForSeconds(gap);
            }
            if (MixOn) SetTexture(_fingers[i], true, mixTexture, mixVolume);
            _bursts[i] = null;
        }

        // ---------- ⑤ 연속 진동 ----------

        /// <summary>다 섞인 뒤 말랑한 점토 느낌을 켜고 끈다.</summary>
        public void SetMix(bool on)
        {
            MixOn = on;
            foreach (var h in _fingers) SetTexture(h, on, mixTexture, mixVolume);
        }

        /// <summary>테스트용: 원하는 진동을 세 손가락에 계속 튼다.</summary>
        public void PlayContinuous(TextureType type, float volume)
        {
            foreach (var h in _fingers) SetTexture(h, true, type, volume);
        }

        public void StopTexture()
        {
            MixOn = false;
            foreach (var h in _fingers) SetTexture(h, false, h.Texture.TextureType, h.Texture.Volume);
        }

        /// <summary>모든 출력 정지 (리셋 때).</summary>
        public void StopAll()
        {
            if (_breakRoutine != null) StopCoroutine(_breakRoutine);
            if (_releaseRoutine != null) StopCoroutine(_releaseRoutine);
            _breakRoutine = null;
            _releaseRoutine = null;
            for (int i = 0; i < 3; i++)
            {
                if (_bursts[i] != null) StopCoroutine(_bursts[i]);
                _bursts[i] = null;
            }
            Holding = false;
            MixProgress = 0f;
            if (_fingers == null) return;
            SetForceAll(0f);
            StopTexture();
        }

        private static void SetTexture(WeArtHapticObject h, bool on, TextureType type, float volume)
        {
            h.EnablingActuating(true);
            var t = h.Texture;
            t.TextureType = type;
            t.Volume = volume;
            t.ForcedVelocity = true; // 손을 안 움직여도 진동이 나게
            t.Active = on;
            h.Texture = t;
        }

        private void OnDisable()
        {
            if (WeArtController.Instance != null) StopAll();
        }
    }
}
