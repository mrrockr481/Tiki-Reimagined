using System;
using UnityEngine;
using TMPro;
using Photon.Pun;
using Photon.Realtime;

public class PhotonAuthConnector : MonoBehaviourPunCallbacks
{
    public static PhotonAuthConnector Instance { get; private set; }

    public static event Action OnLobbyReady;
    public static event Action<string> OnStatusChanged;

    [Header("Connection")]
    [SerializeField] private string gameVersion = "1.0";
    [Tooltip("Leave blank to use PhotonServerSettings, or set 'eu' or 'asia'.")]
    [SerializeField] private string fixedRegionOverride = "";
    [SerializeField] private bool autoConnectOnStart = true;
    [SerializeField] private bool autoJoinLobby = true;
    [SerializeField] private bool syncScene = true;
    [SerializeField] private float connectTimeoutSeconds = 10f;
    [SerializeField] private bool logDiagnostics = true;

    [Header("Authentication")]
    [Tooltip("Keep false when Custom Auth is disabled on the Photon Dashboard.")]
    [SerializeField] private bool useCustomAuthentication = false;
    [SerializeField] private CustomAuthenticationType customAuthType = CustomAuthenticationType.Custom;
    [SerializeField] private string tokenKey = "token";
    [SerializeField] private float authWaitSeconds = 2f;

    [Header("Optional UI")]
    [SerializeField] private TMP_Text statusLabel;

    private string authUserId = "";
    private string authToken = "";
    private bool hasAuthCredentials;
    private bool manualDisconnect;
    private bool isConnecting;
    private float connectTimer;
    private Coroutine connectCoroutine;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        PhotonNetwork.AutomaticallySyncScene = syncScene;

