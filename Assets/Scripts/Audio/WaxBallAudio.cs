using Interaction;
using UnityEngine;
using WaxBall;

namespace WaxAudio
{
    /// <summary>
    /// 왁뿌볼 소리. WaxBallStateMachine의 이벤트를 구독만 하고(상태 판정은 하지 않는다), 공 위치에서 나는 3D 소리로 재생한다.
    /// - Pressed: soft_crunch_01/02, press_burst 중 랜덤(작게). Cracked: crack_big. Broken: break_burst.
    /// - Crunched마다: crunch_01~09 중 랜덤. 매번 피치와 볼륨을 ±10% 흔든다(진동과 같은 순간에 나온다).
    /// - 섞는 중(Broken 이후): 반복음은 쓰지 않는다(볼륨이 오르내리면 바람 소리처럼 들린다). 주무르는 동안 crunch_01~09와 squish_01 중 랜덤으로
    ///   짧고 작게 톡톡 재생한다. 주무르는 속도가 빠를수록 자주(초당 2~8번), 가만히 있으면 안 난다.
    ///   섞임(MixProgress)이 올라갈수록 작고 부드럽게(피치 낮게, 고음 줄임) 하고 다 섞이면 거의 조용하다.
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
        [Tooltip("섞는 중 톡톡 소리에 crunchClips와 함께 쓴다.")]
        [SerializeField] private AudioClip[] squishClips;

        [Header("볼륨 (0~1)")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
        [SerializeField, Range(0f, 1f)] private float pressedVolume = 0.3f;
        [SerializeField, Range(0f, 1f)] private float crackVolume = 0.8f;
        [SerializeField, Range(0f, 1f)] private float breakVolume = 1f;
        [SerializeField, Range(0f, 1f)] private float crunchVolume = 0.8f;
        [Tooltip("섞는 중 톡톡 소리의 기본 볼륨(섞임 0일 때).")]
        [SerializeField, Range(0f, 1f)] private float tapVolume = 0.25f;

        [Header("변화")]
        [Tooltip("Crunched 소리마다 피치와 볼륨을 이 비율만큼 무작위로 흔든다(0.1 = ±10%).")]
        [SerializeField, Range(0f, 0.5f)] private float randomRange = 0.1f;
        [Tooltip("Crunched의 세기(0~1)가 볼륨에 반영되는 정도. 0이면 세기와 상관없이 같은 크기.")]
        [SerializeField, Range(0f, 1f)] private float crunchStrengthInfluence = 0.3f;

        [Header("섞는 중 톡톡 소리")]
        [Tooltip("주무르는 정도(grip 변화 속도, 1/초)가 이 값이면 가장 자주 난다.")]
        [SerializeField, Min(0.1f)] private float rubFullActivity = 1f;
        [Tooltip("주무르는 정도가 이 값(0~1)보다 작으면 가만히 있는 것으로 보고 소리를 내지 않는다.")]
        [SerializeField, Range(0f, 0.9f)] private float tapMinActivity = 0.15f;
        [SerializeField, Min(0.5f)] private float tapsPerSecondMin = 2f;
        [SerializeField, Min(0.5f)] private float tapsPerSecondMax = 8f;
        [Tooltip("톡톡 소리 한 번의 길이(초). 소리 파일이 더 길어도 이 시간에서 끊는다.")]
        [SerializeField, Range(0.05f, 0.5f)] private float tapSeconds = 0.18f;
        [Tooltip("섞임이 1일 때 톡톡 소리의 볼륨 비율(0이면 완전히 조용). 섞임이 0이면 100%.")]
        [SerializeField, Range(0f, 0.5f)] private float tapVolumeAtFullMix = 0.05f;
        [Tooltip("섞임이 1일 때 피치 비율(섞임이 0이면 1). 낮을수록 부드럽게 들린다.")]
        [SerializeField, Range(0.5f, 1f)] private float tapPitchAtFullMix = 0.85f;
        [Tooltip("섞임이 0일 때와 1일 때의 고음 차단 주파수(Hz). 섞일수록 낮아져 부드러워진다.")]
        [SerializeField, Range(500f, 22000f)] private float tapCutoffNoMix = 12000f;
        [SerializeField, Range(500f, 22000f)] private float tapCutoffFullMix = 2500f;
        [SerializeField, Range(1, 8)] private int tapVoices = 4;

        [Header("3D 소리")]
        [SerializeField, Min(0.01f)] private float minDistance = 0.15f;
        [SerializeField, Min(0.1f)] private float maxDistance = 6f;
        [SerializeField, Range(1, 16)] private int oneShotVoices = 8;

        [Header("켜기/끄기")]
        [SerializeField] private bool soundOn = true;
        [SerializeField] private OVRInput.Button toggleButton = OVRInput.Button.One;
        [SerializeField] private OVRInput.Button modifierButton = OVRInput.Button.PrimaryHandTrigger;
        [SerializeField] private KeyCode editorToggleKey = KeyCode.M;

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private AudioSource[] voices;
        private int nextVoice;
        private AudioSource[] taps;
        private AudioLowPassFilter[] tapFilters;
        private float[] tapEndTime;
        private float[] tapVolumeNow;
        private int nextTap;
        private float lastGrip;
        private float activity;
        private float nextTapTime;

        public bool SoundOn { get => soundOn; set { soundOn = value; if (!soundOn) StopAllSounds(); } }
        public bool ShowAtTop => true;
        public string DebugStatus => $"Sound: {(soundOn ? "ON" : "OFF")} (R-Grip + A)";

        private OVRInput.Controller ButtonController => Tuning.ballHand == BallHand.Left ? OVRInput.Controller.RTouch : OVRInput.Controller.LTouch;

        private void Awake()
        {
            if (stateMachine == null) stateMachine = GetComponent<WaxBallStateMachine>();

            voices = new AudioSource[oneShotVoices];
            for (int i = 0; i < voices.Length; i++) voices[i] = CreateSource("Voice" + i, false);

            // 톡톡 소리 전용 소스. 섞일수록 고음을 줄이려고 소스마다 로우패스 필터를 둔다.
            taps = new AudioSource[tapVoices];
            tapFilters = new AudioLowPassFilter[tapVoices];
            tapEndTime = new float[tapVoices];
            tapVolumeNow = new float[tapVoices];
            for (int i = 0; i < taps.Length; i++)
            {
                taps[i] = CreateSource("Tap" + i, false);
                tapFilters[i] = taps[i].gameObject.AddComponent<AudioLowPassFilter>();
            }
        }

        private AudioSource CreateSource(string sourceName, bool loop)
        {
            var go = new GameObject("Audio_" + sourceName);
            go.transform.SetParent(transform, false); // 공 위치에서 난다
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            return source;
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
                    PlayOne(Pick(pressedClips), pressedVolume, 1f);
                    break;
                case WaxBallState.Cracked:
                    PlayOne(crackClip, crackVolume, 1f);
                    break;
                case WaxBallState.Broken:
                    PlayOne(breakClip, breakVolume, 1f);
                    break;
            }
        }

