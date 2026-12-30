using UnityEngine;

/// <summary>
/// Shape of the canyon corridor. The scene builder places the floor and cliffs from it and the ship is
/// clamped against it, so the flyable lane always matches the rock.
/// </summary>
public static class CanyonPath
{
    public const float FloorHalfWidth = 35f;

    public const float StartZ = -60f;
    public const float EndZ = 520f;

    /// <summary>Flight stops well short of the canyon ends so they stay hidden in haze.</summary>
    public const float FlightMinZ = 8f;
    public const float FlightMaxZ = 330f;

    const float BendAmplitude = 26f;
    const float BendLength = 280f;
    const float BendStartZ = 20f;
    const float BendRampLength = 130f;

    public static float CenterX(float z)
    {
        var t = Mathf.Clamp01((z - BendStartZ) / BendRampLength);
        var ramp = t * t * (3f - 2f * t);
        return BendAmplitude * ramp * Mathf.Sin(2f * Mathf.PI * (z - BendStartZ) / BendLength);
    }

    public static float Slope(float z) => (CenterX(z + 0.5f) - CenterX(z - 0.5f));

    public static float HeadingDegrees(float z) => Mathf.Atan(Slope(z)) * Mathf.Rad2Deg;

    /// <summary>
    /// Converts a distance measured across the lane into the matching world X offset at this Z,
    /// so the lane keeps its width where it runs diagonally.
    /// </summary>
    public static float AcrossToX(float across, float z)
    {
        var slope = Slope(z);
        return across * Mathf.Sqrt(1f + slope * slope);
    }
}
