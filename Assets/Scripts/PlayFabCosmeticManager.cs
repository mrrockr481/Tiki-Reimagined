using System;
using System.Collections.Generic;
using UnityEngine;
using PlayFab;
using PlayFab.ClientModels;

public class PlayFabCosmeticManager : MonoBehaviour
{
    [Header("PlayFab Login")]
    [SerializeField] private string titleIdOverride = "";
    [SerializeField] private bool autoLoginOnStart = true;
    [SerializeField] private string equippedUserDataKey = "EquippedCosmetics";

    [Header("Default / Starter Cosmetics")]
    [SerializeField] private string[] defaultEquippedCosmetics;

    public event Action<IReadOnlyList<string>> OnEquippedCosmeticsChanged;

    private readonly List<string> currentEquippedIds = new List<string>();
    public IReadOnlyList<string> CurrentEquippedIds => currentEquippedIds;
    public bool IsLoggedIn { get; private set; }

    private void Start()
    {
        if (!string.IsNullOrEmpty(titleIdOverride))
        {
            PlayFabSettings.staticSettings.TitleId = titleIdOverride;
        }

        if (defaultEquippedCosmetics != null)
        {
            currentEquippedIds.AddRange(defaultEquippedCosmetics);
        }

        if (autoLoginOnStart)
        {
            LoginWithDeviceId();
        }
    }

    public void LoginWithDeviceId()
    {
        if (string.IsNullOrEmpty(PlayFabSettings.staticSettings.TitleId))
        {
            Debug.LogWarning("PlayFab TitleId is not set. Skipping PlayFab login.");
            OnEquippedCosmeticsChanged?.Invoke(currentEquippedIds);
            return;
        }

        var request = new LoginWithCustomIDRequest
        {
            CustomId = SystemInfo.deviceUniqueIdentifier,
            CreateAccount = true
        };

        PlayFabClientAPI.LoginWithCustomID(request, OnLoginSuccess, OnPlayFabError);
    }

    private void OnLoginSuccess(LoginResult result)
    {
        IsLoggedIn = true;
        LoadEquippedCosmetics();
    }

    public void LoadEquippedCosmetics()
    {
        if (!IsLoggedIn) return;

        var request = new GetUserDataRequest
        {
            Keys = new List<string> { equippedUserDataKey }
        };

        PlayFabClientAPI.GetUserData(request, OnGetUserDataSuccess, OnPlayFabError);
    }

    private void OnGetUserDataSuccess(GetUserDataResult result)
    {
        currentEquippedIds.Clear();

        if (result.Data != null && result.Data.TryGetValue(equippedUserDataKey, out UserDataRecord record) && !string.IsNullOrEmpty(record.Value))
        {
            string[] split = record.Value.Split(',');
            foreach (string raw in split)
            {
                string trimmed = raw.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !currentEquippedIds.Contains(trimmed))
                {
                    currentEquippedIds.Add(trimmed);
                }
            }
        }
        else if (defaultEquippedCosmetics != null)
        {
            currentEquippedIds.AddRange(defaultEquippedCosmetics);
        }

        OnEquippedCosmeticsChanged?.Invoke(currentEquippedIds);
    }

    public void EquipCosmetic(string cosmeticId, bool exclusiveInCategory = false, IEnumerable<string> categoryIds = null)
    {
        if (string.IsNullOrEmpty(cosmeticId)) return;

        if (exclusiveInCategory && categoryIds != null)
        {
            foreach (string id in categoryIds)
            {
                currentEquippedIds.Remove(id);
            }
        }

        if (!currentEquippedIds.Contains(cosmeticId))
        {
            currentEquippedIds.Add(cosmeticId);
        }

        NotifyAndSave();
    }

    public void UnequipCosmetic(string cosmeticId)
    {
        if (string.IsNullOrEmpty(cosmeticId)) return;

        if (currentEquippedIds.Remove(cosmeticId))
        {
            NotifyAndSave();
        }
    }

    private void NotifyAndSave()
    {
        OnEquippedCosmeticsChanged?.Invoke(currentEquippedIds);

        if (!IsLoggedIn) return;

        string serialized = string.Join(",", currentEquippedIds);
        var request = new UpdateUserDataRequest
        {
            Data = new Dictionary<string, string>
            {
                { equippedUserDataKey, serialized }
            }
        };

        PlayFabClientAPI.UpdateUserData(request, _ => { }, OnPlayFabError);
    }

    private void OnPlayFabError(PlayFabError error)
    {
        Debug.LogWarning($"PlayFab error: {error.GenerateErrorReport()}");
        OnEquippedCosmeticsChanged?.Invoke(currentEquippedIds);
    }
}