        SavedPlayerAccount account = PlayerAccountStorage.LoadOrCreateAccount();
        authUserId = account.accountId;
        PhotonNetwork.NickName = account.displayName;
    }

    public override void OnEnable()
    {
        base.OnEnable();
        PlayFabAccountManager.OnPlayFabSessionReady += HandlePlayFabSessionReady;
        PlayerAccountStorage.OnAccountSaved += HandleAccountSaved;
    }

    public override void OnDisable()
    {
        base.OnDisable();
        PlayFabAccountManager.OnPlayFabSessionReady -= HandlePlayFabSessionReady;
        PlayerAccountStorage.OnAccountSaved -= HandleAccountSaved;
    }

    private void Start()
    {
        if (autoConnectOnStart)
            BeginConnect();
    }

    private void Update()
    {
        if (!isConnecting)
        {
            connectTimer = 0f;
            return;
        }

        if (PhotonNetwork.IsConnectedAndReady)
        {
            isConnecting = false;
            connectTimer = 0f;
            return;
        }

        connectTimer += Time.unscaledDeltaTime;
        if (connectTimer >= connectTimeoutSeconds)
        {
            isConnecting = false;
            connectTimer = 0f;
            string stateInfo = PhotonNetwork.NetworkClientState.ToString();
            string regionInfo = string.IsNullOrEmpty(PhotonNetwork.CloudRegion) ? "none" : PhotonNetwork.CloudRegion;
            LogDiag($"Timed out | State={stateInfo} | CloudRegion={regionInfo} | IsConnected={PhotonNetwork.IsConnected}");
            SetStatus($"Timed out ({stateInfo}). Check App ID, region, or network.");
        }
    }

    private void HandleAccountSaved(SavedPlayerAccount account)
    {
        if (account == null) return;
        authUserId = account.accountId;
        PhotonNetwork.NickName = account.displayName;
    }

    public void RefreshDisplayName()
    {
        SavedPlayerAccount account = PlayerAccountStorage.LoadOrCreateAccount();
        PhotonNetwork.NickName = account.displayName;
    }

    public void SetAndSaveDisplayName(string newName)
    {
        PlayerAccountStorage.SetDisplayName(newName);
        RefreshDisplayName();
    }

    private void HandlePlayFabSessionReady(string playFabId, string sessionTicket)
    {
        string cleanId = string.IsNullOrWhiteSpace(playFabId) ? "" : playFabId.Trim();
        string cleanTicket = string.IsNullOrWhiteSpace(sessionTicket) ? "" : sessionTicket.Trim();

        if (!string.IsNullOrEmpty(cleanId))
        {
            authUserId = cleanId;
            PlayerAccountStorage.LinkPlayFabAccountId(cleanId);

            authToken = cleanTicket;
            hasAuthCredentials = !string.IsNullOrEmpty(cleanTicket);

            if (useCustomAuthentication && !isConnecting && !PhotonNetwork.IsConnected && !manualDisconnect)
                BeginConnect();
        }
    }

    public void BeginConnect()
    {
        manualDisconnect = false;
        RefreshDisplayName();

        if (PhotonNetwork.IsConnectedAndReady)
        {
            isConnecting = false;
            connectTimer = 0f;
            if (autoJoinLobby && !PhotonNetwork.InLobby && !PhotonNetwork.InRoom)
                PhotonNetwork.JoinLobby();
            SetStatus($"Connected as {PhotonNetwork.NickName}.");
            return;
        }

        if (isConnecting)
            return;

        if (connectCoroutine != null)
        {
            StopCoroutine(connectCoroutine);
            connectCoroutine = null;
        }

        connectCoroutine = StartCoroutine(ConnectFlow());
    }

    public void Disconnect()
    {
        manualDisconnect = true;
        isConnecting = false;
        connectTimer = 0f;

        if (connectCoroutine != null)
        {
            StopCoroutine(connectCoroutine);
            connectCoroutine = null;
        }

        if (PhotonNetwork.IsConnected)
        {
            SetStatus("Disconnecting...");
            PhotonNetwork.Disconnect();
        }
        else
        {
            SetStatus("Disconnected.");
        }
    }

    private System.Collections.IEnumerator ConnectFlow()
    {
        isConnecting = true;
        connectTimer = 0f;
        RefreshDisplayName();

        if (useCustomAuthentication && !hasAuthCredentials)
        {
            float timer = 0f;
            SetStatus("Waiting for auth credentials...");
            while (!hasAuthCredentials && timer < authWaitSeconds && !manualDisconnect)
            {
                timer += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        if (manualDisconnect || PhotonNetwork.IsConnected)
        {
            isConnecting = false;
            connectCoroutine = null;
            yield break;
        }

        AppSettings appSettings = PhotonNetwork.PhotonServerSettings != null
            ? PhotonNetwork.PhotonServerSettings.AppSettings
            : null;

        if (appSettings == null)
        {
            isConnecting = false;
            SetStatus("Missing PhotonServerSettings.");
            LogDiag("PhotonServerSettings is null.");
            connectCoroutine = null;
            yield break;
        }

        if (string.IsNullOrWhiteSpace(appSettings.AppIdRealtime))
        {
            isConnecting = false;
            SetStatus("App Id Realtime is empty in PhotonServerSettings.");
            LogDiag("AppIdRealtime is empty.");
            connectCoroutine = null;
            yield break;
        }

        if (!appSettings.UseNameServer && string.IsNullOrWhiteSpace(appSettings.Server))
        {
            isConnecting = false;
            SetStatus("Enable Use Name Server in PhotonServerSettings or set Server address.");
            LogDiag("UseNameServer is false and Server address is empty.");
            connectCoroutine = null;
            yield break;
        }

        BuildAuthValues();
        PhotonNetwork.GameVersion = gameVersion;

        if (!string.IsNullOrWhiteSpace(fixedRegionOverride))
            appSettings.FixedRegion = fixedRegionOverride.Trim();

        SetStatus("Connecting to Photon...");
        LogDiag($"Calling ConnectUsingSettings() | UseNameServer={appSettings.UseNameServer} | FixedRegion='{appSettings.FixedRegion}' | NickName='{PhotonNetwork.NickName}'");

        bool started = PhotonNetwork.ConnectUsingSettings();
        if (!started)
        {
            isConnecting = false;
            SetStatus("ConnectUsingSettings returned false. Check PhotonServerSettings.");
            LogDiag("ConnectUsingSettings() returned false.");
        }

        connectCoroutine = null;
    }

    private void BuildAuthValues()
    {
        SavedPlayerAccount account = PlayerAccountStorage.LoadOrCreateAccount();
        string resolvedUserId = !string.IsNullOrWhiteSpace(authUserId) ? authUserId.Trim() : account.accountId;

        if (!useCustomAuthentication)
        {
            PhotonNetwork.AuthValues = new AuthenticationValues(resolvedUserId);
            return;
        }

        AuthenticationValues values = new AuthenticationValues(resolvedUserId);
        values.AuthType = customAuthType;

        if (!string.IsNullOrWhiteSpace(tokenKey) && !string.IsNullOrWhiteSpace(authToken))
        {
            values.AddAuthParameter(tokenKey.Trim(), authToken.Trim());
        }

        PhotonNetwork.AuthValues = values;
    }

    public override void OnConnectedToMaster()
    {
        isConnecting = false;
        connectTimer = 0f;
        RefreshDisplayName();
        LogDiag($"OnConnectedToMaster as '{PhotonNetwork.NickName}' on region '{PhotonNetwork.CloudRegion}'");
        SetStatus($"Connected as {PhotonNetwork.NickName} ({PhotonNetwork.CloudRegion}).");

        if (autoJoinLobby && !PhotonNetwork.InLobby && !PhotonNetwork.InRoom)
        {
            SetStatus("Joining lobby...");
            PhotonNetwork.JoinLobby();
        }
    }

    public override void OnJoinedLobby()
    {
        isConnecting = false;
        connectTimer = 0f;
        RefreshDisplayName();
        LogDiag($"OnJoinedLobby as '{PhotonNetwork.NickName}'");
        SetStatus($"In lobby ({PhotonNetwork.NickName}).");
        OnLobbyReady?.Invoke();
    }

    public override void OnJoinedRoom()
    {
        isConnecting = false;
        connectTimer = 0f;
        if (PhotonNetwork.CurrentRoom != null)
            SetStatus($"In room: {PhotonNetwork.CurrentRoom.Name}");
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        isConnecting = false;
        connectTimer = 0f;
        LogDiag($"OnDisconnected: {cause} | State: {PhotonNetwork.NetworkClientState}");
        SetStatus($"Disconnected ({cause}).");

        if (!manualDisconnect && autoConnectOnStart && cause != DisconnectCause.DisconnectByClientLogic)
            BeginConnect();
    }

    public override void OnCustomAuthenticationFailed(string debugMessage)
    {
        isConnecting = false;
        connectTimer = 0f;
        LogDiag($"OnCustomAuthenticationFailed: {debugMessage}");
        SetStatus($"Custom auth failed: {debugMessage}");
    }

    private void LogDiag(string msg)
    {
        if (logDiagnostics)
            Debug.Log($"[PhotonAuthConnector] {msg}", this);
    }

    private void SetStatus(string text)
    {
        if (statusLabel != null)
            statusLabel.text = text;
        OnStatusChanged?.Invoke(text);
    }
}