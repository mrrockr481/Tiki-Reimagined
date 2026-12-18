using System;
using System.IO;
using UnityEngine;

[Serializable]
public class SavedPlayerAccount
{
    public string accountId = "";
    public string displayName = "";
    public string updatedAtUtc = "";
}

public static class PlayerAccountStorage
{
    private const string AccountFileName = "player_account.json";
    private const string PrefAccountJson = "PlayerAccount_JsonBackup";
    private const string PrefDisplayName = "PlayerUI_DisplayName";
    private const string PrefAccountId = "PhotonAuth_PersistentUserId";

    private static string AccountFilePath => Path.Combine(Application.persistentDataPath, AccountFileName);

    public static event Action<SavedPlayerAccount> OnAccountSaved;

    public static SavedPlayerAccount LoadOrCreateAccount()
    {
        SavedPlayerAccount account = ReadFromDisk();

        if (account == null || string.IsNullOrWhiteSpace(account.accountId))
        {
            string savedId = PlayerPrefs.GetString(PrefAccountId, "");
            if (string.IsNullOrWhiteSpace(savedId))
                savedId = $"Acc_{SystemInfo.deviceUniqueIdentifier.GetHashCode():X8}_{UnityEngine.Random.Range(1000, 9999)}";

            string savedName = PlayerPrefs.GetString(PrefDisplayName, "");
            if (string.IsNullOrWhiteSpace(savedName))
                savedName = $"Player_{savedId.Substring(Math.Max(0, savedId.Length - 4))}";

            account = new SavedPlayerAccount
            {
                accountId = savedId.Trim(),
                displayName = savedName.Trim(),
                updatedAtUtc = DateTime.UtcNow.ToString("o")
            };

            SaveAccount(account);
        }
        else
        {
            string prefName = PlayerPrefs.GetString(PrefDisplayName, "");
            if (!string.IsNullOrWhiteSpace(prefName) && prefName.Trim() != account.displayName)
            {
                account.displayName = prefName.Trim();
                SaveAccount(account);
            }
            else if (string.IsNullOrWhiteSpace(account.displayName))
            {
                account.displayName = !string.IsNullOrWhiteSpace(prefName)
                    ? prefName.Trim()
                    : $"Player_{account.accountId.Substring(Math.Max(0, account.accountId.Length - 4))}";
                SaveAccount(account);
            }
        }

        return account;
    }

    public static void SetDisplayName(string newDisplayName)
    {
        if (string.IsNullOrWhiteSpace(newDisplayName)) return;

        SavedPlayerAccount account = LoadOrCreateAccount();
        account.displayName = newDisplayName.Trim();
        account.updatedAtUtc = DateTime.UtcNow.ToString("o");
        SaveAccount(account);
    }

    public static void LinkPlayFabAccountId(string playFabId)
    {
        if (string.IsNullOrWhiteSpace(playFabId)) return;

        SavedPlayerAccount account = LoadOrCreateAccount();
        account.accountId = playFabId.Trim();
        account.updatedAtUtc = DateTime.UtcNow.ToString("o");
        SaveAccount(account);
    }

    public static void SaveAccount(SavedPlayerAccount account)
    {
        if (account == null) return;

        if (string.IsNullOrWhiteSpace(account.accountId))
            account.accountId = $"Acc_{UnityEngine.Random.Range(100000, 999999)}";

        if (string.IsNullOrWhiteSpace(account.displayName))
            account.displayName = $"Player_{account.accountId.Substring(Math.Max(0, account.accountId.Length - 4))}";

        account.accountId = account.accountId.Trim();
        account.displayName = account.displayName.Trim();
        account.updatedAtUtc = DateTime.UtcNow.ToString("o");

        string json = JsonUtility.ToJson(account, true);

        try
        {
            string dir = Path.GetDirectoryName(AccountFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(AccountFilePath, json);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[PlayerAccountStorage] Disk write fallback to PlayerPrefs: {ex.Message}");
        }

        PlayerPrefs.SetString(PrefAccountJson, json);
        PlayerPrefs.SetString(PrefAccountId, account.accountId);
        PlayerPrefs.SetString(PrefDisplayName, account.displayName);
        PlayerPrefs.Save();

        OnAccountSaved?.Invoke(account);
    }

    private static SavedPlayerAccount ReadFromDisk()
    {
        try
        {
            if (File.Exists(AccountFilePath))
            {
                string json = File.ReadAllText(AccountFilePath);
                if (!string.IsNullOrWhiteSpace(json))
                    return JsonUtility.FromJson<SavedPlayerAccount>(json);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[PlayerAccountStorage] Disk read issue: {ex.Message}");
        }

        string backupJson = PlayerPrefs.GetString(PrefAccountJson, "");
        if (!string.IsNullOrWhiteSpace(backupJson))
        {
            try
            {
                return JsonUtility.FromJson<SavedPlayerAccount>(backupJson);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }
}