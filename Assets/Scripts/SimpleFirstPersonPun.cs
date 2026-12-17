using System;
using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PhotonView))]
public class SimpleFirstPersonPun : MonoBehaviourPun
{
    [Serializable]
    public struct ControllerKeySwap
    {
        public string label;
        public KeyCode holdKey;
        public RuntimeAnimatorController controller;
        public string stateToPlay;
    }

    [Serializable]
    public struct HeldKeyAnimation
    {
        public string label;
        public KeyCode holdKey;
        public string stateName;
        public bool requireMoving;
    }

    [Serializable]
    public struct CosmeticItemEntry
    {
        public string cosmeticId;
        public GameObject cosmeticObject;
        public RuntimeAnimatorController overrideController;
    }

    private Vector3 Velocity;
    private Vector3 PlayerMovementInput;
    private Vector2 PlayerMouseInput;
    private bool Sneaking = false;
    private bool Running = false;

    // xRotation: -90 (straight up/down) to +90 (straight down/up) = 180° total
    // yRotation: unlimited 360° left/right
    private float xRotation = 0f;
    private float yRotation = 0f;

    [Header("Components Needed")]
    [SerializeField] private Transform PlayerCamera;
    [SerializeField] private CharacterController Controller;
    [SerializeField] private Transform Player;
    [SerializeField] private Transform FollowObject;
    [SerializeField] private bool FollowObjectPosition = false;
    [SerializeField] private Vector3 FollowObjectPositionOffset = Vector3.zero;
    [SerializeField] private bool LockCursor = true;

    [Header("Movement & Look (1-to-1)")]
    [SerializeField] private float Speed = 5f;
    [SerializeField] private float RunSpeed = 9f;
    [SerializeField] private float JumpForce = 7f;
    [SerializeField] private float Sensetivity = 0.2f;
    [SerializeField] private float Gravity = 9.81f;
    [SerializeField] private float MaxUpDownAngle = 90f; // -90 to +90 = 180° max up/down

    [Header("Stamina")]
    [SerializeField] private float MaxStamina = 100f;
    [SerializeField] private float StaminaDrainPerSec = 22f;
    [SerializeField] private float StaminaRegenPerSec = 15f;
    [SerializeField] private float StaminaRegenDelay = 1.2f;
    [SerializeField] private float MinStaminaToRun = 5f;

    [Header("Sneaking")]
    [SerializeField] private bool Sneak = true;
    [SerializeField] private float SneakSpeed = 2.5f;
    [SerializeField] private Vector3 NormalScale = new Vector3(1f, 1f, 1f);
    [SerializeField] private Vector3 SneakScale = new Vector3(1f, 0.5f, 1f);

    [Header("Animator & Controller Swapping")]
    [SerializeField] private Animator TargetAnimator;
    [SerializeField] private RuntimeAnimatorController DefaultController;
    [SerializeField] private ControllerKeySwap[] ControllerSwaps;
    [SerializeField] private float AnimCrossFadeTime = 0.05f;

    [Header("Simple State Names")]
    [SerializeField] private string IdleState = "Idle";
    [SerializeField] private string WalkState = "Walk";
    [SerializeField] private string RunState = "Run";
    [SerializeField] private string SneakState = "Crouch";
    [SerializeField] private string JumpState = "Jump";

    [Header("Held Key Animations")]
    [SerializeField] private HeldKeyAnimation[] HeldKeyAnimations;

    [Header("PlayFab Cosmetics")]
    [SerializeField] private PlayFabCosmeticManager CosmeticManager;
    [SerializeField] private CosmeticItemEntry[] CosmeticCatalog;

    private Camera playerCamComponent;
    private float currentStamina;
    private float regenTimer;
    private float jumpAnimLockTimer;
    private int activeSwapIndex = -1;
    private string currentStateName = "";
    private readonly List<string> activeCosmeticIds = new List<string>();

    public float StaminaNormalized => MaxStamina > 0f ? currentStamina / MaxStamina : 0f;
    private bool CanSendPunRpc => PhotonNetwork.IsConnectedAndReady && PhotonNetwork.InRoom;

    private void Awake()
    {
        if (Controller == null)
            Controller = GetComponent<CharacterController>();

        if (Player == null)
            Player = transform;

        if (TargetAnimator == null)
            TargetAnimator = GetComponentInChildren<Animator>();

        if (CosmeticManager == null)
            CosmeticManager = FindObjectOfType<PlayFabCosmeticManager>();

        if (PlayerCamera != null)
            playerCamComponent = PlayerCamera.GetComponentInChildren<Camera>();

        currentStamina = MaxStamina;
        yRotation = transform.eulerAngles.y;
        xRotation = 0f;

        bool isMine = photonView.IsMine;
        if (playerCamComponent != null)
            playerCamComponent.enabled = isMine;

        if (isMine && LockCursor)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        ApplyController(DefaultController, -1, IdleState);
        ApplyCosmetics(Array.Empty<string>());
    }

