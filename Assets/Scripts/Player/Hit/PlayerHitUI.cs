using UnityEngine;
using UnityEngine.UI;

public class PlayerHitUI : MonoBehaviour
{
    [Header("References")]
    public PlayerHit playerHit;
    public Image fillHolder;
    public Image powerBarFill;

    [Header("Colors")]
    public Color emptyColor = Color.green;
    public Color fullColor = Color.red;

    [Header("Settings")]
    public float fillSpeed = 8f;
    float displayedFill = 0f;

    void Awake()
    {
        SetBarVisible(false);
    }

    void Update()
    {
        if (playerHit == null || powerBarFill == null) return;

        bool holding = playerHit.IsHolding;

        SetBarVisible(holding);

        if (holding)
        {
            // Smoothly fill up
            displayedFill = Mathf.MoveTowards(displayedFill, playerHit.PowerPercent, fillSpeed * Time.deltaTime);
        }
        else
        {
            // Instantly drain when released
            displayedFill = 0f;
        }

        powerBarFill.fillAmount = displayedFill;
        powerBarFill.color = Color.Lerp(emptyColor, fullColor, displayedFill);
    }

    // ─────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────

    void SetBarVisible(bool visible)
    {
        if (fillHolder.gameObject.activeSelf != visible)
        {
            fillHolder.gameObject.SetActive(visible);
        }
    }
}