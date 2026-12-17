using UnityEngine;
using Photon.Pun;
using Photon.Realtime;

public class PhotonRoomManager : MonoBehaviourPunCallbacks
{
    [Header("Room Settings")]
    [SerializeField] private string roomName = "MainRoom";
    [SerializeField] private byte maxPlayers = 10;
    [SerializeField] private bool offlineModeForSoloTest = false;

    [Header("Player Spawn (Optional - Leave Blank if Spawning Elsewhere)")]
    [SerializeField] private bool autoSpawnPlayerOnJoin = true;
    [Tooltip("Prefab name inside a 'Resources' folder, e.g. Player")]
    [SerializeField] private string playerPrefabResourceName = "Player";
    [SerializeField] private Transform[] spawnPoints;

    private bool spawnedInRoom;

    private void Start()
    {
        ConnectToPhoton();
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

    public override void OnDisconnected(DisconnectCause cause)
    {
        spawnedInRoom = false;
    }
}