using Interaction;
using UnityEngine;
using WaxBall;

namespace WaxAudio
{
    /// <summary>
    /// 왁뿌볼 소리. WaxBallStateMachine의 이벤트를 구독만 하고(상태 판정은 하지 않는다), 공 위치에서 나는 3D 소리로 재생한다.
    /// - Pressed: soft_crunch_01/02, press_burst 중 랜덤(작게). Cracked: crack_big. Broken: break_burst.
    /// - Crunched마다: crunch_01~09 중 랜덤(crunch_08은 "슉" 잡음, crunch_05도 빼서 사용하지 않는다). 매번 피치와 볼륨을 ±10% 흔든다(진동과 같은 순간에 나온다).
    /// - 섞는 중(Broken 이후): rub_loop_soft를 반복 재생하고 섞임 정도(MixProgress)와 주무르는 정도에 따라 볼륨을 바꾸며, 가끔 squish_01/02를 섞는다.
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
        [SerializeField] private AudioClip rubLoopClip;
        [SerializeField] private AudioClip[] squishClips;

        [Header("볼륨 (0~1)")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
        [SerializeField, Range(0f, 1f)] private float pressedVolume = 0.3f;
        [SerializeField, Range(0f, 1f)] private float crackVolume = 0.8f;
        [SerializeField, Range(0f, 1f)] private float breakVolume = 1f;
        [SerializeField, Range(0f, 1f)] private float crunchVolume = 0.8f;
        [SerializeField, Range(0f, 1f)] private float rubVolume = 0.7f;
        [SerializeField, Range(0f, 1f)] private float squishVolume = 0.6f;

        [Header("변화")]
        [Tooltip("Crunched 소리마다 피치와 볼륨을 이 비율만큼 무작위로 흔든다(0.1 = ±10%).")]
        [SerializeField, Range(0f, 0.5f)] private float randomRange = 0.1f;
        [Tooltip("Crunched의 세기(0~1)가 볼륨에 반영되는 정도. 0이면 세기와 상관없이 같은 크기.")]
        [SerializeField, Range(0f, 1f)] private float crunchStrengthInfluence = 0.3f;
        [Tooltip("주무르는 정도(grip 변화 속도, 1/초)가 이 값이면 섞는 소리가 최대 크기가 된다.")]
        [SerializeField, Min(0.1f)] private float rubFullActivity = 1f;
        [Tooltip("섞임이 0일 때 섞는 소리의 크기 비율(섞임이 1이면 100%).")]
        [SerializeField, Range(0f, 1f)] private float rubMinMixScale = 0.3f;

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
        private AudioSource loopSource;

        // 원인 찾기용: 마지막으로 재생한 파일과 에디터 전용 개별 켜기/끄기(1 = Crunch, 2 = 섞는 반복음, 3 = squish)
        private string lastClipName = "-";
        private float lastClipTime = -1f;
        private bool crunchEnabled = true;
        private bool loopEnabled = true;
        private bool squishEnabled = true;
        private float lastGrip;
        private float activity;
        private float nextSquishTime;

        public bool SoundOn { get => soundOn; set { soundOn = value; if (!soundOn) StopAllSounds(); } }
        public bool ShowAtTop => true;
        public string DebugStatus
        {
            get
            {
                string loop = loopSource != null && loopSource.isPlaying && loopSource.clip != null && loopSource.volume > 0.001f
                    ? $"{loopSource.clip.name} {loopSource.volume:0.00}" : "-";
                string age = lastClipTime >= 0f ? $" ({Time.unscaledTime - lastClipTime:0.0}s ago)" : "";
                string text = $"Sound: {(soundOn ? "ON" : "OFF")} (R-Grip + A)\nLast: {lastClipName}{age} / Loop: {loop}";
                if (Application.isEditor) text += $"\n[1] Crunch {OnOff(crunchEnabled)}  [2] Loop {OnOff(loopEnabled)}  [3] Squish {OnOff(squishEnabled)}";
                return text;
            }
        }

        private static string OnOff(bool on) => on ? "ON" : "OFF";

        private OVRInput.Controller ButtonController => Tuning.ballHand == BallHand.Left ? OVRInput.Controller.RTouch : OVRInput.Controller.LTouch;

        private void Awake()
        {
            if (stateMachine == null) stateMachine = GetComponent<WaxBallStateMachine>();

            voices = new AudioSource[oneShotVoices];
            for (int i = 0; i < voices.Length; i++) voices[i] = CreateSource("Voice" + i, false);
            loopSource = CreateSource("RubLoop", true);
            loopSource.clip = rubLoopClip;
            loopSource.volume = 0f;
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
            if (!soundOn || !crunchEnabled) return;
            float jitter = 1f + Random.Range(-randomRange, randomRange);
            float volume = crunchVolume * Mathf.Lerp(1f, Mathf.Clamp01(strength), crunchStrengthInfluence) * (1f + Random.Range(-randomRange, randomRange));
            PlayOne(Pick(crunchClips), volume, jitter);
            activity = Mathf.Max(activity, 0.6f);
        }

        private void Update()
        {
            if (Input.GetKeyDown(editorToggleKey)
                || (OVRInput.Get(modifierButton, ButtonController) && OVRInput.GetDown(toggleButton, ButtonController)))
                SoundOn = !soundOn;

            if (Application.isEditor)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) crunchEnabled = !crunchEnabled;
                if (Input.GetKeyDown(KeyCode.Alpha2)) loopEnabled = !loopEnabled;
                if (Input.GetKeyDown(KeyCode.Alpha3)) squishEnabled = !squishEnabled;
            }

