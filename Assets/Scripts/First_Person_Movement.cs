using System;
using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;
using PlayFab;
using PlayFab.ClientModels;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PhotonView))]
public class First_Person_Movement : MonoBehaviourPun
{
    [Serializable]
    public struct CosmeticSkin
    {
        public string skinId;
        public GameObject skinObject;
    }

    private Vector3 Velocity;
    private Vector3 PlayerMovementInput;
    private Vector2 PlayerMouseInput;
    private bool Sneaking = false;
    private float xRotation;

    [Header("Components Needed")]
    [SerializeField] private Transform PlayerCamera;
    [SerializeField] private CharacterController Controller;
    [SerializeField] private Transform Player;

    [Header("Movement")]
    [SerializeField] private float Speed = 5f;
    [SerializeField] private float JumpForce = 7f;
    [SerializeField] private float Sensetivity = 0.2f;
    [SerializeField] private float Gravity = 9.81f;

    [Header("Sneaking")]
    [SerializeField] private bool Sneak = false;
    [SerializeField] private float SneakSpeed = 2.5f;

    [Header("PlayFab Integration")]
    [SerializeField] private bool autoLoginPlayFabForLocalPlayer = true;
    [SerializeField] private string playFabTitleIdOverride = "";
    [SerializeField] private string skinUserDataKey = "EquippedSkin";
    [SerializeField] private CosmeticSkin[] availableSkins;

    private Camera camComponent;
    public string PlayFabPlayerId { get; private set; }
    private bool CanSendPunRpc => PhotonNetwork.IsConnectedAndReady && PhotonNetwork.InRoom;

    private void Awake()
    {
        if (Controller == null)
            Controller = GetComponent<CharacterController>();

        if (Player == null)
            Player = transform;

        if (PlayerCamera != null)
            camComponent = PlayerCamera.GetComponentInChildren<Camera>();

        bool isMine = photonView.IsMine;
        if (camComponent != null)
            camComponent.enabled = isMine;

        if (isMine)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            if (autoLoginPlayFabForLocalPlayer)
                LoginToPlayFab();
        }
    }

    private void Update()
    {
        if (!photonView.IsMine) return;

        PlayerMovementInput = new Vector3(Input.GetAxis("Horizontal"), 0f, Input.GetAxis("Vertical"));
        PlayerMouseInput = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y"));

        MovePlayer();
        MoveCamera();

        if (Input.GetKey(KeyCode.RightShift) && Sneak)
        {
            Player.localScale = new Vector3(1f, 0.5f, 1f);
            Sneaking = true;
        }
        if (Input.GetKeyUp(KeyCode.RightShift))
        {
            Player.localScale = new Vector3(1f, 1f, 1f);
            Sneaking = false;
        }
    }

    private void MovePlayer()
    {
        Vector3 MoveVector = transform.TransformDirection(PlayerMovementInput);

        if (Controller.isGrounded)
        {
            Velocity.y = -1f;

            if (Input.GetKeyDown(KeyCode.Space) && Sneaking == false)
            {
                Velocity.y = JumpForce;
            }
        }
        else
        {
            Velocity.y += Gravity * -2f * Time.deltaTime;
        }

        if (Sneaking)
        {
            Controller.Move(MoveVector * SneakSpeed * Time.deltaTime);
        }
        else
        {
            Controller.Move(MoveVector * Speed * Time.deltaTime);
        }

        Controller.Move(Velocity * Time.deltaTime);
    }

    private void MoveCamera()
    {
        if (PlayerCamera == null) return;

        xRotation -= PlayerMouseInput.y * Sensetivity;
        xRotation = Mathf.Clamp(xRotation, -90f, 90f);

        transform.Rotate(0f, PlayerMouseInput.x * Sensetivity, 0f);
        PlayerCamera.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
    }

    // --- PlayFab Login, Save/Load & PUN 2 Sync ---

    public void LoginToPlayFab()
    {
        if (!string.IsNullOrEmpty(playFabTitleIdOverride))
            PlayFabSettings.staticSettings.TitleId = playFabTitleIdOverride;

        if (string.IsNullOrEmpty(PlayFabSettings.staticSettings.TitleId))
        {
            Debug.LogWarning("PlayFab TitleId is not set in PlayFabSharedSettings or on First_Person_Movement.");
            return;
        }

        var request = new LoginWithCustomIDRequest
        {
            CustomId = SystemInfo.deviceUniqueIdentifier,
            CreateAccount = true
        };

        PlayFabClientAPI.LoginWithCustomID(request, OnPlayFabLoginSuccess, OnPlayFabError);
    }

    private void OnPlayFabLoginSuccess(LoginResult result)
    {
        PlayFabPlayerId = result.PlayFabId;
        LoadEquippedSkinFromPlayFab();
    }

    public void LoadEquippedSkinFromPlayFab()
    {
        var request = new GetUserDataRequest
        {
            Keys = new List<string> { skinUserDataKey }
        };

        PlayFabClientAPI.GetUserData(request, OnGetUserDataSuccess, OnPlayFabError);
    }

    private void OnGetUserDataSuccess(GetUserDataResult result)
    {
        string skinId = "";
        if (result.Data != null && result.Data.TryGetValue(skinUserDataKey, out UserDataRecord record))
            skinId = record.Value;

        SetAndSyncSkin(skinId);
    }

    public void SaveAndEquipSkin(string skinId)
    {
        SetAndSyncSkin(skinId);

        if (string.IsNullOrEmpty(PlayFabPlayerId)) return;

        var request = new UpdateUserDataRequest
        {
            Data = new Dictionary<string, string>
            {
                { skinUserDataKey, skinId ?? "" }
            }
        };

        PlayFabClientAPI.UpdateUserData(request, _ => { }, OnPlayFabError);
    }

    public void SetAndSyncSkin(string skinId)
    {
        if (CanSendPunRpc)
            photonView.RPC(nameof(RPC_ApplySkin), RpcTarget.AllBuffered, skinId ?? "");
        else
            RPC_ApplySkin(skinId ?? "");
    }

    [PunRPC]
    private void RPC_ApplySkin(string skinId)
    {
        if (availableSkins == null) return;

        for (int i = 0; i < availableSkins.Length; i++)
        {
            var item = availableSkins[i];
            if (item.skinObject != null)
                item.skinObject.SetActive(!string.IsNullOrEmpty(skinId) && item.skinId == skinId);
        }
    }

    private void OnPlayFabError(PlayFabError error)
    {
        Debug.LogWarning($"PlayFab error: {error.GenerateErrorReport()}");
    }
}