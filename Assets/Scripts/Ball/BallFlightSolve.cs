using UnityEngine;

/// <summary>Shot aiming shared by the AI and the ball machine (same physics as BallFlight).</summary>
public static class BallFlightSolve
{
    /// <summary>
    /// Velocity that lands on target under gravity + the shot's spin, slowed until it clears the
    /// net tape with some margin.
    /// </summary>
    public static Vector3 Solve(Vector3 from, Vector3 to, float horizontalSpeed, ShotType spin, float strength,
                                float netTop = 0.72f, float netZ = 0f, float margin = 0.25f)
    {
        float g = -Physics.gravity.y - BallFlight.SpinAcceleration(spin, strength).y; // topspin pulls down, slice lifts
        Vector3 d = to - from;
        float dist = new Vector2(d.x, d.z).magnitude;
        Vector3 best = Vector3.zero;
        for (float s = horizontalSpeed; s >= 6f; s -= 0.5f)
        {
            float t = dist / s;
            float vy = (d.y + 0.5f * g * t * t) / t;
            best = new Vector3(d.x / t, vy, d.z / t);
            float f = Mathf.Abs(d.z) > 0.01f ? (netZ - from.z) / d.z : -1f;
            if (f <= 0f || f >= 1f) return best;
            float tn = f * t;
            if (from.y + vy * tn - 0.5f * g * tn * tn > netTop + margin) return best;
        }
        return best;
    }

    /// <summary>
    /// Steps the ball forward (gravity, spin, bounce response) and returns the first point after it
    /// bounces on the far side (z beyond netZ in direction sign) where it is at a comfortable hitting
    /// height on the way down, or its highest point if it never drops into that window.
    /// </summary>
    public static bool PredictContact(Vector3 pos, Vector3 vel, ShotType spin, float strength, float sideSign,
                                      out Vector3 contact, out float time, float netZ = 0f, float courtY = 0f)
    {
        const float dt = 0.02f;
        int bounces = 0;
        contact = pos; time = 0f;
        Vector3 bestHigh = pos; float bestHighT = 0f; bool any = false;
        for (int i = 0; i < 250; i++)
        {
            Vector3 acc = Physics.gravity + BallFlight.SpinAcceleration(spin, strength);
            vel += acc * dt;
            pos += vel * dt;
            time += dt;
            if (pos.y <= courtY && vel.y < 0f)
            {
                pos.y = courtY;
                vel = new Vector3(vel.x * 0.75f, -vel.y * 0.75f, vel.z * 0.75f);
                vel = BallFlight.BounceResponse(vel, spin, strength);
                strength *= BallFlight.SpinKeptAfterBounce;
                bounces++;
                if (bounces >= 2) break;
                continue;
            }
            bool farSide = Mathf.Sign(pos.z - netZ) == Mathf.Sign(sideSign);
            if (bounces == 1 && farSide)
            {
                if (!any || pos.y > bestHigh.y) { bestHigh = pos; bestHighT = time; any = true; }
                if (vel.y < 0f && pos.y < 1.3f && pos.y > 0.4f) { contact = pos; return true; }
            }
        }
        if (any) { contact = bestHigh; time = bestHighT; return true; }
        return false;
    }
}