            UpdateMixSound();
        }

        // Broken 이후에는 주무르는 만큼 rub_loop_soft가 커지고, 가끔 squish가 섞인다.
        private void UpdateMixSound()
        {
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            float grip = stateMachine != null ? stateMachine.Grip : 0f;
            float rate = Mathf.Abs(grip - lastGrip) / dt;
            lastGrip = grip;
            activity = Mathf.Lerp(activity, Mathf.Clamp01(rate / rubFullActivity), 1f - Mathf.Exp(-dt * 8f));
            activity = Mathf.MoveTowards(activity, 0f, dt * 0.5f);

            bool mixing = soundOn && stateMachine != null && stateMachine.State >= WaxBallState.Broken && rubLoopClip != null && loopEnabled;
            if (!mixing)
            {
                if (loopSource.isPlaying) loopSource.Stop();
                loopSource.volume = 0f;
                return;
            }

            float mixScale = Mathf.Lerp(rubMinMixScale, 1f, stateMachine.MixProgress);
            float targetVolume = masterVolume * rubVolume * mixScale * activity;
            loopSource.volume = Mathf.MoveTowards(loopSource.volume, targetVolume, dt * 4f);
            if (!loopSource.isPlaying) loopSource.Play();

            if (squishEnabled && activity > 0.3f && Time.unscaledTime >= nextSquishTime && squishClips != null && squishClips.Length > 0)
            {
                PlayOne(Pick(squishClips), squishVolume * mixScale * (1f + Random.Range(-randomRange, randomRange)), 1f + Random.Range(-randomRange, randomRange));
                nextSquishTime = Time.unscaledTime + Random.Range(0.5f, 1.5f) / (0.5f + activity);
            }
        }

        private void PlayOne(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || voices == null) return;
            var source = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            source.pitch = pitch;
            lastClipName = clip.name;
            lastClipTime = Time.unscaledTime;
            source.PlayOneShot(clip, Mathf.Clamp01(volume * masterVolume));
        }

        private static AudioClip Pick(AudioClip[] clips)
        {
            return clips == null || clips.Length == 0 ? null : clips[Random.Range(0, clips.Length)];
        }

        private void StopAllSounds()
        {
            if (voices != null) foreach (var voice in voices) if (voice != null) voice.Stop();
            if (loopSource != null)
            {
                loopSource.Stop();
                loopSource.volume = 0f;
            }
        }
    }
}
