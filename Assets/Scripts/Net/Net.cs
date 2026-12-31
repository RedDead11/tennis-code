using UnityEngine;

public class Net : MonoBehaviour
{
    // Touching the net is not a fault by itself (a "net cord" that rolls over
    // stays in play). BallRules decides the point when the ball lands:
    // if it drops back on the hitter's side, the hitter loses the point.
    // A ball that dies on the net is handled by Ball's stuck-ball check.
    void OnCollisionEnter(Collision collision)
    {
        if (!collision.gameObject.CompareTag("Ball")) return;

        Ball ball = collision.gameObject.GetComponent<Ball>();
        if (ball == null || !ball.ballInPlay) return;

        ball.OnNetTouch();
    }
}
