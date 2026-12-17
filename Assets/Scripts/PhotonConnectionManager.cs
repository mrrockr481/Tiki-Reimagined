using System;
using UnityEngine;
using TMPro;
using Photon.Pun;
using Photon.Realtime;

public class PhotonConnectionManager : MonoBehaviourPunCallbacks
{
    public enum PhotonAuthModeOption
    {
        CustomAuthentication,
        NoneOrDefault
    }

    public static PhotonConnectionManager Instance { get; private set; }

    public static event Action OnPhotonReadyInLobby;
    public static event Action<string> OnPhotonStatusChanged;

    [Header("Connection Settings")]
    [SerializeField] private string gameVersion = "1.0";
    [SerializeField] private bool autoConnectOnStart = true;
    [SerializeField] private bool automaticallySyncScene = true;
    [SerializeField] private bool autoJoinLobbyOnConnect = true;

    [Header("PlayFab Photon Auth (https://77103.playfabapi.com/photon/authenticate)")]
    [SerializeField] private PhotonAuthModeOption authMode = PhotonAuthModeOption.CustomAuthentication;
    [SerializeField] private CustomAuthenticationType customAuthType = CustomAuthenticationType.Custom;
    [SerializeField] private string playFabAuthUrl = "https://77103.playfabapi.com/photon/authenticate";
    [Tooltip("PlayFab Photon /photon/authenticate uses 'token' for the player's PlayFab SessionTicket.")]
    [SerializeField] private string tokenParameterKey = "token";
    [Tooltip("Optional fallback token if testing without PlayFab login.")]
    [SerializeField] private string fallbackCustomAuthToken = "";
    [SerializeField] private bool waitForPlayFabBeforeConnect = true;
    [SerializeField] private float playFabWaitTimeoutSeconds = 5f;

    [Header("Optional Status UI")]
    [SerializeField] private TMP_Text statusText;

