using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Photon.Voice;
using Photon.Voice.Unity;

public class VoiceAudioSettingsUI : MonoBehaviour
{
    public enum AudioTargetMode
    {
        Microphone = 0,
        Headphones = 1
    }

    public const string SystemDefaultMicLabel = "System Default Mic";
    public const string DefaultHeadphonesLabel = "Default Headphones";

    public const string PrefModeKey = "VoiceUI_AudioTargetMode";
    public const string PrefMicEnabledKey = "VoiceUI_MicrophoneEnabled";
    public const string PrefHeadphonesEnabledKey = "VoiceUI_DefaultHeadphonesEnabled";
    public const string PrefMicKey = "VoiceUI_SelectedMicDevice";
    public const string PrefHeadphonesKey = "VoiceUI_SelectedHeadphonesDevice";

    public static event Action<string, bool> OnMicrophoneSelectionChanged;

    [Header("Enable Switches (Mic & Default Headphones)")]
    [SerializeField] private bool microphoneEnabled = true;
    [SerializeField] private bool defaultHeadphonesEnabled = true;
    [SerializeField] private Toggle microphoneEnableToggle;
    [SerializeField] private Toggle defaultHeadphonesEnableToggle;

    [Header("TMP Dropdowns (Uses AddComponent<TMP_Dropdown>())")]
    [SerializeField] private TMP_Dropdown topModeDropdown;
    [SerializeField] private TMP_Dropdown microphoneDropdown;
    [SerializeField] private TMP_Dropdown headphonesDropdown;

    [Header("Optional Target GameObjects for AddComponent<TMP_Dropdown>()")]
    [SerializeField] private GameObject microphoneDropdownTargetObject;
    [SerializeField] private GameObject headphonesDropdownTargetObject;

    [Header("Auto Shrink Text When Too Big")]
    [SerializeField] private bool autoShrinkText = true;
    [SerializeField] private float maxFontSize = 16f;
    [SerializeField] private float minFontSize = 8f;
    [Tooltip("Character count above which text starts shrinking toward Min Font Size.")]
    [SerializeField] private int shrinkAfterCharCount = 14;
    [Tooltip("Font size points removed per character past Shrink After Char Count.")]
    [SerializeField] private float shrinkStepPerChar = 1.1f;

    [Header("Connected Voice & Audio Components")]
    [Tooltip("Optional: drag VoiceChatManager here. Auto-found if left empty.")]
    [SerializeField] private VoiceChatManager voiceChatManager;
    [Tooltip("Optional: drag MicLevelDotsTMP here. Auto-found if left empty.")]
    [SerializeField] private MicLevelDotsTMP micLevelDots;
    [SerializeField] private Recorder voiceRecorder;
    [SerializeField] private AudioSource[] headphoneAudioSources;
    [SerializeField] private float defaultHeadphonesVolume = 1f;

    private readonly List<string> micOptions = new List<string>();
    private readonly List<string> headphoneOptions = new List<string>();
    private AudioTargetMode currentMode = AudioTargetMode.Microphone;
    private bool isSyncingUI;

    public static string GetSavedMicrophoneName()
    {
        string saved = PlayerPrefs.GetString(PrefMicKey, SystemDefaultMicLabel);
        return string.IsNullOrWhiteSpace(saved) ? SystemDefaultMicLabel : saved;
    }

    public static bool GetSavedMicrophoneEnabled()
    {
        return PlayerPrefs.GetInt(PrefMicEnabledKey, 1) == 1;
    }

    private void Awake()
    {
        ResolveLinkedComponents();
        LoadSavedSettings();
        EnsureDropdownsExist();
        KeepDropdownsEnabled();
        ConfigureDropdownTextAutoShrink(topModeDropdown);
        ConfigureDropdownTextAutoShrink(microphoneDropdown);
        ConfigureDropdownTextAutoShrink(headphonesDropdown);
        BindUIListeners();
        SyncUIToCurrentState();
    }

    private void OnEnable()
    {
        ResolveLinkedComponents();
        LoadSavedSettings();
        EnsureDropdownsExist();
        KeepDropdownsEnabled();
        ConfigureDropdownTextAutoShrink(topModeDropdown);
        ConfigureDropdownTextAutoShrink(microphoneDropdown);
        ConfigureDropdownTextAutoShrink(headphonesDropdown);
        SyncUIToCurrentState();

        ApplyMicrophoneEnabledState();
        ApplyHeadphonesEnabledState();
        RebuildMicrophoneDropdown();
        RebuildHeadphonesDropdown();
    }

