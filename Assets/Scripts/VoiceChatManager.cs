using UnityEngine;
using Photon.Voice;
using Photon.Voice.Unity;

public class VoiceChatManager : MonoBehaviour
{
    public static VoiceChatManager ActiveInstance { get; private set; }

    [Header("Same-Scene & Cross-Scene Mic Links")]
    [Tooltip("Optional: MicLevelDotsTMP in the same scene. Auto-found if left empty.")]
    [SerializeField] private MicLevelDotsTMP micLevelDots;
    [Tooltip("Photon Voice Recorder used to send your voice to other players. Auto-found if left empty.")]
    [SerializeField] private Recorder photonRecorder;
    [SerializeField] private bool dontDestroyOnLoad = false;
    [Tooltip("How often (seconds) to check saved PlayerPrefs across scenes.")]
    [SerializeField] private float crossScenePollInterval = 0.25f;

    [Header("Direct Microphone Capture (For Local Meter)")]
    [SerializeField] private int sampleRate = 48000;
    [SerializeField] private int clipLengthSeconds = 1;
    [SerializeField] private int sampleWindow = 128;
    [Tooltip("Multiplier applied to raw mic signal inside VoiceChatManager before sending to dots.")]
    [SerializeField] private float micGain = 12f;
    [SerializeField] private float smoothSpeed = 16f;
    [Tooltip("Logs reasons when mic does not start or has no samples, plus state changes.")]
    [SerializeField] private bool enableReasonLogs = true;

    [Header("Live Readout (Inspector)")]
    [SerializeField] private string resolvedDeviceName = "";
    [SerializeField] private bool isRecording = false;
    [SerializeField] private int lastMicPosition = 0;
    [Range(0f, 1f)]
    [SerializeField] private float currentVolume01 = 0f;

    private AudioClip micClip;
    private float[] sampleBuffer;
    private string lastKnownLabel = "";
    private bool lastKnownEnabled = true;
    private bool hasLastKnownState;
    private bool micEnabled = true;
    private float pollTimer;
    private float zeroPosWarningTimer;

    public float CurrentVolume01 => currentVolume01;
    public bool IsRecording => isRecording;
    public string ActiveDeviceName => resolvedDeviceName;

    private void LogInfo(string msg)
    {
        if (enableReasonLogs)
            Debug.Log($"[VoiceChatManager] {msg}", this);
    }

    private void LogReason(string reason)
    {
        if (enableReasonLogs)
            Debug.LogWarning($"[VoiceChatManager] Reason: {reason}", this);
    }

    private void Awake()
    {
        if (ActiveInstance == null)
            ActiveInstance = this;

        if (dontDestroyOnLoad)
            DontDestroyOnLoad(gameObject);

        sampleBuffer = new float[Mathf.Max(32, sampleWindow)];
        ResolveLocalReferences();
    }

    private void OnEnable()
    {
        if (ActiveInstance == null)
            ActiveInstance = this;

        ResolveLocalReferences();
        VoiceAudioSettingsUI.OnMicrophoneSelectionChanged += HandleMicrophoneSelectionChanged;
        ForceSyncFromSavedSettings();
    }

    private void OnDisable()
    {
        VoiceAudioSettingsUI.OnMicrophoneSelectionChanged -= HandleMicrophoneSelectionChanged;
        StopMic("Component disabled");
    }

    private void OnDestroy()
    {
        if (ActiveInstance == this)
            ActiveInstance = null;

        StopMic("Component destroyed");
    }

    private void ResolveLocalReferences()
    {
        if (micLevelDots == null)
            micLevelDots = GetComponent<MicLevelDotsTMP>() ?? FindObjectOfType<MicLevelDotsTMP>();

        if (photonRecorder == null)
            photonRecorder = GetComponent<Recorder>() ?? FindObjectOfType<Recorder>();
    }