        // 진동(WaxBallHapticsAdapter)과 같은 이벤트에서 같은 프레임에 재생한다.
        private void OnCrunched(WaxFinger finger, float strength)
        {
            if (!soundOn) return;
            float jitter = 1f + Random.Range(-randomRange, randomRange);
            float volume = crunchVolume * Mathf.Lerp(1f, Mathf.Clamp01(strength), crunchStrengthInfluence) * (1f + Random.Range(-randomRange, randomRange));
            PlayOne(Pick(crunchClips), volume, jitter);
        }

        private void Update()
        {
            if (Input.GetKeyDown(editorToggleKey)
                || (OVRInput.Get(modifierButton, ButtonController) && OVRInput.GetDown(toggleButton, ButtonController)))
                SoundOn = !soundOn;

            UpdateMixSound();
        }

        // Broken 이후 주무르는 동안 짧은 톡톡 소리를 낸다. 빠를수록 자주, 가만히 있으면 안 나고, 섞일수록 작고 낮고 부드럽다.
        private void UpdateMixSound()
        {
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            float grip = stateMachine != null ? stateMachine.Grip : 0f;
            float rate = Mathf.Abs(grip - lastGrip) / dt;
            lastGrip = grip;
            activity = Mathf.Lerp(activity, Mathf.Clamp01(rate / rubFullActivity), 1f - Mathf.Exp(-dt * 8f));

            // 톡톡 소리의 끝을 짧게 줄여서 끊긴다(마지막 0.04초는 서서히 줄여 딱 소리가 나지 않게).
            for (int i = 0; i < taps.Length; i++)
            {
                if (!taps[i].isPlaying) continue;
                float left = tapEndTime[i] - Time.unscaledTime;
                if (left <= 0f) taps[i].Stop();
                else taps[i].volume = tapVolumeNow[i] * Mathf.Clamp01(left / 0.04f);
            }

            bool mixing = soundOn && stateMachine != null && stateMachine.State >= WaxBallState.Broken;
            if (!mixing || activity < tapMinActivity) return;
            if (Time.unscaledTime < nextTapTime) return;

            float speed = Mathf.InverseLerp(tapMinActivity, 1f, activity);
            float perSecond = Mathf.Lerp(tapsPerSecondMin, tapsPerSecondMax, speed);
            nextTapTime = Time.unscaledTime + Random.Range(0.8f, 1.2f) / perSecond;
            PlayTap(stateMachine.MixProgress);
        }

        private void PlayTap(float mix)
        {
            var clip = PickTap();
            if (clip == null) return;

            int i = nextTap;
            nextTap = (nextTap + 1) % taps.Length;
            float volume = tapVolume * masterVolume * Mathf.Lerp(1f, tapVolumeAtFullMix, mix) * (1f + Random.Range(-randomRange, randomRange));
            if (volume <= 0.001f) return;

            var source = taps[i];
            source.Stop();
            source.clip = clip;
            source.pitch = Mathf.Lerp(1f, tapPitchAtFullMix, mix) * (1f + Random.Range(-randomRange, randomRange));
            tapFilters[i].cutoffFrequency = Mathf.Lerp(tapCutoffNoMix, tapCutoffFullMix, mix);
            tapVolumeNow[i] = Mathf.Clamp01(volume);
            tapEndTime[i] = Time.unscaledTime + tapSeconds;
            source.volume = tapVolumeNow[i];
            source.Play();
        }

        // crunch_01~09와 squish_01 중 하나(같은 확률로 한 파일).
        private AudioClip PickTap()
        {
            int crunchCount = crunchClips != null ? crunchClips.Length : 0;
            int squishCount = squishClips != null ? squishClips.Length : 0;
            int total = crunchCount + squishCount;
            if (total == 0) return null;
            int index = Random.Range(0, total);
            return index < crunchCount ? crunchClips[index] : squishClips[index - crunchCount];
        }

        private void PlayOne(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || voices == null) return;
            var source = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            source.pitch = pitch;
            source.PlayOneShot(clip, Mathf.Clamp01(volume * masterVolume));
        }

        private static AudioClip Pick(AudioClip[] clips)
        {
            return clips == null || clips.Length == 0 ? null : clips[Random.Range(0, clips.Length)];
        }

        private void StopAllSounds()
        {
            if (voices != null) foreach (var voice in voices) if (voice != null) voice.Stop();
            if (taps != null) foreach (var tap in taps) if (tap != null) tap.Stop();
        }
    }
}
