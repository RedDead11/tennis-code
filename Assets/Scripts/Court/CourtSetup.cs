using UnityEngine;

public class CourtSetup : MonoBehaviour
{
    public Transform player1CourtCenter;
    public Transform player2CourtCenter;

    void Awake()
    {
        GameManager.EnsureInstance().RegisterCourtCenters(player1CourtCenter, player2CourtCenter);
    }
}