    public void ForceSyncFromSavedSettings()
    {
        string savedLabel = VoiceAudioSettingsUI.GetSavedMicrophoneName();
        bool savedEnabled = VoiceAudioSettingsUI.GetSavedMicrophoneEnabled();
        LogInfo($"Syncing saved settings -> DeviceLabel='{savedLabel}', Enabled={savedEnabled}");
        ApplyVoiceState(savedLabel, savedEnabled);
    }

    public void ApplyVoiceState(string deviceLabel, bool enabled)
    {
        ResolveLocalReferences();

        if (micLevelDots == null)
            LogReason("No MicLevelDotsTMP found in scene; volume will only show on VoiceChatManager.");

        string cleanLabel = string.IsNullOrWhiteSpace(deviceLabel)
            ? VoiceAudioSettingsUI.SystemDefaultMicLabel
            : deviceLabel;

        lastKnownLabel = cleanLabel;
        lastKnownEnabled = enabled;
        hasLastKnownState = true;
        micEnabled = enabled;

        if (!micEnabled)
        {
            StopMic("Microphone is disabled in settings");
            currentVolume01 = 0f;
            PushVolumeToDots(0f);
            SyncPhotonRecorder(cleanLabel, false);
            return;
        }

        string targetDevice = ResolveUnityMicDevice(cleanLabel, out string resolveReason);
        if (string.IsNullOrEmpty(targetDevice))
        {
            LogReason(resolveReason);
            StopMic(resolveReason);
            currentVolume01 = 0f;
            PushVolumeToDots(0f);
            SyncPhotonRecorder(cleanLabel, false);
            return;
        }

        if (!isRecording || resolvedDeviceName != targetDevice || micClip == null)
        {
            StartMic(targetDevice);
        }

        SyncPhotonRecorder(cleanLabel, micEnabled);
    }

    private void HandleMicrophoneSelectionChanged(string deviceLabel, bool enabled)
    {
        LogInfo($"Selection changed -> DeviceLabel='{deviceLabel}', Enabled={enabled}");
        ApplyVoiceState(deviceLabel, enabled);
    }

    private string ResolveUnityMicDevice(string selectedLabel, out string reason)
    {
        reason = "";
        string[] devices = Microphone.devices;
        if (devices == null || devices.Length == 0)
        {
            reason = "Microphone.devices is empty (no mic detected or OS blocked mic permission).";
            return "";
        }

        if (selectedLabel == VoiceAudioSettingsUI.SystemDefaultMicLabel)
            return devices[0];

        for (int i = 0; i < devices.Length; i++)
        {
            if (devices[i] == selectedLabel)
                return devices[i];
        }

        LogReason($"Saved mic '{selectedLabel}' not found; falling back to '{devices[0]}'.");
        return devices[0];
    }

    public void StartMic(string deviceName)
    {
        StopMic("Restarting mic on new device");

        resolvedDeviceName = deviceName;
        int safeLen = Mathf.Max(1, clipLengthSeconds);
        int safeRate = Mathf.Max(8000, sampleRate);

        micClip = Microphone.Start(resolvedDeviceName, true, safeLen, safeRate);
        isRecording = micClip != null && Microphone.IsRecording(resolvedDeviceName);

        if (!isRecording || micClip == null)
        {
            LogReason($"Microphone.Start failed for '{resolvedDeviceName}' (rate={safeRate}, clipLen={safeLen}s). Check Windows mic permissions or sample rate.");
            isRecording = false;
            return;
        }

        zeroPosWarningTimer = 0f;
        LogInfo($"Mic started on '{resolvedDeviceName}' (samples={micClip.samples}, channels={micClip.channels}, freq={micClip.frequency}).");
    }

    public void StopMic(string reason)
    {
        if (!string.IsNullOrEmpty(resolvedDeviceName) && Microphone.IsRecording(resolvedDeviceName))
        {
            Microphone.End(resolvedDeviceName);
            LogInfo($"Stopped mic '{resolvedDeviceName}' ({reason}).");
        }
        else if (isRecording && enableReasonLogs)
        {
            LogInfo($"Cleared recording state ({reason}).");
        }

        micClip = null;
        isRecording = false;
        lastMicPosition = 0;
    }

