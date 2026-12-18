using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime;

public class PhotonRoomManager : MonoBehaviourPunCallbacks
{
    [Header("Room Settings")]
    [SerializeField] private string roomName = "MainRoom";
    [SerializeField] private byte maxPlayers = 10;
    [SerializeField] private bool autoJoinRoomOnMaster = false;
    [SerializeField] private bool offlineModeForSoloTest = false;
    [SerializeField] private bool autoConnectOnStart = false;

    [Header("Player Spawn")]
    [SerializeField] private bool autoSpawnPlayerOnJoin = true;
    [Tooltip("Prefab name inside a 'Resources' folder, e.g. Player")]
    [SerializeField] private string playerPrefabResourceName = "Player";
    [SerializeField] private Transform[] spawnPoints;

    private bool spawnedInRoom;
    private bool pendingRoomJoin;
    private string pendingRoomOverride = "";
    private string linkedPlayFabId = "";

    private void Awake()
    {
        PhotonNetwork.AutomaticallySyncScene = true;
        ApplySavedAccount();
    }

    private void Start()
    {
        if (autoConnectOnStart)
            ConnectToPhoton();
    }

    public void AuthenticateWithPlayFab(string playFabId, string photonToken = "", bool connectNow = false)
    {
        if (!string.IsNullOrWhiteSpace(playFabId))
        {
            linkedPlayFabId = playFabId.Trim();
            PlayerAccountStorage.LinkPlayFabAccountId(linkedPlayFabId);
        }

        ApplySavedAccount();

        if (connectNow)
            ConnectToPhoton();
    }

    private void ApplySavedAccount()
    {
        SavedPlayerAccount account = PlayerAccountStorage.LoadOrCreateAccount();
        string userId = !string.IsNullOrWhiteSpace(linkedPlayFabId) ? linkedPlayFabId : account.accountId;

        PhotonNetwork.NickName = account.displayName;
        PhotonNetwork.AuthValues = new AuthenticationValues(userId)
        {
            AuthType = CustomAuthenticationType.None
        };
    }

    public void ConnectToPhoton()
    {
        spawnedInRoom = false;
        ApplySavedAccount();
        PhotonNetwork.AutomaticallySyncScene = true;

        if (offlineModeForSoloTest)
        {
            PhotonNetwork.OfflineMode = true;
            JoinOrCreateConfiguredRoom();
            return;
        }

        PhotonNetwork.OfflineMode = false;

        if (PhotonNetwork.IsConnectedAndReady && PhotonNetwork.Server == ServerConnection.MasterServer && !PhotonNetwork.InRoom)
        {
            JoinOrCreateConfiguredRoom();
            return;
        }

        if (!PhotonNetwork.IsConnected)
        {
            PhotonNetwork.ConnectUsingSettings();
        }
    }

    public void JoinOrCreateConfiguredRoom(string overrideRoomName = "")
    {
        if (PhotonNetwork.InRoom)
            return;

        if (!PhotonNetwork.OfflineMode && (!PhotonNetwork.IsConnectedAndReady || PhotonNetwork.Server != ServerConnection.MasterServer))
        {
            pendingRoomJoin = true;
            pendingRoomOverride = overrideRoomName ?? "";
            return;
        }

        pendingRoomJoin = false;
        string targetRoom = !string.IsNullOrWhiteSpace(overrideRoomName) ? overrideRoomName.Trim() : roomName;
        if (string.IsNullOrWhiteSpace(targetRoom))
            targetRoom = "Party_DefaultParty";
        if (!string.IsNullOrWhiteSpace(overrideRoomName))
            pendingRoomOverride = "";

        RoomOptions options = new RoomOptions
        {
            MaxPlayers = maxPlayers,
            IsVisible = true,
            IsOpen = true
        };

        PhotonNetwork.JoinOrCreateRoom(targetRoom, options, TypedLobby.Default);
    }

    public override void OnConnectedToMaster()
    {
        ApplySavedAccount();

        if (pendingRoomJoin || autoJoinRoomOnMaster)
        {
            string overrideName = pendingRoomOverride;
            pendingRoomOverride = "";
            JoinOrCreateConfiguredRoom(overrideName);
        }
    }

    public override void OnJoinedRoom()
    {
        pendingRoomJoin = false;
        ApplySavedAccount();

        if (!autoSpawnPlayerOnJoin || spawnedInRoom || string.IsNullOrEmpty(playerPrefabResourceName))
            return;

        spawnedInRoom = true;
        Vector3 pos = Vector3.zero;
        Quaternion rot = Quaternion.identity;

        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            int idx = (PhotonNetwork.LocalPlayer.ActorNumber - 1) % spawnPoints.Length;
            if (idx >= 0 && spawnPoints[idx] != null)
            {
                pos = spawnPoints[idx].position;
                rot = spawnPoints[idx].rotation;
            }
        }

        PhotonNetwork.Instantiate(playerPrefabResourceName, pos, rot);
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        spawnedInRoom = false;
        pendingRoomJoin = false;
    }
}