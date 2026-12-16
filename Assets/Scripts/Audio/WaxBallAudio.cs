using Interaction;
using UnityEngine;
using WaxBall;

namespace WaxAudio
{
    /// <summary>
    /// 왁뿌볼 소리. WaxBallStateMachine의 이벤트를 구독만 하고(상태 판정은 하지 않는다), 공 위치에서 나는 3D 소리로 재생한다.
    /// - Pressed: soft_crunch_01/02, press_burst 중 랜덤(작게). Cracked: crack_big. Broken: break_burst.
    /// - Crunched마다: crunch_01~09 중 랜덤. 매번 피치와 볼륨을 ±10% 흔든다. 소리가 겹쳐 "쉬익" 잡음이 되지 않게
    ///   최소 간격(기본 0.12초)을 두고 그 사이에 오는 Crunched는 소리 없이 넘긴다(진동은 그대로 나간다).
    /// - 섞임(MixProgress)이 올라갈수록 Crunch 소리가 작고 낮고 부드러워진다(볼륨, 피치, 고음 차단). 다 섞이면 거의 조용하다.
    /// - 동시에 나는 소리는 최대 3개(기본). 넘으면 가장 오래된 소리를 끊고 새 소리를 낸다.
    /// 소리 켜기/끄기: 장갑 모드에서는 반대 손 컨트롤러의 옆 그립 + A, 에디터에서는 M 키. 화면 문자열은 영어다.
    /// </summary>
    public class WaxBallAudio : MonoBehaviour, IDebugStatus
    {
        [SerializeField] private WaxBallTuning tuning;
        [SerializeField] private WaxBallStateMachine stateMachine;

        [Header("소리 파일")]
        [SerializeField] private AudioClip[] pressedClips;
        [SerializeField] private AudioClip crackClip;
        [SerializeField] private AudioClip breakClip;
        [SerializeField] private AudioClip[] crunchClips;

