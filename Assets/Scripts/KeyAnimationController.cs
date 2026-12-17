using System;
using UnityEngine;
using Photon.Pun;

[RequireComponent(typeof(PhotonView))]
public class KeyAnimationController : MonoBehaviourPun
{
    public enum PressMode
    {
        PressOnce,
        HoldToSwap
    }

    [Serializable]
    public struct ControllerSwapEntry
    {
        public string label;
        public string keyText;
        public Animator animatorOverride;
        public RuntimeAnimatorController controllerToAssign;
        public string stateToPlay;
        public PressMode pressMode;
        [Tooltip("If checked while holding, restarts the state from the beginning whenever it finishes instead of freezing on the last frame.")]
        public bool loopWhileHeld;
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

        ApplySwapLocal(-1, defaultStateName, forceRestart: true);
    }

    private void Update()
    {
        if (!photonView.IsMine) return;

        if (swaps == null || swaps.Length == 0)
        {
            SetActiveSwapIndex(-1, defaultStateName, forceRestart: false);
            return;
        }

        int matchedIndex = -1;
        string matchedState = defaultStateName;
        bool shouldLoopHeld = false;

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
                shouldLoopHeld = entry.loopWhileHeld;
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

        // Revert to default controller when no swap key is active/held
        if (matchedIndex == -1 && !AnyKeyHeld())
        {
            SetActiveSwapIndex(-1, defaultStateName, forceRestart: false);
            return;
        }

        if (matchedIndex != -1)
        {
            if (matchedIndex == activeSwapIndex && shouldLoopHeld && swaps[matchedIndex].pressMode == PressMode.HoldToSwap)
            {
                CheckAndLoopCurrentState(matchedIndex, matchedState);
            }
            else
            {
                SetActiveSwapIndex(matchedIndex, matchedState, forceRestart: true);
            }
        }
    }

    private void CheckAndLoopCurrentState(int swapIndex, string stateToPlay)
    {
        Animator targetAnim = GetTargetAnimator(swapIndex);
        if (targetAnim == null || targetAnim.runtimeAnimatorController == null) return;

        AnimatorStateInfo info = targetAnim.GetCurrentAnimatorStateInfo(0);
        if (info.normalizedTime >= 0.99f && !targetAnim.IsInTransition(0))
        {
            ApplySwapLocal(swapIndex, stateToPlay, forceRestart: true);
        }
    }

    private Animator GetTargetAnimator(int swapIndex)
    {
        if (swapIndex >= 0 && swaps != null && swapIndex < swaps.Length && swaps[swapIndex].animatorOverride != null)
            return swaps[swapIndex].animatorOverride;
        return defaultAnimator;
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

    private void SetActiveSwapIndex(int newIndex, string stateToPlay, bool forceRestart)
    {
        if (newIndex == activeSwapIndex && !forceRestart) return;
        activeSwapIndex = newIndex;

        string safeState = stateToPlay ?? "";
        if (CanSendPunRpc)
            photonView.RPC(nameof(RPC_ApplySwap), RpcTarget.AllBuffered, newIndex, safeState, forceRestart);
        else
            RPC_ApplySwap(newIndex, safeState, forceRestart);
    }

    [PunRPC]
    private void RPC_ApplySwap(int swapIndex, string stateToPlay, bool forceRestart)
    {
        activeSwapIndex = swapIndex;
        ApplySwapLocal(swapIndex, stateToPlay, forceRestart);
    }

    private void ApplySwapLocal(int swapIndex, string stateToPlay, bool forceRestart)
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

        bool controllerChanged = false;
        if (controllerToUse != null && targetAnim.runtimeAnimatorController != controllerToUse)
        {
            targetAnim.runtimeAnimatorController = controllerToUse;
            controllerChanged = true;
        }

        if (!string.IsNullOrEmpty(stateToPlay))
        {
            int stateHash = Animator.StringToHash(stateToPlay);
            if (targetAnim.HasState(0, stateHash))
            {
                if (forceRestart || controllerChanged)
                {
                    if (crossFadeDuration > 0f && !controllerChanged)
                        targetAnim.CrossFade(stateHash, crossFadeDuration, 0, 0f);
                    else
                        targetAnim.Play(stateHash, 0, 0f);
                }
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