    private void ResolveLinkedComponents()
    {
        if (voiceRecorder == null)
            voiceRecorder = FindObjectOfType<Recorder>();

        if (voiceChatManager == null)
            voiceChatManager = GetComponent<VoiceChatManager>() ?? FindObjectOfType<VoiceChatManager>();

        if (micLevelDots == null)
            micLevelDots = GetComponent<MicLevelDotsTMP>() ?? FindObjectOfType<MicLevelDotsTMP>();
    }

    private void NotifyConnectedMicSystems(string deviceName, bool isEnabled)
    {
        ResolveLinkedComponents();

        if (voiceChatManager != null)
            voiceChatManager.ApplyVoiceState(deviceName, isEnabled);

        if (micLevelDots != null)
            micLevelDots.ApplySavedMicrophoneState(deviceName, isEnabled);

        OnMicrophoneSelectionChanged?.Invoke(deviceName, isEnabled);
    }

    private void LoadSavedSettings()
    {
        currentMode = (AudioTargetMode)PlayerPrefs.GetInt(PrefModeKey, (int)AudioTargetMode.Microphone);
        microphoneEnabled = PlayerPrefs.GetInt(PrefMicEnabledKey, microphoneEnabled ? 1 : 0) == 1;
        defaultHeadphonesEnabled = PlayerPrefs.GetInt(PrefHeadphonesEnabledKey, defaultHeadphonesEnabled ? 1 : 0) == 1;
    }

    private void EnsureDropdownsExist()
    {
        if (topModeDropdown == null)
        {
            topModeDropdown = GetComponent<TMP_Dropdown>();
            if (topModeDropdown == null)
                topModeDropdown = gameObject.AddComponent<TMP_Dropdown>();
        }

        if (microphoneDropdown == null)
            microphoneDropdown = GetOrAddDropdown(microphoneDropdownTargetObject, avoidInstance: topModeDropdown);

        if (headphonesDropdown == null)
            headphonesDropdown = GetOrAddDropdown(headphonesDropdownTargetObject, avoidInstance: microphoneDropdown);
    }

