using Unity.Netcode;
using UnityEngine;

public class NetworkGameSetup : NetworkBehaviour
{
    [Header("Prefabs")]
    public GameObject ballPrefab;

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

        GameObject ball = Instantiate(ballPrefab);
        ball.GetComponent<NetworkObject>().Spawn();
    }
}
