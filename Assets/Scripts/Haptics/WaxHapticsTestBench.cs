using System;
using UnityEngine;
using WeArt.Components;
using WeArt.Core;

namespace WaxHaptics
{
    /// <summary>
    /// 장갑 튜닝용 테스트 화면. 왁뿌 5단계를 그대로 흉내 낸다.
    /// 1 쥐기(딱딱) → 2 약하게 주무름(안 깨짐) → 3 임계점에서 파삭 → 4 주무를수록 섞임(굵은→잘게→말랑) → 5 다 섞임.
    /// H = 손 모드(장갑 굽힘으로 쥐기) / 키 모드(G, K). 팀 상태머신의 Pressed/Broken/MixProgress 흐름을 흉내 낸 것.
    /// </summary>
    [RequireComponent(typeof(WaxHapticsPlayer))]
    public class WaxHapticsTestBench : MonoBehaviour
    {
        [Tooltip("켜면 시작부터 손 모드(장갑 굽힘으로 진행). H로 바꿀 수 있음")]
        public bool startInHandMode = true;

        [Header("키 모드")]
        public float gripSpeed = 0.35f;     // G 누를 때 초당 grip 증가
        public float keyMixPerSec = 0.15f;  // K 누를 때 초당 섞임 증가

        [Header("깨짐 / 섞임")]
        public float breakAtGrip = 0.85f;   // 팀 상태머신 Broken 기준과 같게
        [Tooltip("다 섞이려면 손가락 굽힘을 총 얼마나 움직여야 하나 (세 손가락 합)")]
        public float kneadAmountToMix = 6f;
        [Tooltip("떨림 무시 구간: 손가락 굽힘이 마지막 인정 값에서 이만큼 안 움직이면 주무름으로 안 셈 (팀 GloveGrip의 gloveJitterDeadZone과 같은 방식)")]
        public float jitterDeadZone = 0.05f;
        [Tooltip("한 손가락이 이만큼 움직일 때마다 바삭 한 번")]
        public float crunchStep = 0.06f;
        [Tooltip("손가락별 바삭 최소 간격(초)")]
        public float crunchMinInterval = 0.1f;

        private WaxHapticsPlayer _p;
        private WaxGripFromGlove _glove;
        private bool _handMode;
        private float _grip;
        private bool _broken;
        private float _mix;
        private float _strength = 0.6f;
        private bool _audition;
        private int _auditionIdx;
        private float _nextKnead;
        private string _last = "-";
        private TextureType[] _all;

        private readonly float[] _lastClosure = new float[3];
        private readonly float[] _acc = new float[3];
        private readonly float[] _lastCrunch = new float[3];

        private void Awake()
        {
            _p = GetComponent<WaxHapticsPlayer>();
            _glove = GetComponent<WaxGripFromGlove>();
            if (!_glove) _glove = gameObject.AddComponent<WaxGripFromGlove>();
            _all = (TextureType[])Enum.GetValues(typeof(TextureType));
            _handMode = startInHandMode;
        }

