using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Photon.Pun;
#if PLAYFAB_CLIENT_SDK || PLAYFAB
using PlayFab;
using PlayFab.ClientModels;
#endif

public class PlayerNameManager : MonoBehaviour
{
    public const string PrefDisplayNameKey = "PlayerUI_DisplayName";
    public const string PrefHasSetNameKey = "PlayerUI_HasSetDisplayName";

    public static event Action<string> OnDisplayNameChanged;

    [Header("Name Change UI")]
    [SerializeField] private TMP_InputField changeNameInput;
    [SerializeField] private Button saveNameButton;
    [SerializeField] private TMP_Text currentNameText;
    [SerializeField] private TMP_Text statusText;

    [Header("First-Time / Missing Account Name Prompt")]
    [Tooltip("Panel or popup shown automatically when entering the menu without a saved display name.")]
    [SerializeField] private GameObject chooseNamePromptPanel;
    [SerializeField] private TMP_InputField promptNameInput;
    [SerializeField] private Button confirmPromptNameButton;
    [SerializeField] private TMP_Text promptStatusText;

    [Header("Name Rules")]
    [SerializeField] private int minNameLength = 2;
    [SerializeField] private int maxNameLength = 20;
    [SerializeField] private string fallbackName = "Player";

    public static string CurrentDisplayName
    {
        get
        {
            string saved = PlayerPrefs.GetString(PrefDisplayNameKey, "");
            return string.IsNullOrWhiteSpace(saved) ? "Player" : saved;
        }
    }

    public static bool HasSavedDisplayName()
    {
        bool flag = PlayerPrefs.GetInt(PrefHasSetNameKey, 0) == 1;
        string saved = PlayerPrefs.GetString(PrefDisplayNameKey, "");
        return flag && !string.IsNullOrWhiteSpace(saved);
    }

    private void Awake()
    {
        if (saveNameButton != null)
        {
            saveNameButton.onClick.RemoveListener(OnClickSaveName);
            saveNameButton.onClick.AddListener(OnClickSaveName);
        }

        if (confirmPromptNameButton != null)
        {
            confirmPromptNameButton.onClick.RemoveListener(OnClickConfirmPromptName);
            confirmPromptNameButton.onClick.AddListener(OnClickConfirmPromptName);
        }

        ApplySavedNameToNetwork();
        RefreshNameUI();
    }

    private void OnEnable()
    {
        ApplySavedNameToNetwork();
        RefreshNameUI();
        CheckMissingNameOnMenuEnter();
    }

    public void CheckMissingNameOnMenuEnter()
    {
        bool missingName = !HasSavedDisplayName();

        if (chooseNamePromptPanel != null)
            chooseNamePromptPanel.SetActive(missingName);

        if (missingName && promptNameInput != null)
        {
            promptNameInput.text = "";
            promptNameInput.ActivateInputField();
        }
    }

    public void OnClickSaveName()
    {
        string raw = changeNameInput != null ? changeNameInput.text : "";
        TrySetAndSaveName(raw, fromPrompt: false);
    }

    public void OnClickConfirmPromptName()
    {
        string raw = promptNameInput != null ? promptNameInput.text : "";
        TrySetAndSaveName(raw, fromPrompt: true);
    }

    public bool TrySetAndSaveName(string candidateName, bool fromPrompt = false)
    {
        string cleaned = string.IsNullOrWhiteSpace(candidateName) ? "" : candidateName.Trim();

        if (cleaned.Length < minNameLength || cleaned.Length > maxNameLength)
        {
            string msg = $"Name must be {minNameLength}-{maxNameLength} characters.";
            SetFeedback(msg, fromPrompt);
            return false;
        }

        PlayerPrefs.SetString(PrefDisplayNameKey, cleaned);
        PlayerPrefs.SetInt(PrefHasSetNameKey, 1);
        PlayerPrefs.Save();

        ApplySavedNameToNetwork();
        RefreshNameUI();

        if (chooseNamePromptPanel != null)
            chooseNamePromptPanel.SetActive(false);

        SetFeedback($"Saved name: {cleaned}", false);
        OnDisplayNameChanged?.Invoke(cleaned);
        return true;
    }

    private void ApplySavedNameToNetwork()
    {
        string activeName = HasSavedDisplayName() ? CurrentDisplayName : fallbackName;
        PhotonNetwork.NickName = activeName;

#if PLAYFAB_CLIENT_SDK || PLAYFAB
        if (PlayFabClientAPI.IsClientLoggedIn() && HasSavedDisplayName())
        {
            var req = new UpdateUserTitleDisplayNameRequest { DisplayName = activeName };
            PlayFabClientAPI.UpdateUserTitleDisplayName(req, null, null);
        }
#endif
    }

    private void RefreshNameUI()
    {
        string display = HasSavedDisplayName() ? CurrentDisplayName : "Not Set";

        if (currentNameText != null)
            currentNameText.text = $"Display Name: {display}";

        if (changeNameInput != null && HasSavedDisplayName())
            changeNameInput.text = CurrentDisplayName;
    }

    private void SetFeedback(string message, bool fromPrompt)
    {
        if (fromPrompt && promptStatusText != null)
            promptStatusText.text = message;
        else if (statusText != null)
            statusText.text = message;
    }
}