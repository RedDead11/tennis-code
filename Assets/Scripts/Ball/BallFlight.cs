using UnityEngine;

/// <summary>
/// How spin changes the ball, in one place so the real ball, the landing markers and the aim
/// preview all agree.
///   Topspin  dips (extra pull down in flight) and kicks up and forward off the bounce
///   Slice    backspin lift keeps it floating low over the net; it stays low and skids after the bounce
///   Lob      light topspin so it drops in rather than sailing long
///   Flat     no spin; keeps its pace through the bounce
///   Serve    flat serve dip (a kick serve uses Topspin instead)
///   Smash    none: struck flat and hard downwards
/// strength: 0..1 (how much spin is still on the ball; it bleeds off with each bounce).
/// </summary>
public static class BallFlight
{
    // In-flight vertical acceleration from spin (m/s², + = lift)
    public static float TopspinDip = 5.0f;
    public static float SliceLift = 3.0f;
    public static float LobDip = 1.6f;
    // Serves are struck down at the box from above head height; real ones dip hard (flat + kick).
    // This pull is what lets a fast serve clear the net and still land in.
    public static float ServeDip = 10f;

    // Spin left on the ball after each bounce
    public const float SpinKeptAfterBounce = 0.35f;

    // Visual spin, degrees per second at full strength (+ = rolling forward over the top)
    public static float VisualSpinRate(ShotType s) => s switch
    {
        ShotType.Topspin => 2000f,
        ShotType.Lob => 900f,
        ShotType.Slice => -1400f,
        ShotType.Flat => 300f,
        ShotType.Serve => 1200f,
        ShotType.Smash => 500f,
        _ => 200f,
    };

    public static Vector3 SpinAcceleration(ShotType spin, float strength)
    {
        float a = spin switch
        {
            ShotType.Topspin => -TopspinDip,
            ShotType.Slice => SliceLift,
            ShotType.Lob => -LobDip,
            ShotType.Serve => -ServeDip,
            _ => 0f,
        };
        return new Vector3(0f, a * strength, 0f);
    }

    /// <summary>Changes the velocity coming off a bounce (after the physics material has done its part).</summary>
    public static Vector3 BounceResponse(Vector3 v, ShotType spin, float strength)
    {
        float up = 1f, along = 1f;
        switch (spin)
        {
            case ShotType.Topspin: up = 1f + 0.35f * strength; along = 1f + 0.10f * strength; break; // kicks up and on
            case ShotType.Lob: up = 1f + 0.15f * strength; along = 1f + 0.04f * strength; break;
            case ShotType.Slice: up = 1f - 0.45f * strength; along = 1f - 0.06f * strength; break;    // stays low, skids
            case ShotType.Flat: along = 1f + 0.03f * strength; break;                                  // keeps its pace
        }
        return new Vector3(v.x * along, v.y * up, v.z * along);
    }
}
