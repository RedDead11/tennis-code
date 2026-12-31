using UnityEngine;

[RequireComponent(typeof(PlayerHit))]
public class PlayerHitGizmos : MonoBehaviour
{
    [Header("Hit Area")]
    public bool showHitArea = true;
    public Color inRangeColor;
    public Color outOfRangeColor;

    [Header("Hit Direction")]
    public bool showHitDirection = true;

    PlayerHit playerHit;
    BoxCollider hitCollider;
    Color currentColor;

    void Awake()
    {
        playerHit = GetComponent<PlayerHit>();
        hitCollider = GetComponent<BoxCollider>();
        currentColor = outOfRangeColor;
    }

    // Mirror PlayerHit's trigger events to update color
    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Ball")) currentColor = inRangeColor;
    }

    void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Ball")) currentColor = outOfRangeColor;
    }

    void OnDrawGizmos()
    {
        if (showHitArea && hitCollider != null)
        {
            Gizmos.color = currentColor;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(hitCollider.center, hitCollider.size);
        }

        if (playerHit == null) playerHit = GetComponent<PlayerHit>(); // Awake hasn't run in edit mode
        if (showHitDirection && playerHit != null)
        {
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = Color.blue;
            Gizmos.DrawLine(transform.position, playerHit.targetPosition);
            Gizmos.DrawWireSphere(playerHit.targetPosition, 0.5f);
        }
    }
}