    private void OnEnable()
    {
        if (photonView.IsMine && CosmeticManager != null)
        {
            CosmeticManager.OnEquippedCosmeticsChanged += HandleLocalCosmeticsUpdated;
            if (CosmeticManager.CurrentEquippedIds.Count > 0)
            {
                HandleLocalCosmeticsUpdated(CosmeticManager.CurrentEquippedIds);
            }
        }
    }

    private void OnDisable()
    {
        if (CosmeticManager != null)
        {
            CosmeticManager.OnEquippedCosmeticsChanged -= HandleLocalCosmeticsUpdated;
        }
    }

    private void Update()
    {
        if (!photonView.IsMine) return;

        if (jumpAnimLockTimer > 0f)
            jumpAnimLockTimer -= Time.deltaTime;

        // 1-to-1 raw input
        PlayerMovementInput = new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));
        PlayerMouseInput = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));

        HandleSneakInput();
        HandleControllerKeySwaps();
        MoveCamera();
        MovePlayer();
        UpdateAnimationState();
        SyncFollowObject();
    }

    private void SyncFollowObject()
    {
        if (FollowObject == null || PlayerCamera == null) return;

        if (FollowObjectPosition)
        {
            FollowObject.position = PlayerCamera.TransformPoint(FollowObjectPositionOffset);
        }

        FollowObject.rotation = PlayerCamera.rotation;
    }

    private void HandleSneakInput()
    {
        if (Input.GetKey(KeyCode.RightShift) && Sneak)
        {
            Player.localScale = SneakScale;
            Sneaking = true;
        }

        if (Input.GetKeyUp(KeyCode.RightShift))
        {
            Player.localScale = NormalScale;
            Sneaking = false;
        }
    }

    private void MoveCamera()
    {
        if (PlayerCamera == null) return;

        // Up/Down max 180° total (-MaxUpDownAngle to +MaxUpDownAngle)
        xRotation -= PlayerMouseInput.y * Sensetivity;
        xRotation = Mathf.Clamp(xRotation, -MaxUpDownAngle, MaxUpDownAngle);

        // Left/Right full 360°
        yRotation += PlayerMouseInput.x * Sensetivity;

        // Lock Z to 0 so it never spins or tilts sideways
        transform.rotation = Quaternion.Euler(0f, yRotation, 0f);
        PlayerCamera.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
    }

    private void MovePlayer()
    {
        Vector3 MoveVector = transform.TransformDirection(PlayerMovementInput);
        if (MoveVector.sqrMagnitude > 1f)
            MoveVector.Normalize();

        bool moving = MoveVector.sqrMagnitude > 0.01f;

        bool wantsRun = Input.GetKey(KeyCode.LeftShift) && moving && !Sneaking && Controller.isGrounded;
        Running = wantsRun && currentStamina > MinStaminaToRun;

        if (Running)
        {
            currentStamina = Mathf.Max(0f, currentStamina - StaminaDrainPerSec * Time.deltaTime);
            regenTimer = StaminaRegenDelay;
        }
        else if (regenTimer > 0f)
        {
            regenTimer -= Time.deltaTime;
        }
        else
        {
            currentStamina = Mathf.Min(MaxStamina, currentStamina + StaminaRegenPerSec * Time.deltaTime);
        }

        if (Controller.isGrounded)
        {
            Velocity.y = -1f;

            if (Input.GetKeyDown(KeyCode.Space) && Sneaking == false)
            {
                Velocity.y = JumpForce;
                jumpAnimLockTimer = 0.25f;
                PlayState(JumpState, true);
            }
        }
        else
        {
            Velocity.y += Gravity * -2f * Time.deltaTime;
        }

        float currentSpeed = Sneaking ? SneakSpeed : (Running ? RunSpeed : Speed);
        Vector3 totalMove = (MoveVector * currentSpeed) + Velocity;
        Controller.Move(totalMove * Time.deltaTime);
    }

    private void HandleControllerKeySwaps()
    {
        if (ControllerSwaps == null || ControllerSwaps.Length == 0) return;

        int matchedIndex = -1;
        for (int i = 0; i < ControllerSwaps.Length; i++)
        {
            if (ControllerSwaps[i].holdKey != KeyCode.None && Input.GetKey(ControllerSwaps[i].holdKey))
            {
                matchedIndex = i;
                break;
            }
        }

        if (matchedIndex != activeSwapIndex)
        {
            activeSwapIndex = matchedIndex;
            string stateToPlay = matchedIndex >= 0 ? (ControllerSwaps[matchedIndex].stateToPlay ?? "") : "";

            if (CanSendPunRpc)
            {
                photonView.RPC(nameof(RPC_SetAnimatorController), RpcTarget.AllBuffered, matchedIndex, stateToPlay);
            }
            else
            {
                RPC_SetAnimatorController(matchedIndex, stateToPlay);
            }
        }
    }

    [PunRPC]
    private void RPC_SetAnimatorController(int swapIndex, string stateName)
    {
        if (swapIndex >= 0 && ControllerSwaps != null && swapIndex < ControllerSwaps.Length)
        {
            var swap = ControllerSwaps[swapIndex];
            ApplyController(swap.controller, swapIndex, string.IsNullOrEmpty(stateName) ? currentStateName : stateName);
        }
        else
        {
            ApplyController(DefaultController, -1, currentStateName);
        }
    }

    private void ApplyController(RuntimeAnimatorController newController, int swapIndex, string stateName)
    {
        activeSwapIndex = swapIndex;
        if (TargetAnimator != null && newController != null && TargetAnimator.runtimeAnimatorController != newController)
        {
            TargetAnimator.runtimeAnimatorController = newController;
            currentStateName = "";
        }

        if (!string.IsNullOrEmpty(stateName))
        {
            PlayState(stateName, true);
        }
    }

    private void HandleLocalCosmeticsUpdated(IReadOnlyList<string> equippedIds)
    {
        string[] idsArray = new string[equippedIds.Count];
        for (int i = 0; i < equippedIds.Count; i++)
            idsArray[i] = equippedIds[i];

        if (CanSendPunRpc)
        {
            photonView.RPC(nameof(RPC_ApplyCosmetics), RpcTarget.AllBuffered, idsArray);
        }
        else
        {
            RPC_ApplyCosmetics(idsArray);
        }
    }

    [PunRPC]
    private void RPC_ApplyCosmetics(string[] equippedIds)
    {
        ApplyCosmetics(equippedIds);
    }

    public void ApplyCosmetics(string[] equippedIds)
    {
        activeCosmeticIds.Clear();
        if (equippedIds != null)
            activeCosmeticIds.AddRange(equippedIds);

        RuntimeAnimatorController cosmeticController = null;

        if (CosmeticCatalog != null)
        {
            for (int i = 0; i < CosmeticCatalog.Length; i++)
            {
                var entry = CosmeticCatalog[i];
                bool isEquipped = !string.IsNullOrEmpty(entry.cosmeticId) && activeCosmeticIds.Contains(entry.cosmeticId);

                if (entry.cosmeticObject != null)
                    entry.cosmeticObject.SetActive(isEquipped);

                if (isEquipped && entry.overrideController != null)
                    cosmeticController = entry.overrideController;
            }
        }

        if (cosmeticController != null)
        {
            DefaultController = cosmeticController;
            if (activeSwapIndex == -1)
                ApplyController(DefaultController, -1, currentStateName);
        }
    }

    private void UpdateAnimationState()
    {
        if (jumpAnimLockTimer > 0f) return;

        bool moving = PlayerMovementInput.sqrMagnitude > 0.01f;

        if (HeldKeyAnimations != null)
        {
            for (int i = 0; i < HeldKeyAnimations.Length; i++)
            {
                var item = HeldKeyAnimations[i];
                if (item.holdKey != KeyCode.None && !string.IsNullOrEmpty(item.stateName) && Input.GetKey(item.holdKey))
                {
                    if (!item.requireMoving || moving)
                    {
                        PlayState(item.stateName, false);
                        return;
                    }
                }
            }
        }

        if (!Controller.isGrounded && Velocity.y > 0.5f)
        {
            PlayState(JumpState, false);
            return;
        }

        if (Sneaking)
        {
            PlayState(SneakState, false);
            return;
        }

        if (moving)
        {
            PlayState(Running ? RunState : WalkState, false);
        }
        else
        {
            PlayState(IdleState, false);
        }
    }

    private void PlayState(string stateName, bool forceRestart)
    {
        if (TargetAnimator == null || string.IsNullOrEmpty(stateName)) return;
        if (!forceRestart && currentStateName == stateName) return;

        int stateHash = Animator.StringToHash(stateName);
        if (TargetAnimator.HasState(0, stateHash))
        {
            currentStateName = stateName;
            if (AnimCrossFadeTime > 0f)
                TargetAnimator.CrossFade(stateHash, AnimCrossFadeTime, 0);
            else
                TargetAnimator.Play(stateHash, 0, 0f);
        }
    }
}