        [Header("볼륨 (0~1)")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
        [SerializeField, Range(0f, 1f)] private float pressedVolume = 0.3f;
        [SerializeField, Range(0f, 1f)] private float crackVolume = 0.8f;
        [SerializeField, Range(0f, 1f)] private float breakVolume = 1f;
        [SerializeField, Range(0f, 1f)] private float crunchVolume = 0.8f;

        [Header("Crunch 소리")]
        [Tooltip("Crunch 소리 사이의 최소 간격(초). 0.12 = 초당 최대 약 8번. 이 안에 오는 Crunched는 소리 없이 넘긴다.")]
        [SerializeField, Range(0.02f, 0.5f)] private float crunchMinInterval = 0.12f;
        [Tooltip("Crunch 소리마다 피치와 볼륨을 이 비율만큼 무작위로 흔든다(0.1 = ±10%).")]
        [SerializeField, Range(0f, 0.5f)] private float randomRange = 0.1f;
        [Tooltip("Crunched의 세기(0~1)가 볼륨에 반영되는 정도. 0이면 세기와 상관없이 같은 크기.")]
        [SerializeField, Range(0f, 1f)] private float crunchStrengthInfluence = 0.3f;
        [Tooltip("섞임이 1일 때 Crunch 소리의 볼륨 비율(0이면 완전히 조용). 섞임이 0이면 100%.")]
        [SerializeField, Range(0f, 0.5f)] private float crunchVolumeAtFullMix = 0.05f;
        [Tooltip("섞임이 1일 때 피치 비율(섞임이 0이면 1). 낮을수록 부드럽게 들린다.")]
        [SerializeField, Range(0.5f, 1f)] private float crunchPitchAtFullMix = 0.85f;
        [Tooltip("섞임이 0일 때와 1일 때의 고음 차단 주파수(Hz). 섞일수록 낮아져 부드러워진다.")]
        [SerializeField, Range(500f, 22000f)] private float cutoffNoMix = 22000f;
        [SerializeField, Range(500f, 22000f)] private float cutoffFullMix = 2500f;

        [Header("3D 소리")]
        [SerializeField, Min(0.01f)] private float minDistance = 0.15f;
        [SerializeField, Min(0.1f)] private float maxDistance = 6f;
        [Tooltip("동시에 날 수 있는 소리 수. 넘으면 가장 오래된 소리를 끊는다.")]
        [SerializeField, Range(1, 8)] private int maxVoices = 3;

        [Header("켜기/끄기")]
        [SerializeField] private bool soundOn = true;
        [SerializeField] private OVRInput.Button toggleButton = OVRInput.Button.One;
        [SerializeField] private OVRInput.Button modifierButton = OVRInput.Button.PrimaryHandTrigger;
        [SerializeField] private KeyCode editorToggleKey = KeyCode.M;

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private AudioSource[] voices;
        private AudioLowPassFilter[] filters;
        private float[] startTimes;
        private float nextCrunchTime;

        public bool SoundOn { get => soundOn; set { soundOn = value; if (!soundOn) StopAllSounds(); } }
        public bool ShowAtTop => true;
        public string DebugStatus => $"Sound: {(soundOn ? "ON" : "OFF")} (R-Grip + A)";

        private OVRInput.Controller ButtonController => Tuning.ballHand == BallHand.Left ? OVRInput.Controller.RTouch : OVRInput.Controller.LTouch;

        private void Awake()
        {
            if (stateMachine == null) stateMachine = GetComponent<WaxBallStateMachine>();

            voices = new AudioSource[maxVoices];
            filters = new AudioLowPassFilter[maxVoices];
            startTimes = new float[maxVoices];
            for (int i = 0; i < voices.Length; i++)
            {
                var go = new GameObject("Audio_Voice" + i);
                go.transform.SetParent(transform, false); // 공 위치에서 난다
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = minDistance;
                source.maxDistance = maxDistance;
                source.dopplerLevel = 0f;
                voices[i] = source;
                filters[i] = go.AddComponent<AudioLowPassFilter>();
                startTimes[i] = -1f;
            }
        }

        private void OnEnable()
        {
            if (stateMachine == null) return;
            stateMachine.StateChanged += OnStateChanged;
            stateMachine.Crunched += OnCrunched;
        }

        private void OnDisable()
        {
            if (stateMachine == null) return;
            stateMachine.StateChanged -= OnStateChanged;
            stateMachine.Crunched -= OnCrunched;
            StopAllSounds();
        }

        private void OnStateChanged(WaxBallState prev, WaxBallState next)
        {
            if (!soundOn) return;
            switch (next)
            {
                case WaxBallState.Pressed when prev == WaxBallState.Idle:
                    Play(Pick(pressedClips), pressedVolume, 1f, 0f);
                    break;
                case WaxBallState.Cracked:
                    Play(crackClip, crackVolume, 1f, 0f);
                    break;
                case WaxBallState.Broken:
                    Play(breakClip, breakVolume, 1f, 0f);
                    break;
            }
        }

        // 진동(WaxBallHapticsAdapter)과 같은 이벤트에서 같은 프레임에 재생한다. 간격 안에 온 것은 소리만 건너뛴다.
        private void OnCrunched(WaxFinger finger, float strength)
        {
            if (!soundOn) return;
            if (Time.unscaledTime < nextCrunchTime) return;
            nextCrunchTime = Time.unscaledTime + crunchMinInterval;

            float mix = stateMachine != null ? stateMachine.MixProgress : 0f;
            float volume = crunchVolume * Mathf.Lerp(1f, Mathf.Clamp01(strength), crunchStrengthInfluence) * Mathf.Lerp(1f, crunchVolumeAtFullMix, mix);
            float pitch = Mathf.Lerp(1f, crunchPitchAtFullMix, mix);
            Play(Pick(crunchClips), volume * Jitter(), pitch * Jitter(), mix);
        }

        private float Jitter() => 1f + Random.Range(-randomRange, randomRange);

        private void Update()
        {
            if (Input.GetKeyDown(editorToggleKey)
                || (OVRInput.Get(modifierButton, ButtonController) && OVRInput.GetDown(toggleButton, ButtonController)))
                SoundOn = !soundOn;
        }

        // 쉬고 있는 소리 칸을 쓰고, 모두 쓰는 중이면 가장 오래된 소리를 끊고 그 칸을 쓴다.
        private void Play(AudioClip clip, float volume, float pitch, float mix)
        {
            if (clip == null || voices == null) return;
            float level = Mathf.Clamp01(volume * masterVolume);
            if (level <= 0.001f) return;

            int pick = 0;
            for (int i = 0; i < voices.Length; i++)
            {
                if (!voices[i].isPlaying) { pick = i; break; }
                if (startTimes[i] < startTimes[pick]) pick = i;
            }

            var source = voices[pick];
            source.Stop();
            source.clip = clip;
            source.volume = level;
            source.pitch = pitch;
            filters[pick].cutoffFrequency = Mathf.Lerp(cutoffNoMix, cutoffFullMix, mix);
            startTimes[pick] = Time.unscaledTime;
            source.Play();
        }

        private static AudioClip Pick(AudioClip[] clips)
        {
            return clips == null || clips.Length == 0 ? null : clips[Random.Range(0, clips.Length)];
        }

        private void StopAllSounds()
        {
            if (voices != null) foreach (var voice in voices) if (voice != null) voice.Stop();
        }
    }
}
