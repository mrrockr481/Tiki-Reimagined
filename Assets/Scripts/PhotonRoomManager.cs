using System;
using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime;

public class PhotonRoomManager : MonoBehaviourPunCallbacks
{
    [Serializable]
    public struct AuthParameterEntry
    {
        public string key;
        public string value;
    }

    [Header("Custom Authentication")]
    [SerializeField] private bool useCustomAuthentication = true;
    [SerializeField] private string authUserId = "";
    [SerializeField] private string authTokenParamName = "token";
    [SerializeField] private string authTokenValue = "";
    [SerializeField] private AuthParameterEntry[] extraAuthParameters;

    [Header("Room Settings")]
    [SerializeField] private string roomName = "MainRoom";
    [SerializeField] private byte maxPlayers = 10;
    [SerializeField] private bool offlineModeForSoloTest = false;
    [SerializeField] private bool autoConnectOnStart = false;

    [Header("Player Spawn")]
    [SerializeField] private bool autoSpawnPlayerOnJoin = true;
    [Tooltip("Prefab name inside a 'Resources' folder, e.g. Player")]
    [SerializeField] private string playerPrefabResourceName = "Player";
    [SerializeField] private Transform[] spawnPoints;

    private bool spawnedInRoom;

    private void Start()
    {
        if (autoConnectOnStart)
            ConnectToPhoton();
    }

    public void AuthenticateWithPlayFab(string playFabId, string photonToken, bool connectNow = true)
    {
        useCustomAuthentication = true;
        authUserId = playFabId ?? "";
        authTokenValue = photonToken ?? "";

        BuildAuthValues();

        if (connectNow)
            ConnectToPhoton();
    }

    private void BuildAuthValues()
    {
        if (!useCustomAuthentication)
        {
            PhotonNetwork.AuthValues = null;
            return;
        }

        string userId = string.IsNullOrWhiteSpace(authUserId)
            ? SystemInfo.deviceUniqueIdentifier
            : authUserId.Trim();

        AuthenticationValues auth = new AuthenticationValues(userId)
        {
            AuthType = CustomAuthenticationType.Custom
        };

        auth.AddAuthParameter("username", userId);

        if (!string.IsNullOrEmpty(authTokenValue) && !string.IsNullOrEmpty(authTokenParamName))
        {
            auth.AddAuthParameter(authTokenParamName, authTokenValue);
        }

        if (extraAuthParameters != null)
        {
            for (int i = 0; i < extraAuthParameters.Length; i++)
            {
                var p = extraAuthParameters[i];
                if (!string.IsNullOrEmpty(p.key))
                    auth.AddAuthParameter(p.key, p.value ?? "");
            }
        }

        PhotonNetwork.AuthValues = auth;
    }

    public void ConnectToPhoton()
    {
        spawnedInRoom = false;

        if (offlineModeForSoloTest)
        {
            PhotonNetwork.OfflineMode = true;
            JoinOrCreateConfiguredRoom();
            return;
        }

        PhotonNetwork.OfflineMode = false;
        PhotonNetwork.AutomaticallySyncScene = true;

        BuildAuthValues();

        if (!PhotonNetwork.IsConnected)
        {
            PhotonNetwork.ConnectUsingSettings();
        }
        else if (!PhotonNetwork.InRoom)
        {
            JoinOrCreateConfiguredRoom();
        }
    }

    private void JoinOrCreateConfiguredRoom()
    {
        RoomOptions options = new RoomOptions
        {
            MaxPlayers = maxPlayers,
            IsVisible = true,
            IsOpen = true
        };

        PhotonNetwork.JoinOrCreateRoom(roomName, options, TypedLobby.Default);
    }

    public override void OnConnectedToMaster()
    {
        JoinOrCreateConfiguredRoom();
    }

    public override void OnJoinedRoom()
    {
        if (!autoSpawnPlayerOnJoin || spawnedInRoom || string.IsNullOrEmpty(playerPrefabResourceName))
            return;

        spawnedInRoom = true;
        Vector3 pos = Vector3.zero;
        Quaternion rot = Quaternion.identity;

        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            int idx = (PhotonNetwork.LocalPlayer.ActorNumber - 1) % spawnPoints.Length;
            if (spawnPoints[idx] != null)
            {
                pos = spawnPoints[idx].position;
                rot = spawnPoints[idx].rotation;
            }
        }

        PhotonNetwork.Instantiate(playerPrefabResourceName, pos, rot);
    }

    public override void OnCustomAuthenticationResponse(Dictionary<string, object> data)
    {
        // Optional response data from custom auth server
    }

    public override void OnCustomAuthenticationFailed(string debugMessage)
    {
        Debug.LogError($"Photon Custom Authentication failed: {debugMessage}");
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        spawnedInRoom = false;
    }
}