        private void Update()
        {
            // ---- 모드 / 손 맞추기 ----
            if (Input.GetKeyDown(KeyCode.H)) { _handMode = !_handMode; ResetAll(); _last = _handMode ? "HAND mode" : "KEY mode (G/K)"; }
            if (Input.GetKeyDown(KeyCode.O)) { _glove.CaptureOpen(); _last = $"open = {_glove.openClosure:0.00}"; }
            if (Input.GetKeyDown(KeyCode.P)) { _glove.CaptureSqueeze(); _last = $"squeeze = {_glove.squeezeClosure:0.00}"; }
            if (Input.GetKeyDown(KeyCode.R)) { ResetAll(); _last = "RESET"; }
            if (Input.GetKeyDown(KeyCode.L) && WeArtController.Instance != null) { WeArtController.Instance.StartDeviceAndCalibration(); _last = "CALIBRATING... open hand, hold still 3s"; }
            if (Input.GetKeyDown(KeyCode.X)) { _audition = false; _p.StopAll(); _last = "STOP"; }

            float[] closure = { _glove.ThumbClosure, _glove.IndexClosure, _glove.MiddleClosure };

            if (!_broken)
            {
                // ---- 1~3: 쥐기 → 임계점에서 파삭 ----
                if (_handMode) _grip = _glove.Grip01;
                else _grip = Mathf.Clamp01(_grip + (Input.GetKey(KeyCode.G) ? gripSpeed : -gripSpeed * 1.5f) * Time.deltaTime);

                _p.SetPressByGrip(_grip);
                if (_grip >= breakAtGrip)
                {
                    _broken = true;
                    _p.PlayBreak();
                    _last = "BREAK";
                    for (int i = 0; i < 3; i++) { _lastClosure[i] = closure[i]; _acc[i] = 0; }
                }
            }
            else
            {
                // ---- 4~5: 주무르기 → 섞임 ----
                if (_handMode)
                {
                    float total = 0f;
                    for (int i = 0; i < 3; i++)
                    {
                        float raw = closure[i] - _lastClosure[i];
                        if (Mathf.Abs(raw) > 0.5f) { _lastClosure[i] = closure[i]; continue; } // 한 프레임에 값이 확 튐(장갑 값 끊김) → 주무름으로 안 셈
                        if (Mathf.Abs(raw) < jitterDeadZone) continue;           // 떨림은 무시 (손이 멈추면 진동도 멈춤)
                        float d = Mathf.Abs(raw) - jitterDeadZone;               // 넘은 만큼만 따라감
                        _lastClosure[i] += Mathf.Sign(raw) * d;
                        total += d;
                        _acc[i] += d;
                        if (_acc[i] >= crunchStep && Time.time - _lastCrunch[i] >= crunchMinInterval)
                        {
                            float speed = d / Mathf.Max(Time.deltaTime, 0.001f);
                            _p.PlayCrunch((HapticFinger)i, Mathf.Clamp01(0.3f + speed * 0.5f));
                            _acc[i] = 0f;
                            _lastCrunch[i] = Time.time;
                        }
                    }
                    _mix = Mathf.Clamp01(_mix + total / Mathf.Max(0.1f, kneadAmountToMix));
                }
                else if (Input.GetKey(KeyCode.K))
                {
                    _mix = Mathf.Clamp01(_mix + keyMixPerSec * Time.deltaTime);
                    if (Time.time >= _nextKnead)
                    {
                        _nextKnead = Time.time + 0.12f * UnityEngine.Random.Range(0.6f, 1.4f);
                        _p.PlayCrunch((HapticFinger)UnityEngine.Random.Range(0, 3), Mathf.Clamp01(_strength * UnityEngine.Random.Range(0.6f, 1.2f)));
                    }
                }
                _p.SetMixProgress(_mix, !_handMode || _glove.Grip01 > 0.05f);
            }

            // ---- 손가락별 한 번 (키) ----
            if (Input.GetKeyDown(KeyCode.Alpha1)) Crunch(HapticFinger.Thumb);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Crunch(HapticFinger.Index);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Crunch(HapticFinger.Middle);
            if (Input.GetKeyDown(KeyCode.B)) { _p.PlayBreak(); _last = "BREAK (manual)"; }

            // ---- 튜닝 ----
            if (Input.GetKeyDown(KeyCode.LeftBracket)) _p.hardForce = Mathf.Max(0f, _p.hardForce - 0.1f);
            if (Input.GetKeyDown(KeyCode.RightBracket)) _p.hardForce = Mathf.Min(1f, _p.hardForce + 0.1f);
            if (Input.GetKeyDown(KeyCode.Alpha4)) _p.breakPulses = Mathf.Max(1, _p.breakPulses - 1);
            if (Input.GetKeyDown(KeyCode.Alpha5)) _p.breakPulses = Mathf.Min(10, _p.breakPulses + 1);
            if (Input.GetKeyDown(KeyCode.Alpha6)) _p.breakPulseLen = Mathf.Max(0.02f, _p.breakPulseLen - 0.01f);
            if (Input.GetKeyDown(KeyCode.Alpha7)) _p.breakPulseLen = Mathf.Min(0.3f, _p.breakPulseLen + 0.01f);
            if (Input.GetKeyDown(KeyCode.Minus)) kneadAmountToMix = Mathf.Max(0.5f, kneadAmountToMix - 0.5f);
            if (Input.GetKeyDown(KeyCode.Equals)) kneadAmountToMix = Mathf.Min(10f, kneadAmountToMix + 0.5f);
            if (Input.GetKeyDown(KeyCode.Q)) _strength = Mathf.Clamp01(_strength - 0.1f);
            if (Input.GetKeyDown(KeyCode.E)) _strength = Mathf.Clamp01(_strength + 0.1f);
            if (Input.GetKeyDown(KeyCode.F)) { _p.useShellForce = !_p.useShellForce; _last = "shell force " + (_p.useShellForce ? "ON" : "OFF"); }

            // ---- 진동 종류 둘러보기 ----
            if (Input.GetKeyDown(KeyCode.RightArrow)) Step(1);
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Step(-1);
            if (Input.GetKeyDown(KeyCode.T))
            {
                _audition = !_audition;
                if (_audition) _p.PlayContinuous(_all[_auditionIdx], _strength * 100f);
                else _p.StopTexture();
            }
            if (Input.GetKeyDown(KeyCode.V)) { _p.breakTexture = _all[_auditionIdx]; _last = "break <- " + _all[_auditionIdx]; }
            if (Input.GetKeyDown(KeyCode.C)) { _p.crunchTexture = _all[_auditionIdx]; _last = "coarse <- " + _all[_auditionIdx]; }
            if (Input.GetKeyDown(KeyCode.N)) { _p.fineTexture = _all[_auditionIdx]; _last = "fine <- " + _all[_auditionIdx]; }
            if (Input.GetKeyDown(KeyCode.M)) { _p.softTexture = _all[_auditionIdx]; _last = "soft <- " + _all[_auditionIdx]; }
        }

