using System.Collections;
using UnityEngine;

public class CamController : MonoBehaviour
{
    Transform ball;

    [Header("Follow Settings")]
    public float smoothing = 2f;
    public float xOffset = 0f;

    [Tooltip("0 = follow the ball left/right, 1 = follow your player. A blend keeps you and the incoming ball both in view.")]
    [Range(0f, 1f)] public float playerWeight = 0.55f;

    [Header("Clamp Limits")]
    public float minX = -4f;
    public float maxX = 4f;

    private float fixedY;
    private float fixedZ;
    private float followX;
    private bool followInit;

    IEnumerator Start()
    {
        while (GameManager.Instance == null || GameManager.Instance.Ball == null)
            yield return null;

        ball = GameManager.Instance.Ball.transform;

        if (ball == null)
            Debug.LogError("Ball not assigned");

        // Online guest: you play from the far end, so the camera sits behind that baseline instead
        if (MatchSides.IsGuest)
        {
            transform.position = new Vector3(transform.position.x, transform.position.y, -transform.position.z);
            var e = transform.eulerAngles;
            transform.rotation = Quaternion.Euler(e.x, e.y + 180f, e.z);
        }

        fixedY = transform.position.y;
        fixedZ = transform.position.z;
    }

    void LateUpdate()
    {
        FollowBallX();
    }

    void FollowBallX()
    {
        if (ball == null) return; // ball not spawned yet

        float followTarget = ball.position.x;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player != null) followTarget = Mathf.Lerp(ball.position.x, player.transform.position.x, playerWeight);
        float targetX = followTarget + xOffset;

        // ✅ Clamp so camera never leaves court
        targetX = Mathf.Clamp(targetX, minX, maxX);

        // Follow from our own x (not transform.x, which includes the shake)
        if (!followInit) { followX = transform.position.x; followInit = true; }
        followX = Mathf.Lerp(followX, targetX, smoothing * Time.deltaTime);

        transform.position = new Vector3(followX, fixedY, fixedZ) + MatchFX.ShakeOffset;
    }
}