using UnityEngine;

/// <summary>
/// Match statistics for the end screen, collected from MatchEvents (added by ScoreManager).
///   winner = a point won by your own shot that the opponent never touched again (ace excluded)
///   error  = a point lost by your own shot going out / into the net / dying on the net
/// </summary>
public class MatchStats : MonoBehaviour
{
    public static MatchStats Instance { get; private set; }

    public class Side
    {
        public int points, aces, doubleFaults, winners, errors;
        public float fastestServe, fastestShot; // km/h
    }

    public readonly Side You = new Side();
    public readonly Side Ai = new Side();
    public int LongestRally { get; private set; }
    public int PointsPlayed { get; private set; }
    public float MatchSeconds => Time.time - startTime;

    int rallyHits;
    float startTime;

    void Awake()
    {
        Instance = this;
        startTime = Time.time;
    }

    void OnEnable()
    {
        MatchEvents.Hit += OnHit;
        MatchEvents.PointWon += OnPointWon;
    }

    void OnDisable()
    {
        MatchEvents.Hit -= OnHit;
        MatchEvents.PointWon -= OnPointWon;
    }

    void OnHit(HitBy who, ShotType shot, float power, Vector3 pos, float speed)
    {
        rallyHits++;
        var s = who == HitBy.Player ? You : Ai;
        float kmh = speed * 3.6f;
        if (shot == ShotType.Serve) s.fastestServe = Mathf.Max(s.fastestServe, kmh);
        else s.fastestShot = Mathf.Max(s.fastestShot, kmh);
    }

    void OnPointWon(bool playerScored, PointReason reason)
    {
        if (MatchSettings.Practice) return;

        var winner = playerScored ? You : Ai;
        var loser = playerScored ? Ai : You;
        HitBy winnerId = playerScored ? HitBy.Player : HitBy.AI;
        HitBy lastHitter = GameManager.Instance != null && GameManager.Instance.Ball != null
            ? GameManager.Instance.Ball.lastHitBy : HitBy.None;

        winner.points++;
        PointsPlayed++;

        switch (reason)
        {
            case PointReason.Ace: winner.aces++; break;
            case PointReason.DoubleFault: loser.doubleFaults++; break;
            case PointReason.DoubleBounce:
            case PointReason.Winner:
            case PointReason.HitBody:
                if (lastHitter == winnerId) winner.winners++;
                break;
            case PointReason.Out:
            case PointReason.IntoOwnHalf:
            case PointReason.DeadBall:
                if (lastHitter != winnerId) loser.errors++;
                break;
        }

        LongestRally = Mathf.Max(LongestRally, rallyHits);
        rallyHits = 0;
    }
}