        private void ResetAll()
        {
            _grip = 0; _broken = false; _mix = 0; _audition = false;
            for (int i = 0; i < 3; i++) { _acc[i] = 0; _lastCrunch[i] = 0; }
            _p.StopAll();
        }

        private void Crunch(HapticFinger f)
        {
            _p.PlayCrunch(f, _strength);
            _last = $"crunch {f} {_strength:0.0}";
        }

        private void Step(int dir)
        {
            _auditionIdx = (_auditionIdx + dir + _all.Length) % _all.Length;
            if (_audition) _p.PlayContinuous(_all[_auditionIdx], _strength * 100f);
        }

        private string Stage()
        {
            if (!_broken) return _grip < _p.pressStartGrip ? "0 not holding" : "1-2 holding (hard, not broken)";
            return _mix >= 1f ? "5 mixed (soft)" : $"4 mixing - {_p.MixStage}";
        }

        private void OnGUI()
        {
            var c = WeArtController.Instance;
            string conn = c == null ? "no WeArtController" :
                $"connected={c.Client != null && c.Client.IsConnected}  calibrated={c.IsCalibrated}";
            GUI.Box(new Rect(10, 10, 580, 520), "");
            GUILayout.BeginArea(new Rect(20, 15, 560, 510));
            GUILayout.Label(conn);
            GUILayout.Label($"MODE: {(_handMode ? "HAND" : "KEY (G/K)")}   closure T {_glove.ThumbClosure:0.00} I {_glove.IndexClosure:0.00} M {_glove.MiddleClosure:0.00}   open {_glove.openClosure:0.00} squeeze {_glove.squeezeClosure:0.00}");
            GUILayout.Label($"STAGE: {Stage()}");
            GUILayout.Label($"grip {_grip:0.00} / break at {breakAtGrip:0.00}   force {_p.CurrentForce:0.00}   hardness {_p.hardForce:0.0}");
            GUILayout.Label($"MIX {_mix * 100f:0}%  [{new string('#', Mathf.RoundToInt(_mix * 20))}{new string('.', 20 - Mathf.RoundToInt(_mix * 20))}]   knead to mix {kneadAmountToMix:0.0}");
            GUILayout.Label($"textures  coarse={_p.crunchTexture}  fine={_p.fineTexture}  soft={_p.softTexture}");
            GUILayout.Label($"break={_p.breakTexture} x{_p.breakPulses} {_p.breakPulseLen:0.00}s   audition [{_auditionIdx}] {_all[_auditionIdx]} playing={_audition}");
            GUILayout.Label("last: " + _last);
            GUILayout.Space(6);
            GUILayout.Label("L: calibrate   H: hand/key mode   O: record open hand   P: record squeeze   R: reset");
            GUILayout.Label("KEY mode: G hold = squeeze → break,  K hold = knead (mix up)");
            GUILayout.Label("[ ]: hardness -/+   4/5: break pulses -/+   6/7: pulse len -/+   F: force on/off");
            GUILayout.Label("- =: knead amount to mix -/+   Q/E: key strength -/+   1/2/3: one crunch");
            GUILayout.Label("<- ->: pick texture  T: play it  V: as break  C: as coarse  N: as fine  M: as soft");
            GUILayout.Label("X: stop all");
            GUILayout.EndArea();
        }
    }
}