    private bool isManualDisconnect;
    private string latestPlayFabId = "";
    private string latestPlayFabSessionTicket = "";
    private bool hasPlayFabSession;
    private Coroutine connectRoutine;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        PhotonNetwork.AutomaticallySyncScene = automaticallySyncScene;
    }

    private void OnEnable()
    {
        PlayFabAccountManager.OnPlayFabSessionReady += HandlePlayFabSessionReady;
    }

    private void OnDisable()
    {
        PlayFabAccountManager.OnPlayFabSessionReady -= HandlePlayFabSessionReady;
    }

    private void Start()
    {
        if (autoConnectOnStart)
            StartConnectSequence();
    }

    private void HandlePlayFabSessionReady(string playFabId, string sessionTicket)
    {
        latestPlayFabId = playFabId ?? "";
        latestPlayFabSessionTicket = sessionTicket ?? "";
        hasPlayFabSession = !string.IsNullOrWhiteSpace(latestPlayFabId) || !string.IsNullOrWhiteSpace(latestPlayFabSessionTicket);

        if (authMode == PhotonAuthModeOption.CustomAuthentication && !PhotonNetwork.IsConnected && !isManualDisconnect)
        {
            StartConnectSequence();
        }
    }

    public void ConnectToPhoton()
    {
        isManualDisconnect = false;
        ApplyPlayerNickname();

        if (PhotonNetwork.IsConnected)
        {
            if (autoJoinLobbyOnConnect && !PhotonNetwork.InLobby && !PhotonNetwork.InRoom)
                PhotonNetwork.JoinLobby();
            UpdateStatus("Connected to Photon.");
            return;
        }

        StartConnectSequence();
    }

    private void StartConnectSequence()
    {
        if (isManualDisconnect) return;

        if (connectRoutine != null)
        {
            StopCoroutine(connectRoutine);
            connectRoutine = null;
        }

        connectRoutine = StartCoroutine(ConnectRoutine());
    }

    private System.Collections.IEnumerator ConnectRoutine()
    {
        ApplyPlayerNickname();

        if (authMode == PhotonAuthModeOption.CustomAuthentication && waitForPlayFabBeforeConnect && !hasPlayFabSession)
        {
            float elapsed = 0f;
            UpdateStatus("Waiting for PlayFab session...");
            while (!hasPlayFabSession && elapsed < playFabWaitTimeoutSeconds && !isManualDisconnect)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        if (isManualDisconnect || PhotonNetwork.IsConnected)
        {
            connectRoutine = null;
            yield break;
        }

        ConfigureAuthenticationValues();
        PhotonNetwork.GameVersion = gameVersion;
        UpdateStatus("Connecting to Photon...");
        PhotonNetwork.ConnectUsingSettings();
        connectRoutine = null;
    }

    private void ConfigureAuthenticationValues()
    {
        string userId = !string.IsNullOrWhiteSpace(latestPlayFabId)
            ? latestPlayFabId
            : (!string.IsNullOrWhiteSpace(PhotonNetwork.NickName) ? PhotonNetwork.NickName : $"Player_{UnityEngine.Random.Range(1000, 9999)}");

        if (authMode == PhotonAuthModeOption.CustomAuthentication)
        {
            AuthenticationValues authValues = new AuthenticationValues(userId);
            authValues.AuthType = customAuthType;

            string tokenToSend = !string.IsNullOrWhiteSpace(latestPlayFabSessionTicket)
                ? latestPlayFabSessionTicket
                : fallbackCustomAuthToken;

            if (!string.IsNullOrWhiteSpace(tokenParameterKey) && !string.IsNullOrWhiteSpace(tokenToSend))
            {
                authValues.AddAuthParameter(tokenParameterKey, tokenToSend);
            }

            PhotonNetwork.AuthValues = authValues;
        }
        else
        {
            PhotonNetwork.AuthValues = new AuthenticationValues(userId);
        }
    }

    public void DisconnectFromPhoton()
    {
        isManualDisconnect = true;

        if (connectRoutine != null)
        {
            StopCoroutine(connectRoutine);
            connectRoutine = null;
        }

        if (PhotonNetwork.IsConnected)
        {
            UpdateStatus("Disconnecting from Photon...");
            PhotonNetwork.Disconnect();
        }
    }

    public void ApplyPlayerNickname()
    {
        string savedName = PlayerPrefs.GetString("PlayerUI_DisplayName", "");
        if (!string.IsNullOrWhiteSpace(savedName))
            PhotonNetwork.NickName = savedName.Trim();
        else if (string.IsNullOrWhiteSpace(PhotonNetwork.NickName))
            PhotonNetwork.NickName = $"Player_{UnityEngine.Random.Range(1000, 9999)}";
    }

    public override void OnConnectedToMaster()
    {
        ApplyPlayerNickname();
        UpdateStatus($"Connected as {PhotonNetwork.NickName}.");

        if (autoJoinLobbyOnConnect && !PhotonNetwork.InLobby && !PhotonNetwork.InRoom)
        {
            UpdateStatus("Joining lobby...");
            PhotonNetwork.JoinLobby();
        }
    }

    public override void OnJoinedLobby()
    {
        UpdateStatus($"In lobby ({PhotonNetwork.NickName}).");
        OnPhotonReadyInLobby?.Invoke();
    }

    public override void OnJoinedRoom()
    {
        if (PhotonNetwork.CurrentRoom != null)
            UpdateStatus($"In room: {PhotonNetwork.CurrentRoom.Name}");
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        UpdateStatus($"Disconnected ({cause}).");
        if (!isManualDisconnect && autoConnectOnStart && cause != DisconnectCause.DisconnectByClientLogic)
            StartConnectSequence();
    }

    public override void OnCustomAuthenticationFailed(string debugMessage)
    {
        UpdateStatus($"Custom auth failed: {debugMessage}");
    }

    private void UpdateStatus(string message)
    {
        if (statusText != null)
            statusText.text = message;

        OnPhotonStatusChanged?.Invoke(message);
    }
}