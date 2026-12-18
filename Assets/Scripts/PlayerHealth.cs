using System;
using UnityEngine;
using Photon.Pun;

public class PlayerHealth : MonoBehaviourPun
{
    public event Action<float, float> OnHealthChanged;
    public event Action OnPlayerDied;

    [SerializeField] private float maxHealth = 100f;
    public float CurrentHealth { get; private set; }

    private void Awake()
    {
        CurrentHealth = maxHealth;
    }

    [PunRPC]
    public void TakeDamage(float amount)
    {
        if (CurrentHealth <= 0f)
            return;

        CurrentHealth = Mathf.Max(0f, CurrentHealth - Mathf.Abs(amount));
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);

        if (CurrentHealth <= 0f)
            OnPlayerDied?.Invoke();
    }

    public void ResetHealth()
    {
        CurrentHealth = maxHealth;
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
    }
}