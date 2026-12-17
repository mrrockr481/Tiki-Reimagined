using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Photon.Pun;
#if PLAYFAB_CLIENT_SDK || PLAYFAB || ENABLE_PLAYFABCLIENT_API
using PlayFab;
using PlayFab.ClientModels;
#endif

public class PlayFabAccountManager : MonoBehaviour
{
    private const string PrefCustomIdKey = "PlayFab_DeviceCustomId";
    private const string PrefPlayFabIdKey = "PlayFab_SavedPlayFabId";

    public static PlayFabAccountManager Instance { get; private set; }

    public static event Action<string> OnPlayFabLoggedIn;
    public static event Action<string, string> OnPlayFabSessionReady;
    public static event Action<string> OnPlayFabStatusChanged;

    [Header("PlayFab Settings")]
    [Tooltip("Optional override. Normally set in PlayFabSharedSettings in the Editor.")]
    [SerializeField] private string titleIdOverride = "";
    [SerializeField] private bool autoLoginOnStart = true;
    [SerializeField] private bool createAccountIfMissing = true;
    [Tooltip("If PlayFab SDK or define is not active yet, still generate a local ID so the game does not block.")]
    [SerializeField] private bool useLocalFallbackWhenSdkMissing = true;

    [Header("Optional UI")]
    [SerializeField] private TMP_Text accountStatusText;
    [SerializeField] private TMP_Text playFabIdText;
    [SerializeField] private Button retryLoginButton;

    public string PlayFabId { get; private set; } = "";
    public string SessionTicket { get; private set; } = "";
    public bool IsLoggedIn { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (retryLoginButton != null)
        {
            retryLoginButton.onClick.RemoveListener(LoginWithDeviceId);
            retryLoginButton.onClick.AddListener(LoginWithDeviceId);
        }
    }

    private void OnEnable()
    {
        PlayerNameManager.OnDisplayNameChanged += SyncDisplayNameToPlayFab;
    }

    private void OnDisable()
    {
        PlayerNameManager.OnDisplayNameChanged -= SyncDisplayNameToPlayFab;
    }

    private void Start()
    {
        if (autoLoginOnStart)
            LoginWithDeviceId();
    }

    private string GetOrCreateDeviceId()
    {
        string customId = PlayerPrefs.GetString(PrefCustomIdKey, "");
        if (string.IsNullOrWhiteSpace(customId))
        {
            customId = SystemInfo.deviceUniqueIdentifier;
            if (string.IsNullOrWhiteSpace(customId) || customId == SystemInfo.unsupportedIdentifier)
                customId = Guid.NewGuid().ToString("N");

            PlayerPrefs.SetString(PrefCustomIdKey, customId);
            PlayerPrefs.Save();
        }
        return customId;
    }

    public void LoginWithDeviceId()
    {
        string customId = GetOrCreateDeviceId();

#if PLAYFAB_CLIENT_SDK || PLAYFAB || ENABLE_PLAYFABCLIENT_API
        if (!string.IsNullOrWhiteSpace(titleIdOverride))
            PlayFabSettings.staticSettings.TitleId = titleIdOverride.Trim();

        if (string.IsNullOrWhiteSpace(PlayFabSettings.staticSettings.TitleId))
        {
            SetStatus("PlayFab TitleId not set yet.");
            return;
        }

        SetStatus("Logging into PlayFab...");

        var request = new LoginWithCustomIDRequest
        {
            CustomId = customId,
            CreateAccount = createAccountIfMissing
        };

        PlayFabClientAPI.LoginWithCustomID(request, OnLoginSuccess, OnLoginFailure);
#else
        if (useLocalFallbackWhenSdkMissing)
        {
            IsLoggedIn = false;
            PlayFabId = "LOCAL_" + customId.Substring(0, Mathf.Min(8, customId.Length));
            SessionTicket = "";

            if (playFabIdText != null)
                playFabIdText.text = $"ID: {PlayFabId}";

            ApplySavedName();
            SetStatus("Local mode (PlayFab SDK/define not active).");
            OnPlayFabLoggedIn?.Invoke(PlayFabId);
            OnPlayFabSessionReady?.Invoke(PlayFabId, SessionTicket);
        }
        else
        {
            SetStatus("PlayFab SDK define not active. Add PLAYFAB in Player Settings.");
        }
#endif
    }

    public void SyncDisplayNameToPlayFab(string newDisplayName)
    {
        if (string.IsNullOrWhiteSpace(newDisplayName)) return;
        PhotonNetwork.NickName = newDisplayName.Trim();

#if PLAYFAB_CLIENT_SDK || PLAYFAB || ENABLE_PLAYFABCLIENT_API
        if (!IsLoggedIn || !PlayFabClientAPI.IsClientLoggedIn()) return;

        var request = new UpdateUserTitleDisplayNameRequest
        {
            DisplayName = newDisplayName.Trim()
        };

        PlayFabClientAPI.UpdateUserTitleDisplayName(
            request,
            result => SetStatus($"PlayFab name updated: {result.DisplayName}"),
            error => SetStatus($"Name sync issue: {error.ErrorMessage}")
        );
#endif
    }

    private void ApplySavedName()
    {
        string savedName = PlayerPrefs.GetString("PlayerUI_DisplayName", "");
        if (!string.IsNullOrWhiteSpace(savedName))
            PhotonNetwork.NickName = savedName.Trim();
    }

#if PLAYFAB_CLIENT_SDK || PLAYFAB || ENABLE_PLAYFABCLIENT_API
    private void OnLoginSuccess(LoginResult result)
    {
        IsLoggedIn = true;
        PlayFabId = result.PlayFabId ?? "";
        SessionTicket = result.SessionTicket ?? "";

        PlayerPrefs.SetString(PrefPlayFabIdKey, PlayFabId);
        PlayerPrefs.Save();

        if (playFabIdText != null)
            playFabIdText.text = $"ID: {PlayFabId}";

        SetStatus("Logged into PlayFab.");
        ApplySavedName();

        string savedName = PlayerPrefs.GetString("PlayerUI_DisplayName", "");
        if (!string.IsNullOrWhiteSpace(savedName))
            SyncDisplayNameToPlayFab(savedName.Trim());

        OnPlayFabLoggedIn?.Invoke(PlayFabId);
        OnPlayFabSessionReady?.Invoke(PlayFabId, SessionTicket);
    }

    private void OnLoginFailure(PlayFabError error)
    {
        IsLoggedIn = false;
        SessionTicket = "";
        SetStatus($"PlayFab login failed: {error.ErrorMessage}");
    }
#endif

    private void SetStatus(string message)
    {
        if (accountStatusText != null)
            accountStatusText.text = message;

        OnPlayFabStatusChanged?.Invoke(message);
    }
}