    private void SyncPhotonRecorder(string label, bool enabled)
    {
        ResolveLocalReferences();

        if (photonRecorder == null)
        {
            LogReason("No Photon Voice Recorder found in scene—other players will NOT be able to hear you until a Recorder is added.");
            return;
        }

        photonRecorder.MicrophoneDevice = label == VoiceAudioSettingsUI.SystemDefaultMicLabel
            ? DeviceInfo.Default
            : new DeviceInfo(label);

        photonRecorder.RecordingEnabled = enabled;
        photonRecorder.TransmitEnabled = enabled;

        if (enabled)
        {
            photonRecorder.RestartRecording();
            LogInfo($"Photon Recorder active & transmitting on '{label}'.");
        }
        else
        {
            LogInfo("Photon Recorder muted/disabled.");
        }
    }

    private void Update()
    {
        pollTimer += Time.deltaTime;
        if (pollTimer >= Mathf.Max(0.05f, crossScenePollInterval))
        {
            pollTimer = 0f;
            string savedLabel = VoiceAudioSettingsUI.GetSavedMicrophoneName();
            bool savedEnabled = VoiceAudioSettingsUI.GetSavedMicrophoneEnabled();
            if (!hasLastKnownState || savedLabel != lastKnownLabel || savedEnabled != lastKnownEnabled)
            {
                LogInfo($"Detected PlayerPrefs change across scenes -> '{savedLabel}', enabled={savedEnabled}");
                ApplyVoiceState(savedLabel, savedEnabled);
            }
        }

        ResolveLocalReferences();

        float targetLevel = 0f;
        if (micEnabled && isRecording && micClip != null && !string.IsNullOrEmpty(resolvedDeviceName))
        {
            targetLevel = SampleMicVolume();
        }

        float lerpT = 1f - Mathf.Exp(-Mathf.Max(1f, smoothSpeed) * Time.deltaTime);
        currentVolume01 = Mathf.Clamp01(Mathf.Lerp(currentVolume01, targetLevel, lerpT));

        PushVolumeToDots(currentVolume01);
    }

    private float SampleMicVolume()
    {
        if (!Microphone.IsRecording(resolvedDeviceName))
        {
            LogReason($"Microphone.IsRecording('{resolvedDeviceName}') returned false unexpectedly.");
            isRecording = false;
            return 0f;
        }

        int micPos = Microphone.GetPosition(resolvedDeviceName);
        lastMicPosition = micPos;

        if (micPos <= 0 || micClip.samples <= 0)
        {
            zeroPosWarningTimer += Time.deltaTime;
            if (zeroPosWarningTimer >= 2f)
            {
                zeroPosWarningTimer = 0f;
                LogReason($"Microphone.GetPosition('{resolvedDeviceName}') is still {micPos} (no audio frames captured yet).");
            }
            return 0f;
        }

        zeroPosWarningTimer = 0f;

        int win = Mathf.Clamp(sampleWindow, 32, micClip.samples);
        if (sampleBuffer == null || sampleBuffer.Length != win)
            sampleBuffer = new float[win];

        int startPos = micPos - win;
        if (startPos < 0)
            startPos += micClip.samples;

        bool gotData = micClip.GetData(sampleBuffer, startPos);
        if (!gotData)
        {
            LogReason($"micClip.GetData failed at startPos={startPos}, win={win}.");
            return 0f;
        }

        float peak = 0f;
        float sumSq = 0f;
        for (int i = 0; i < win; i++)
        {
            float s = sampleBuffer[i];
            float abs = s < 0f ? -s : s;
            if (abs > peak)
                peak = abs;
            sumSq += s * s;
        }

        float rms = Mathf.Sqrt(sumSq / win);
        float combined = Mathf.Max(peak, rms * 1.6f);
        return Mathf.Clamp01(combined * Mathf.Max(0f, micGain));
    }

    private void PushVolumeToDots(float normalizedLevel)
    {
        if (micLevelDots != null)
        {
            micLevelDots.SetExternalVolume(normalizedLevel, micEnabled);
        }
    }
}