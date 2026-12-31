using UnityEngine;

public class BallRules : MonoBehaviour
{
    Ball ball;

    void Awake()
    {
        ball = GetComponent<Ball>();
    }

    public void OnBounce(int bounceCount, bool onPlayerSide, bool isCourt, bool isGrass)
    {
        // A serve's first bounce is judged by the service box rules
        if (ServeController.Active && ServeController.Instance.ServeInFlight)
        {
            ServeController.Instance.OnServeBounce(ball, transform.position, isGrass);
            return;
        }

        if (bounceCount == 1)
        {
            bool playerHitIntoOwnHalf = ball.lastHitBy == HitBy.Player && onPlayerSide;
            bool aiHitIntoOwnHalf = ball.lastHitBy == HitBy.AI && !onPlayerSide;

            // A fault on the first bounce (out, or never crossed the net) loses the point
            // for whoever hit it, whichever side of the net the ball landed on.
            if (playerHitIntoOwnHalf || aiHitIntoOwnHalf || isGrass)
            {
                bool playerScored = ball.lastHitBy == HitBy.AI;
                ball.AwardPoint(playerScored, isGrass && !playerHitIntoOwnHalf && !aiHitIntoOwnHalf ? PointReason.Out : PointReason.IntoOwnHalf);
                return;
            }
        }

        // Second bounce: the player on that side failed to return it
        if (bounceCount >= 2)
        {
            bool ace = ServeController.Active && ServeController.Instance.IsAce(ball.lastHitBy);
            ball.AwardPoint(!onPlayerSide, ace ? PointReason.Ace : PointReason.DoubleBounce);
        }
    }

    /// <summary>
    /// The ball reached the wall behind / beside the court. Real rules: the point is over the moment
    /// it touches anything outside the court.
    ///   · not bounced yet  -> out: the hitter loses
    ///   · bounced in       -> the receiver didn't get it back: the hitter's winner
    ///   · a serve          -> fault (long)
    /// </summary>
    public void OnHitWall()
    {
        if (ServeController.Active && ServeController.Instance.ServeInFlight)
        {
            ServeController.Instance.Fault(ball, "Long");
            return;
        }
        if (ball.lastHitBy == HitBy.None) return;

        bool hitterIsPlayer = ball.lastHitBy == HitBy.Player;
        if (ball.bounceCount >= 1)
        {
            bool ace = ServeController.Active && ServeController.Instance.IsAce(ball.lastHitBy);
            ball.AwardPoint(playerScored: hitterIsPlayer, ace ? PointReason.Ace : PointReason.Winner, ace ? "" : "Past the receiver");
        }
        else
            ball.AwardPoint(playerScored: !hitterIsPlayer, PointReason.Out, "Hit the wall");
    }

    public void OnHitPlayer(bool hitAi)
    {
        // Whoever got hit, loses the point
        ball.AwardPoint(hitAi, PointReason.HitBody);
    }

    public void OnNetFoul(bool cameFromPlayerSide)
    {
        ball.AwardPoint(!cameFromPlayerSide, PointReason.IntoOwnHalf);
    }
}
