using System;
using UnityEngine;
using Photon.Pun;

[RequireComponent(typeof(PhotonView))]
public class KeyAnimationController : MonoBehaviourPun
{
    public enum PressMode
    {
        PressOnce,   // Swaps to the controller when tapped; stays until another key is pressed or released
        HoldToSwap   // Swaps while holding the key; reverts to Default Controller when released
    }

    [Serializable]
    public struct ControllerSwapEntry
    {
        public string label;
        [Tooltip("Type a key name like: e, f, r, space, left shift, right shift, 1, alpha1, enter, tab")]
        public string keyText;
        [Tooltip("Optional: override the main Animator for this swap. Leave empty to use Default Animator.")]
        public Animator animatorOverride;
        [Tooltip("Drag the Animator Controller asset to assign when this key is pressed/held")]
        public RuntimeAnimatorController controllerToAssign;
        [Tooltip("Optional state name to play on that controller right after swapping")]
        public string stateToPlay;
        public PressMode pressMode;
    }

    [Header("Default Animator & Controller")]
    [SerializeField] private Animator defaultAnimator;
    [SerializeField] private RuntimeAnimatorController defaultController;
    [SerializeField] private string defaultStateName = "Idle";
    [SerializeField] private float crossFadeDuration = 0.08f;

    [Header("Typed Key -> Animator Controller Swaps")]
    [SerializeField] private ControllerSwapEntry[] swaps;

    private int activeSwapIndex = -1;
    private bool CanSendPunRpc => PhotonNetwork.IsConnectedAndReady && PhotonNetwork.InRoom;

    private void Awake()
    {
        if (defaultAnimator == null)
            defaultAnimator = GetComponentInChildren<Animator>();

        ApplySwapLocal(-1, defaultStateName);
    }

    private void Update()
    {
        if (!photonView.IsMine) return;
        if (swaps == null || swaps.Length == 0)
        {
            SetActiveSwapIndex(-1, defaultStateName);
            return;
        }

        int matchedIndex = -1;
        string matchedState = defaultStateName;

        // 1. Check held keys first
        for (int i = 0; i < swaps.Length; i++)
        {
            var entry = swaps[i];
            if (entry.pressMode != PressMode.HoldToSwap) continue;
            if (entry.controllerToAssign == null || string.IsNullOrWhiteSpace(entry.keyText)) continue;

            if (IsTypedKeyHeld(entry.keyText))
            {
                matchedIndex = i;
                matchedState = entry.stateToPlay ?? "";
                break;
            }
        }

        // 2. Check single key presses if no held key is active
        if (matchedIndex == -1)
        {
            for (int i = 0; i < swaps.Length; i++)
            {
                var entry = swaps[i];
                if (entry.pressMode != PressMode.PressOnce) continue;
                if (entry.controllerToAssign == null || string.IsNullOrWhiteSpace(entry.keyText)) continue;

                if (IsTypedKeyPressedDown(entry.keyText))
                {
                    matchedIndex = i;
                    matchedState = entry.stateToPlay ?? "";
                    break;
                }
            }
        }

        // If no key is currently being clicked or held, revert to default controller
        if (matchedIndex == -1 && !AnyKeyHeld())
        {
            SetActiveSwapIndex(-1, defaultStateName);
            return;
        }

        if (matchedIndex != -1)
        {
            SetActiveSwapIndex(matchedIndex, matchedState);
        }
    }

    private bool AnyKeyHeld()
    {
        if (swaps == null) return false;
        for (int i = 0; i < swaps.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(swaps[i].keyText) && IsTypedKeyHeld(swaps[i].keyText))
                return true;
        }
        return false;
    }

    private void SetActiveSwapIndex(int newIndex, string stateToPlay)
    {
        if (newIndex == activeSwapIndex) return;
        activeSwapIndex = newIndex;

        string safeState = stateToPlay ?? "";
        if (CanSendPunRpc)
        {
            photonView.RPC(nameof(RPC_ApplySwap), RpcTarget.AllBuffered, newIndex, safeState);
        }
        else
        {
            RPC_ApplySwap(newIndex, safeState);
        }
    }

    [PunRPC]
    private void RPC_ApplySwap(int swapIndex, string stateToPlay)
    {
        activeSwapIndex = swapIndex;
        ApplySwapLocal(swapIndex, stateToPlay);
    }

    private void ApplySwapLocal(int swapIndex, string stateToPlay)
    {
        Animator targetAnim = defaultAnimator;
        RuntimeAnimatorController controllerToUse = defaultController;

        if (swapIndex >= 0 && swaps != null && swapIndex < swaps.Length)
        {
            var entry = swaps[swapIndex];
            if (entry.animatorOverride != null)
                targetAnim = entry.animatorOverride;
            if (entry.controllerToAssign != null)
                controllerToUse = entry.controllerToAssign;
        }

        if (targetAnim == null) return;

        if (controllerToUse != null && targetAnim.runtimeAnimatorController != controllerToUse)
        {
            targetAnim.runtimeAnimatorController = controllerToUse;
        }

        if (!string.IsNullOrEmpty(stateToPlay))
        {
            int stateHash = Animator.StringToHash(stateToPlay);
            if (targetAnim.HasState(0, stateHash))
            {
                if (crossFadeDuration > 0f)
                    targetAnim.CrossFade(stateHash, crossFadeDuration, 0);
                else
                    targetAnim.Play(stateHash, 0, 0f);
            }
        }
    }

    private bool TryParseKey(string rawKey, out KeyCode keyCode)
    {
        keyCode = KeyCode.None;
        if (string.IsNullOrWhiteSpace(rawKey)) return false;

        string cleaned = rawKey.Trim().ToLowerInvariant();

        switch (cleaned)
        {
            case "shift":
            case "lshift":
            case "leftshift":
            case "left shift":
                keyCode = KeyCode.LeftShift;
                return true;
            case "rshift":
            case "rightshift":
            case "right shift":
                keyCode = KeyCode.RightShift;
                return true;
            case "ctrl":
            case "control":
            case "lctrl":
            case "leftctrl":
            case "left ctrl":
                keyCode = KeyCode.LeftControl;
                return true;
            case "rctrl":
            case "rightctrl":
            case "right ctrl":
                keyCode = KeyCode.RightControl;
                return true;
            case "alt":
            case "lalt":
            case "leftalt":
            case "left alt":
                keyCode = KeyCode.LeftAlt;
                return true;
            case "ralt":
            case "rightalt":
            case "right alt":
                keyCode = KeyCode.RightAlt;
                return true;
            case "enter":
            case "return":
                keyCode = KeyCode.Return;
                return true;
            case "esc":
            case "escape":
                keyCode = KeyCode.Escape;
                return true;
            case "space":
            case "spacebar":
                keyCode = KeyCode.Space;
                return true;
            case "0": case "1": case "2": case "3": case "4":
            case "5": case "6": case "7": case "8": case "9":
                if (Enum.TryParse("Alpha" + cleaned, true, out keyCode))
                    return true;
                break;
        }

        return Enum.TryParse(cleaned, true, out keyCode);
    }

    private bool IsTypedKeyPressedDown(string rawKey)
    {
        if (TryParseKey(rawKey, out KeyCode code))
            return Input.GetKeyDown(code);

        string cleaned = rawKey.Trim().ToLowerInvariant();
        return cleaned.Length == 1 && Input.inputString.ToLowerInvariant().Contains(cleaned);
    }

    private bool IsTypedKeyHeld(string rawKey)
    {
        return TryParseKey(rawKey, out KeyCode code) && Input.GetKey(code);
    }
}