    private TMP_Dropdown GetOrAddDropdown(GameObject targetOverride, TMP_Dropdown avoidInstance)
    {
        GameObject targetGo = targetOverride != null ? targetOverride : gameObject;
        TMP_Dropdown[] existing = targetGo.GetComponents<TMP_Dropdown>();

        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null && existing[i] != avoidInstance)
                return existing[i];
        }

        return targetGo.AddComponent<TMP_Dropdown>();
    }

    private void KeepDropdownsEnabled()
    {
        if (topModeDropdown != null)
        {
            topModeDropdown.gameObject.SetActive(true);
            topModeDropdown.interactable = true;
        }

        if (microphoneDropdown != null)
        {
            microphoneDropdown.gameObject.SetActive(true);
            microphoneDropdown.interactable = true;
        }

        if (headphonesDropdown != null)
        {
            headphonesDropdown.gameObject.SetActive(true);
            headphonesDropdown.interactable = true;
        }
    }

    private void ConfigureDropdownTextAutoShrink(TMP_Dropdown dropdown)
    {
        if (dropdown == null || !autoShrinkText) return;

        float safeMin = Mathf.Min(minFontSize, maxFontSize);
        float safeMax = Mathf.Max(minFontSize, maxFontSize);

        ApplyFontBoundsToText(dropdown.captionText, safeMin, safeMax);
        ApplyFontBoundsToText(dropdown.itemText, safeMin, safeMax);

        if (dropdown.template != null)
        {
            TMP_Text[] templateTexts = dropdown.template.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < templateTexts.Length; i++)
            {
                ApplyFontBoundsToText(templateTexts[i], safeMin, safeMax);
            }
        }
    }

    private void ApplyFontBoundsToText(TMP_Text tmpText, float safeMin, float safeMax)
    {
        if (tmpText == null) return;

        tmpText.fontSizeMin = safeMin;
        tmpText.fontSizeMax = safeMax;
        tmpText.fontSize = safeMax;
        tmpText.enableAutoSizing = true;
    }

    private void UpdateDropdownTextSizeForLabel(TMP_Dropdown dropdown, string labelText)
    {
        if (dropdown == null) return;

        float safeMin = Mathf.Min(minFontSize, maxFontSize);
        float safeMax = Mathf.Max(minFontSize, maxFontSize);

        if (!autoShrinkText)
        {
            if (dropdown.captionText != null)
            {
                dropdown.captionText.enableAutoSizing = false;
                dropdown.captionText.fontSize = safeMax;
            }
            return;
        }

        ConfigureDropdownTextAutoShrink(dropdown);

        if (dropdown.captionText == null) return;

        int safeLength = string.IsNullOrEmpty(labelText) ? 0 : labelText.Length;
        int threshold = Mathf.Max(1, shrinkAfterCharCount);

        if (safeLength <= threshold)
        {
            dropdown.captionText.fontSize = safeMax;
            return;
        }

        int extraChars = safeLength - threshold;
        float scaledSize = safeMax - (extraChars * shrinkStepPerChar);
        dropdown.captionText.fontSize = Mathf.Clamp(scaledSize, safeMin, safeMax);

        dropdown.captionText.ForceMeshUpdate();
        if (dropdown.captionText.isTextOverflowing)
        {
            dropdown.captionText.fontSize = Mathf.Max(safeMin, dropdown.captionText.fontSize - 2f);
            dropdown.captionText.ForceMeshUpdate();
        }
    }

    private void BindUIListeners()
    {
        topModeDropdown.onValueChanged.RemoveListener(OnTopModeChanged);
        microphoneDropdown.onValueChanged.RemoveListener(OnMicrophoneDropdownChanged);
        headphonesDropdown.onValueChanged.RemoveListener(OnHeadphonesDropdownChanged);

        topModeDropdown.onValueChanged.AddListener(OnTopModeChanged);
        microphoneDropdown.onValueChanged.AddListener(OnMicrophoneDropdownChanged);
        headphonesDropdown.onValueChanged.AddListener(OnHeadphonesDropdownChanged);

        if (microphoneEnableToggle != null)
        {
            microphoneEnableToggle.onValueChanged.RemoveListener(SetMicrophoneEnabled);
            microphoneEnableToggle.onValueChanged.AddListener(SetMicrophoneEnabled);
        }

        if (defaultHeadphonesEnableToggle != null)
        {
            defaultHeadphonesEnableToggle.onValueChanged.RemoveListener(SetDefaultHeadphonesEnabled);
            defaultHeadphonesEnableToggle.onValueChanged.AddListener(SetDefaultHeadphonesEnabled);
        }
    }

    private void SyncUIToCurrentState()
    {
        isSyncingUI = true;

        List<string> modeLabels = new List<string> { "Microphone", "Headphones" };
        topModeDropdown.ClearOptions();
        topModeDropdown.AddOptions(modeLabels);
        topModeDropdown.value = (int)currentMode;
        topModeDropdown.RefreshShownValue();
        UpdateDropdownTextSizeForLabel(topModeDropdown, modeLabels[(int)currentMode]);

        if (microphoneEnableToggle != null)
            microphoneEnableToggle.isOn = microphoneEnabled;

        if (defaultHeadphonesEnableToggle != null)
            defaultHeadphonesEnableToggle.isOn = defaultHeadphonesEnabled;

        isSyncingUI = false;
    }

    public void SetMicrophoneEnabled(bool enabled)
    {
        if (isSyncingUI) return;

        microphoneEnabled = enabled;
        PlayerPrefs.SetInt(PrefMicEnabledKey, microphoneEnabled ? 1 : 0);
        PlayerPrefs.Save();

        ApplyMicrophoneEnabledState();
        NotifyConnectedMicSystems(GetSavedMicrophoneName(), microphoneEnabled);
    }

    public void SetDefaultHeadphonesEnabled(bool enabled)
    {
        if (isSyncingUI) return;

        defaultHeadphonesEnabled = enabled;
        PlayerPrefs.SetInt(PrefHeadphonesEnabledKey, defaultHeadphonesEnabled ? 1 : 0);
        PlayerPrefs.Save();

        ApplyHeadphonesEnabledState();
    }

    private void ApplyMicrophoneEnabledState()
    {
        if (voiceRecorder == null)
            voiceRecorder = FindObjectOfType<Recorder>();

        if (voiceRecorder != null)
        {
            voiceRecorder.TransmitEnabled = microphoneEnabled;
            if (microphoneEnabled)
                voiceRecorder.RestartRecording();
        }
    }

    private void ApplyHeadphonesEnabledState()
    {
        AudioListener.volume = defaultHeadphonesEnabled ? defaultHeadphonesVolume : 0f;

        if (headphoneAudioSources != null)
        {
            for (int i = 0; i < headphoneAudioSources.Length; i++)
            {
                if (headphoneAudioSources[i] != null)
                    headphoneAudioSources[i].mute = !defaultHeadphonesEnabled;
            }
        }
    }

    private void OnTopModeChanged(int index)
    {
        if (isSyncingUI) return;

        currentMode = (AudioTargetMode)Mathf.Clamp(index, 0, 1);
        PlayerPrefs.SetInt(PrefModeKey, (int)currentMode);
        PlayerPrefs.Save();

        KeepDropdownsEnabled();
        string modeLabel = currentMode == AudioTargetMode.Microphone ? "Microphone" : "Headphones";
        UpdateDropdownTextSizeForLabel(topModeDropdown, modeLabel);
    }

    private void RebuildMicrophoneDropdown()
    {
        micOptions.Clear();
        micOptions.Add(SystemDefaultMicLabel);

        foreach (string mic in Microphone.devices)
        {
            if (!string.IsNullOrWhiteSpace(mic) && !micOptions.Contains(mic))
                micOptions.Add(mic);
        }

        string savedMic = GetSavedMicrophoneName();
        int selectedIndex = micOptions.IndexOf(savedMic);
        if (selectedIndex < 0) selectedIndex = 0;

        isSyncingUI = true;
        microphoneDropdown.ClearOptions();
        microphoneDropdown.AddOptions(micOptions);
        microphoneDropdown.value = selectedIndex;
        microphoneDropdown.RefreshShownValue();
        UpdateDropdownTextSizeForLabel(microphoneDropdown, micOptions[selectedIndex]);
        isSyncingUI = false;

        ApplyMicrophoneDevice(micOptions[selectedIndex], save: false);
    }

    private void RebuildHeadphonesDropdown()
    {
        headphoneOptions.Clear();
        headphoneOptions.Add(DefaultHeadphonesLabel);

        string savedHeadphones = PlayerPrefs.GetString(PrefHeadphonesKey, DefaultHeadphonesLabel);
        if (!string.IsNullOrWhiteSpace(savedHeadphones) && !headphoneOptions.Contains(savedHeadphones))
            headphoneOptions.Add(savedHeadphones);

        int selectedIndex = headphoneOptions.IndexOf(savedHeadphones);
        if (selectedIndex < 0) selectedIndex = 0;

        isSyncingUI = true;
        headphonesDropdown.ClearOptions();
        headphonesDropdown.AddOptions(headphoneOptions);
        headphonesDropdown.value = selectedIndex;
        headphonesDropdown.RefreshShownValue();
        UpdateDropdownTextSizeForLabel(headphonesDropdown, headphoneOptions[selectedIndex]);
        isSyncingUI = false;
    }

    private void OnMicrophoneDropdownChanged(int index)
    {
        if (isSyncingUI || index < 0 || index >= micOptions.Count) return;

        string chosen = micOptions[index];
        UpdateDropdownTextSizeForLabel(microphoneDropdown, chosen);
        ApplyMicrophoneDevice(chosen, save: true);
    }

    private void OnHeadphonesDropdownChanged(int index)
    {
        if (isSyncingUI || index < 0 || index >= headphoneOptions.Count) return;

        string chosen = headphoneOptions[index];
        UpdateDropdownTextSizeForLabel(headphonesDropdown, chosen);
        PlayerPrefs.SetString(PrefHeadphonesKey, chosen);
        PlayerPrefs.Save();
    }

    private void ApplyMicrophoneDevice(string deviceName, bool save)
    {
        if (save)
        {
            PlayerPrefs.SetString(PrefMicKey, deviceName);
            PlayerPrefs.Save();
        }

        if (voiceRecorder == null)
            voiceRecorder = FindObjectOfType<Recorder>();

        if (voiceRecorder != null)
        {
            voiceRecorder.MicrophoneDevice = deviceName == SystemDefaultMicLabel
                ? DeviceInfo.Default
                : new DeviceInfo(deviceName);

            if (microphoneEnabled)
                voiceRecorder.RestartRecording();
        }

        NotifyConnectedMicSystems(deviceName, microphoneEnabled);
    }
}