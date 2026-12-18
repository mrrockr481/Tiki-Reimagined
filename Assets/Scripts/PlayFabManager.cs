using System;
using System.Collections.Generic;
using UnityEngine;
using PlayFab;
using PlayFab.ClientModels;

public class PlayFabManager : MonoBehaviour
{
    public static PlayFabManager Instance { get; private set; }

    [Header("PlayFab Login")]
    [SerializeField] private string titleIdOverride = "";
    [SerializeField] private bool autoLoginOnStart = true;
    [SerializeField] private string equippedUserDataKey = "EquippedCosmetics";

    [Header("409 Conflict Recovery")]
    [Tooltip("Optional custom ID override. Leave empty to use saved account/device ID.")]
    [SerializeField] private string customIdOverride = "";
    [Tooltip("If true and a 409 conflict occurs, retries with a unique suffix so testing does not get blocked.")]
    [SerializeField] private bool fallbackToUniqueIdOnConflict = true;

    [Header("Photon Auth Link")]
    [SerializeField] private PhotonRoomManager photonRoomManager;
    [SerializeField] private bool connectPhotonAfterToken = false;

    [Header("Default Cosmetics")]
    [SerializeField] private string[] defaultEquippedCosmetics;

    public event Action<IReadOnlyList<string>> OnEquippedCosmeticsChanged;

    private readonly List<string> currentEquippedIds = new List<string>();
    public IReadOnlyList<string> CurrentEquippedIds => currentEquippedIds;
    public string PlayFabId { get; private set; }
    public string PhotonToken { get; private set; }
    public bool IsLoggedIn { get; private set; }

    private string activeCustomId;
    private bool retriedWithoutCreateAccount;
    private bool retriedWithUniqueId;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (photonRoomManager == null)
            photonRoomManager = FindObjectOfType<PhotonRoomManager>();

