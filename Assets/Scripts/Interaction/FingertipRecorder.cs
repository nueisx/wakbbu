using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 손가락 끝 원본 위치와 필터 결과, 손가락별 굽힘값, 손목 자세, 공 중심과 침투 깊이, 세기를 CSV로 기록하는 테스트 도구.
    /// 떨림 크기, 튀는 빈도, 쥐는 세기를 가장 잘 구분하는 값(침투 / 굽힘 / 손끝 간격)을 숫자로 비교해 수치를 정하는 용도다.
    /// 오른손 컨트롤러 B 버튼으로 시작하면 정해진 동작 순서(PhaseList)가 자동으로 진행되고,
    /// 지금 해야 할 동작과 남은 시간이 디버그 텍스트에 나온다. 손이 추적되지 않는 동안은 단계 시간이 흐르지 않고 기다린다.
    /// 끝나면 파일을 닫는다. 다시 시작하려면 B 버튼을 다시 누른다.
    /// 굽힘 열: bendDeg는 Quest 관절 굽힘 각도 합(도), curl은 현재 세기 계산에 쓰는 굽힘값(0~1), wearCurl은 장갑(WEART) 굽힘값 자리다
    /// (장갑 입력을 weartCurl에 연결하기 전에는 빈 칸).
    /// 파일은 Application.persistentDataPath에 fingertips_날짜_시간.csv로 저장된다(Quest에서는 /sdcard/Android/data/패키지명/files/).
    /// 화면 UI 문자열(동작 이름)은 영어로 쓴다.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class FingertipRecorder : MonoBehaviour
    {
        [SerializeField] private FilteredFingertips filtered;
        [SerializeField] private QuestHandFingertips hand;
        [Tooltip("Quest 손 관절 굽힘. 비워 두면 bendDeg 열이 빈 칸이다.")]
        [SerializeField] private QuestFingerCurl questCurl;
        [Tooltip("장갑(WEART) 굽힘값 입력(IFingerCurlSource). 아직 연결하지 않으면 비워 둔다. wearCurl 열에 기록된다.")]
        [SerializeField] private MonoBehaviour weartCurl;
        [Tooltip("공 중심(center 열)을 기록한다. 비워 두면 빈 칸이다.")]
        [SerializeField] private BallCenterEstimator estimator;
        [Tooltip("침투 깊이, 굽힘값, 세기(pen, curl, pressure 열)를 기록한다. 비워 두면 빈 칸이다.")]
        [SerializeField] private HandContactAdapter adapter;

        [Tooltip("켜면 B 버튼으로 기록을 시작할 수 있다. 끄면 StartRecording()을 직접 불러야 한다.")]
        [SerializeField] private bool startWithButton = true;
        [Tooltip("켜면 오른손 옆 그립 버튼을 누른 채 B 버튼을 눌러야 기록을 시작한다(장갑 모드: B 단독은 진동 켜기/끄기).")]
        [SerializeField] private bool requireGripForButton;

        // 동작 순서. 0번은 준비 시간이다(CSV의 phase 열에 이 번호가 들어간다). 이름에 쉼표를 넣지 않는다.
        private static readonly (string name, float seconds)[] PhaseList =
        {
            ("Ready: put controller down, show hand", 5f),
            ("Open hand, hold still", 6f),
            ("Hold ball lightly, still", 6f),
            ("Squeeze firmly, hold still", 6f),
            ("Hold ball lightly, still (2)", 5f),
            ("Squeeze firmly, hold still (2)", 5f),
            ("Hold ball lightly, still (3)", 5f),
            ("Squeeze firmly, hold still (3)", 5f),
            ("Squeeze and release SLOWLY (2 s each)", 16f),
            ("Squeeze and release FAST (1 s each)", 10f),
            ("Fist in the air, no ball", 6f),
            ("Hold ball, move and turn hand", 10f),
            ("Hold ball, turn palm away from headset", 10f),
        };

        private enum RecorderState { Waiting, Running, Done }

        private RecorderState state = RecorderState.Waiting;
        private StreamWriter writer;
        private readonly StringBuilder line = new StringBuilder(512);
        private float startTime;
        private float lastFlushTime;
        private string fileName = "";
        private int phase;
        private float phaseEnd;
        private bool waitingForHand;

        /// <summary>디버그 텍스트에 한 줄로 보여 줄 현재 상태.</summary>
        public string StatusText
        {
            get
            {
                switch (state)
                {
                    case RecorderState.Running:
                        if (waitingForHand) return $"Rec: {phase}/{PhaseList.Length - 1} {PhaseList[phase].name} WAITING for hand tracking";
                        return $"Rec: {phase}/{PhaseList.Length - 1} {PhaseList[phase].name} {Mathf.Max(0f, phaseEnd - Time.time):0}s";
                    case RecorderState.Done:
                        return "Rec: done " + fileName;
                    default:
                        return "Rec: press B to start";
                }
            }
        }

        private void Update()
        {
            if (startWithButton && state != RecorderState.Running && OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.RTouch)
                && (!requireGripForButton || OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, OVRInput.Controller.RTouch)))
                StartRecording();
        }

        private void LateUpdate()
        {
            if (state != RecorderState.Running) return;

            // 손이 추적되지 않는 동안은 단계 시간이 흐르지 않는다(컨트롤러를 쥐고 있어서 손이 안 보이는 시간이 단계를 먹지 않게).
            waitingForHand = hand != null && !hand.HandTracked;
            if (waitingForHand) phaseEnd += Time.deltaTime;

            if (Time.time >= phaseEnd)
            {
                phase++;
                if (phase >= PhaseList.Length)
                {
                    StopRecording();
                    return;
                }
                phaseEnd += PhaseList[phase].seconds;
            }

            WriteRow();
            if (Time.time - lastFlushTime > 1f)
            {
                writer.Flush();
                lastFlushTime = Time.time;
            }
        }

        public void StartRecording()
        {
            if (state == RecorderState.Running || filtered == null) return;

            fileName = "fingertips_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".csv";
            writer = new StreamWriter(Path.Combine(Application.persistentDataPath, fileName), false, new UTF8Encoding(false));
            writer.WriteLine(Header());

            startTime = Time.time;
            lastFlushTime = Time.time;
            phase = 0;
            phaseEnd = Time.time + PhaseList[0].seconds;
            state = RecorderState.Running;
        }

        private void StopRecording()
        {
            CloseWriter();
            state = RecorderState.Done;
        }

        private void CloseWriter()
        {
            if (writer == null) return;
            writer.Flush();
            writer.Dispose();
            writer = null;
        }

        private void OnDisable()
        {
            if (state == RecorderState.Running) StopRecording();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && writer != null) writer.Flush();
        }

        private static string Header()
        {
            var sb = new StringBuilder("time,frame,phase,phaseName,handTracked,handHigh");
            foreach (WaxFinger finger in Enum.GetValues(typeof(WaxFinger)))
            {
                string f = finger.ToString();
                sb.Append($",{f}_tracked,{f}_high,{f}_rawX,{f}_rawY,{f}_rawZ,{f}_filtX,{f}_filtY,{f}_filtZ,{f}_rejected");
                sb.Append($",{f}_bendDeg,{f}_curl,{f}_wearCurl,{f}_pen,{f}_pressure");
            }
            sb.Append(",wristTracked,wristX,wristY,wristZ,wristQx,wristQy,wristQz,wristQw");
            sb.Append(",holding,frozen,centerValid,centerX,centerY,centerZ");
            return sb.ToString();
        }

        private void WriteRow()
        {
            line.Clear();
            line.Append((Time.time - startTime).ToString("F4", CultureInfo.InvariantCulture)).Append(',');
            line.Append(Time.frameCount).Append(',');
            line.Append(phase).Append(',');
            line.Append(PhaseList[phase].name).Append(',');
            line.Append(hand != null && hand.HandTracked ? 1 : 0).Append(',');
            line.Append(hand != null && hand.HandHighConfidence ? 1 : 0);

            foreach (WaxFinger finger in Enum.GetValues(typeof(WaxFinger)))
            {
                FingertipSample raw = filtered.GetRaw(finger);
                filtered.TryGetFingertip(finger, out FingertipSample result);
                line.Append(',').Append(raw.tracked ? 1 : 0);
                line.Append(',').Append(raw.highConfidence ? 1 : 0);
                AppendVector(raw.tracked, raw.worldPosition);
                AppendVector(result.tracked, result.worldPosition);
                line.Append(',').Append(filtered.WasRejected(finger) ? 1 : 0);

                // 굽힘과 세기. 값이 없는 입력은 빈 칸이다.
                AppendNumber(questCurl != null && questCurl.Valid, questCurl != null ? questCurl.GetBendDegrees(finger) : 0f, "F2");
                AppendNumber(adapter != null && adapter.IsCurlValid(finger), adapter != null ? adapter.GetCurl(finger) : 0f, "F4");
                float weartValue = 0f;
                bool haveWeart = weartCurlInterface != null && weartCurlInterface.TryGetCurl(finger, out weartValue, out _);
                AppendNumber(haveWeart, weartValue, "F4");
                AppendNumber(adapter != null && raw.tracked, adapter != null ? adapter.GetPenetration(finger) : 0f, "F5");
                AppendNumber(adapter != null, adapter != null ? adapter.GetPressure(finger) : 0f, "F4");
            }

            bool haveWrist = filtered.TryGetHandPose(out Vector3 wristPosition, out Quaternion wristRotation);
            line.Append(',').Append(haveWrist ? 1 : 0);
            AppendVector(haveWrist, wristPosition);
            if (haveWrist)
                line.Append(',').Append(wristRotation.x.ToString("F5", CultureInfo.InvariantCulture))
                    .Append(',').Append(wristRotation.y.ToString("F5", CultureInfo.InvariantCulture))
                    .Append(',').Append(wristRotation.z.ToString("F5", CultureInfo.InvariantCulture))
                    .Append(',').Append(wristRotation.w.ToString("F5", CultureInfo.InvariantCulture));
            else line.Append(",,,,");

            line.Append(',').Append(estimator != null && estimator.Holding ? 1 : 0);
            line.Append(',').Append(estimator != null && estimator.Frozen ? 1 : 0);
            bool haveCenter = estimator != null && estimator.HasCenter;
            line.Append(',').Append(haveCenter ? 1 : 0);
            AppendVector(haveCenter, haveCenter ? estimator.Center : Vector3.zero);
            writer.WriteLine(line.ToString());
        }

        private IFingerCurlSource weartCurlInterface;

        private void Awake()
        {
            weartCurlInterface = weartCurl as IFingerCurlSource;
        }

        private void AppendNumber(bool valid, float value, string format)
        {
            line.Append(',');
            if (valid) line.Append(value.ToString(format, CultureInfo.InvariantCulture));
        }

        // 위치(m)를 소수점 5자리로 쓴다. 추적이 안 될 때는 빈 칸이다.
        private void AppendVector(bool valid, Vector3 v)
        {
            if (!valid)
            {
                line.Append(",,,");
                return;
            }
            line.Append(',').Append(v.x.ToString("F5", CultureInfo.InvariantCulture));
            line.Append(',').Append(v.y.ToString("F5", CultureInfo.InvariantCulture));
            line.Append(',').Append(v.z.ToString("F5", CultureInfo.InvariantCulture));
        }
    }
}
