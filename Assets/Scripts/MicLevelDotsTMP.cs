using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class MicLevelDotsTMP : MonoBehaviour
{
    [Header("VoiceChatManager Link")]
    [Tooltip("Optional: VoiceChatManager in the same scene. Auto-found if left empty.")]
    [SerializeField] private VoiceChatManager voiceChatManager;

    [Header("Dot Intensity & Smoothing")]
    [Tooltip("Extra intensity multiplier applied on top of VoiceChatManager's level.")]
    [SerializeField] private float micIntensity = 1.0f;
    [SerializeField] private float smoothSpeed = 14f;
    [SerializeField] private bool enableReasonLogs = true;

    [Header("TMP Dots List (Default 4, Supports 6+)")]
    [Tooltip("List of TMP_Text dots in order from 1 to max. Defaults to 4; add 6+ as needed.")]
    [SerializeField] private List<TMP_Text> dotTexts = new List<TMP_Text>(4) { null, null, null, null };
    [Min(1)]
    [SerializeField] private int maxActiveDots = 4;
    [SerializeField] private string dotCharacter = "●";

    [Header("Color Zone Dot Counts (From Dot 1 Upward)")]
    [Tooltip("How many dots from the start are Green.")]
    [Min(0)]
    [SerializeField] private int greenDotCount = 2;
    [Tooltip("How many dots after Green are Yellow.")]
    [Min(0)]
    [SerializeField] private int yellowDotCount = 1;
    [Tooltip("How many dots after Yellow are Red.")]
    [Min(0)]
    [SerializeField] private int redDotCount = 1;

    [Header("Dot Colors")]
    [SerializeField] private Color greenColor = new Color(0.20f, 0.90f, 0.35f, 1f);
    [SerializeField] private Color yellowColor = new Color(1.00f, 0.85f, 0.15f, 1f);
    [SerializeField] private Color redColor = new Color(1.00f, 0.22f, 0.22f, 1f);
    [SerializeField] private Color inactiveDotColor = new Color(0.30f, 0.32f, 0.36f, 0.45f);

    private float incomingVolume01;
    private float smoothedLevel;
    private bool micActive = true;
    private float lastExternalPushTime = -10f;
    private bool loggedMissingDots;

    private void Reset()
    {
        if (dotTexts == null)
            dotTexts = new List<TMP_Text>(4);

        while (dotTexts.Count < 4)
            dotTexts.Add(null);

        maxActiveDots = 4;
        greenDotCount = 2;
        yellowDotCount = 1;
        redDotCount = 1;
    }

    private void Awake()
    {
        if (dotTexts == null)
            dotTexts = new List<TMP_Text>(4);

        if (voiceChatManager == null)
            voiceChatManager = GetComponent<VoiceChatManager>() ?? FindObjectOfType<VoiceChatManager>();

        ValidateDotsAndLog();
        ApplyDotsVisual(0);
    }

    private void ValidateDotsAndLog()
    {
        if (!enableReasonLogs || loggedMissingDots)
            return;

        if (dotTexts == null || dotTexts.Count == 0)
        {
            loggedMissingDots = true;
            Debug.LogWarning("[MicLevelDotsTMP] Reason: dotTexts list is empty; no TMP_Text dots to color.", this);
            return;
        }

        int nullCount = 0;
        for (int i = 0; i < dotTexts.Count; i++)
        {
            if (dotTexts[i] == null)
                nullCount++;
        }

        if (nullCount > 0)
        {
            loggedMissingDots = true;
            Debug.LogWarning($"[MicLevelDotsTMP] Reason: {nullCount} of {dotTexts.Count} entries in dotTexts are unassigned (None).", this);
        }
    }

    public void ApplySavedMicrophoneState(string selectedLabel, bool isMicEnabled)
    {
        micActive = isMicEnabled;
        if (!micActive)
        {
            incomingVolume01 = 0f;
            smoothedLevel = 0f;
            ApplyDotsVisual(0);
        }
    }

    public void SetExternalVolume(float level01, bool enabled)
    {
        micActive = enabled;
        incomingVolume01 = enabled ? Mathf.Clamp01(level01 * Mathf.Max(0f, micIntensity)) : 0f;
        lastExternalPushTime = Time.time;
    }

    public void SetMicIntensity(float value)
    {
        micIntensity = Mathf.Max(0f, value);
    }

    private void Update()
    {
        int totalDots = dotTexts != null ? dotTexts.Count : 0;
        if (totalDots == 0)
            return;

        if (voiceChatManager == null)
            voiceChatManager = GetComponent<VoiceChatManager>() ?? FindObjectOfType<VoiceChatManager>();

        float raw = 0f;
        if (micActive)
        {
            if (Time.time - lastExternalPushTime <= 0.25f)
            {
                raw = incomingVolume01;
            }
            else if (voiceChatManager != null)
            {
                raw = Mathf.Clamp01(voiceChatManager.CurrentVolume01 * Mathf.Max(0f, micIntensity));
            }
        }

        float t = 1f - Mathf.Exp(-Mathf.Max(1f, smoothSpeed) * Time.deltaTime);
        smoothedLevel = Mathf.Lerp(smoothedLevel, raw, t);

        int clampedMax = Mathf.Clamp(maxActiveDots, 1, totalDots);
        int litCount = smoothedLevel <= 0.02f
            ? 0
            : Mathf.Clamp(Mathf.CeilToInt(smoothedLevel * clampedMax), 1, clampedMax);

        ApplyDotsVisual(litCount);
    }

    private void ApplyDotsVisual(int litCount)
    {
        if (dotTexts == null || dotTexts.Count == 0)
            return;

        int totalDots = dotTexts.Count;
        int allowedMax = Mathf.Clamp(maxActiveDots, 1, totalDots);

        int greenEnd = Mathf.Max(0, greenDotCount);
        int yellowEnd = greenEnd + Mathf.Max(0, yellowDotCount);
        int redEnd = yellowEnd + Mathf.Max(0, redDotCount);

        for (int i = 0; i < totalDots; i++)
        {
            TMP_Text dot = dotTexts[i];
            if (dot == null)
                continue;

            if (!string.IsNullOrEmpty(dotCharacter))
                dot.text = dotCharacter;

            bool isAllowed = i < allowedMax;
            bool isLit = isAllowed && i < litCount;

            if (!isLit)
            {
                dot.color = inactiveDotColor;
            }
            else if (i < greenEnd)
            {
                dot.color = greenColor;
            }
            else if (i < yellowEnd)
            {
                dot.color = yellowColor;
            }
            else if (i < redEnd || redDotCount > 0)
            {
                dot.color = redColor;
            }
            else
            {
                dot.color = greenColor;
            }
        }
    }
}