        if (defaultEquippedCosmetics != null)
        {
            for (int i = 0; i < defaultEquippedCosmetics.Length; i++)
            {
                string id = defaultEquippedCosmetics[i]?.Trim();
                if (!string.IsNullOrEmpty(id) && !currentEquippedIds.Contains(id))
                    currentEquippedIds.Add(id);
            }
        }
    }

    private void Start()
    {
        if (!string.IsNullOrEmpty(titleIdOverride))
            PlayFabSettings.staticSettings.TitleId = titleIdOverride;

        if (autoLoginOnStart)
            LoginWithDeviceId();
    }

    public void LoginWithDeviceId()
    {
        SavedPlayerAccount savedAccount = PlayerAccountStorage.LoadOrCreateAccount();

        if (string.IsNullOrEmpty(PlayFabSettings.staticSettings.TitleId))
        {
            Debug.LogWarning("PlayFab TitleId is not set.");
            OnEquippedCosmeticsChanged?.Invoke(currentEquippedIds);
            return;
        }

        retriedWithoutCreateAccount = false;
        retriedWithUniqueId = false;

        activeCustomId = !string.IsNullOrWhiteSpace(customIdOverride)
            ? customIdOverride.Trim()
            : (!string.IsNullOrWhiteSpace(savedAccount.accountId)
                ? savedAccount.accountId
                : SystemInfo.deviceUniqueIdentifier);

        SendLoginRequest(activeCustomId, createAccount: true);
    }

    private void SendLoginRequest(string customId, bool createAccount)
    {
        var request = new LoginWithCustomIDRequest
        {
            CustomId = customId,
            CreateAccount = createAccount
        };

        PlayFabClientAPI.LoginWithCustomID(request, OnLoginSuccess, OnLoginError);
    }

    private void OnLoginError(PlayFabError error)
    {
        bool isConflict = error.HttpCode == 409 || error.Error == PlayFabErrorCode.AccountAlreadyLinked;

        if (isConflict && !retriedWithoutCreateAccount)
        {
            retriedWithoutCreateAccount = true;
            SendLoginRequest(activeCustomId, createAccount: false);
            return;
        }

        if (isConflict && fallbackToUniqueIdOnConflict && !retriedWithUniqueId)
        {
            retriedWithUniqueId = true;
            activeCustomId = $"{activeCustomId}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
            SendLoginRequest(activeCustomId, createAccount: true);
            return;
        }

        OnPlayFabError(error);
    }

    private void OnLoginSuccess(LoginResult result)
    {
        PlayFabId = result.PlayFabId;
        IsLoggedIn = true;

        if (!string.IsNullOrWhiteSpace(PlayFabId))
            PlayerAccountStorage.LinkPlayFabAccountId(PlayFabId);

        LoadEquippedCosmetics();
        RequestPhotonAuthenticationToken();
    }

    public void RequestPhotonAuthenticationToken()
    {
        if (!IsLoggedIn) return;

        var request = new GetPhotonAuthenticationTokenRequest
        {
            PhotonApplicationId = Photon.Pun.PhotonNetwork.PhotonServerSettings?.AppSettings?.AppIdRealtime
        };

        PlayFabClientAPI.GetPhotonAuthenticationToken(request, OnPhotonTokenSuccess, OnPlayFabError);
    }

    private void OnPhotonTokenSuccess(GetPhotonAuthenticationTokenResult result)
    {
        PhotonToken = result.PhotonCustomAuthenticationToken;

        if (photonRoomManager != null)
            photonRoomManager.AuthenticateWithPlayFab(PlayFabId, PhotonToken, connectPhotonAfterToken);
    }

    public void LoadEquippedCosmetics()
    {
        if (!IsLoggedIn)
        {
            OnEquippedCosmeticsChanged?.Invoke(currentEquippedIds);
            return;
        }

        var request = new GetUserDataRequest
        {
            Keys = new List<string> { equippedUserDataKey }
        };

        PlayFabClientAPI.GetUserData(request, OnGetUserDataSuccess, OnPlayFabError);
    }

    private void OnGetUserDataSuccess(GetUserDataResult result)
    {
        currentEquippedIds.Clear();

        if (result.Data != null &&
            result.Data.TryGetValue(equippedUserDataKey, out UserDataRecord record) &&
            !string.IsNullOrEmpty(record.Value))
        {
            string[] split = record.Value.Split(',');
            foreach (string raw in split)
            {
                string trimmed = raw.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !currentEquippedIds.Contains(trimmed))
                    currentEquippedIds.Add(trimmed);
            }
        }
        else if (defaultEquippedCosmetics != null)
        {
            foreach (string raw in defaultEquippedCosmetics)
            {
                string trimmed = raw?.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !currentEquippedIds.Contains(trimmed))
                    currentEquippedIds.Add(trimmed);
            }
        }

        OnEquippedCosmeticsChanged?.Invoke(currentEquippedIds);
    }

    public void EquipCosmetic(string cosmeticId, bool exclusiveInCategory = false, IEnumerable<string> categoryIds = null)
    {
        if (string.IsNullOrWhiteSpace(cosmeticId)) return;
        string cleanId = cosmeticId.Trim();

        if (exclusiveInCategory && categoryIds != null)
        {
            foreach (string id in categoryIds)
                currentEquippedIds.Remove(id);
        }

        if (!currentEquippedIds.Contains(cleanId))
            currentEquippedIds.Add(cleanId);

        NotifyAndSave();
    }

    public void UnequipCosmetic(string cosmeticId)
    {
        if (string.IsNullOrWhiteSpace(cosmeticId)) return;
        if (currentEquippedIds.Remove(cosmeticId.Trim()))
            NotifyAndSave();
    }

    private void NotifyAndSave()
    {
        OnEquippedCosmeticsChanged?.Invoke(currentEquippedIds);

        if (!IsLoggedIn) return;

        string serialized = string.Join(",", currentEquippedIds);
        var request = new UpdateUserDataRequest
        {
            Data = new Dictionary<string, string>
            {
                { equippedUserDataKey, serialized }
            }
        };

        PlayFabClientAPI.UpdateUserData(request, _ => { }, OnPlayFabError);
    }

    private void OnPlayFabError(PlayFabError error)
    {
        Debug.LogWarning($"PlayFab error: {error.GenerateErrorReport()}");
        OnEquippedCosmeticsChanged?.Invoke(currentEquippedIds);
    }
}