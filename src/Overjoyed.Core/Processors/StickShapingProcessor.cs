namespace Overjoyed.Core.Processors;

/// <summary>
/// "Accessible aim" v1: dead zone, response curve and smoothing for Move signals (sticks, gaze).
/// TODO (Person B, task B3): implement as described in docs/PERSON_B_TASKS.md, test first.
/// </summary>
public sealed class StickShapingProcessor : IProcessor
{    

    private readonly float _deadZone = 0.15f;
    private readonly float _exponent = 1.5f;
    private readonly float _smoothing = 0f;

    /// <summary>Movements shorter than this (0..1) become zero. Ignores small tremors.</summary>
    public float DeadZone
    {
        get => _deadZone;
        init
        {
            if (!(value >= 0f && value < 1f))
                throw new ArgumentOutOfRangeException(nameof(DeadZone), value, "DeadZone must be at least 0 and less than 1.");
            _deadZone = value;
        }
    }

    /// <summary>1 = linear. Above 1 = finer control near the centre.</summary>
    public float Exponent
    {
        get => _exponent;
        init
        {
            if (!(value > 0f && float.IsFinite(value)))
                throw new ArgumentOutOfRangeException(nameof(Exponent), value, "Exponent must be greater than 0.");
            _exponent = value;
        }
    }


    /// <summary>0 = off. Closer to 1 = smoother but laggier.</summary>
    public float Smoothing
    {
        get => _smoothing;
        init
        {
            if (!(value >= 0f && value < 1f))
                throw new ArgumentOutOfRangeException(nameof(Smoothing), value, "Smoothing must be at least 0 and less than 1.");
            _smoothing = value;
        }
    }

    /// Last output per stick, keyed by TriggerId. A missing entry means (0, 0).
    private readonly Dictionary<string, (double X, double Y)> _previous = new();

    public Signal? Process(Signal signal)
    {
        // Press and Release pass through untouched.
        if (signal.Kind != SignalKind.Move)
            return signal;

        // Steps 0 and 1: clean up and clamp.
        var (x, y, m) = SanitizeAndClamp(signal.X, signal.Y);

        // Steps 2 to 5: dead zone, rescale, curve, direction.
        double cx, cy;
        if (IsInDeadZone(m))
        {
            cx = 0.0;
            cy = 0.0;
        }
        else
        {
            double shaped = ApplyCurve(Rescale(m));
            (cx, cy) = ApplyDirection(x, y, m, shaped);
        }

        // Step 6: smoothing always runs, even for a dead-zone result.
        var (sx, sy) = ApplySmoothing(signal.TriggerId, cx, cy);

        return signal with { X = (float)sx, Y = (float)sy };
    }
    
    /// Step 1: Treat Nan/Infinity as 0, then clamp to length 1
    /// Returns the cleaned (x, y) and its length m (never more than 1)
    private static (double X, double Y, double M) SanitizeAndClamp(float rawX, float rawY)
    {
        double x = float.IsFinite(rawX) ? rawX : 0.0;
        double y = float.IsFinite(rawY) ? rawY : 0.0;

        double m = Math.Sqrt(x * x + y * y);
        if (m > 1.0) 
        {
            x /= m;
            y /= m;
            m = 1.0;
        }

        return (x, y, m); 
    }

    /// Step 2: True if the stick is inside the dead zone and the result must be (0, 0)
    private bool IsInDeadZone(double m) => m == 0.0 || m < DeadZone;

    /// Step 3: shift the length so the dead-zone edge becomes 0 and full tilt stays 1.
    /// Only call this when m is outside the dead zone.
    private double Rescale(double m) => (m - DeadZone) / (1.0 - DeadZone);

    /// Step 4: apply the response curve to the rescaled length (0..1).
    private double ApplyCurve(double rescaled) => Math.Pow(rescaled, Exponent);

    /// Step 5: put the shaped length back onto the original direction.
    /// Only call this outside the dead zone, so m is never 0.
    private static (double X, double Y) ApplyDirection(double x, double y, double m, double shapedLength) => (x / m * shapedLength, y / m * shapedLength);

    /// Step 6: blend with the previous output of this stick, snap tiny values to 0, remember the result.
    private (double X, double Y) ApplySmoothing(string triggerId, double cx, double cy)
    {
        _previous.TryGetValue(triggerId, out var prev); // default is (0, 0)

        double s = Smoothing;
        double x = prev.X * s + cx * (1.0 - s);
        double y = prev.Y * s + cy * (1.0 - s);

        // Without this, smoothing approaches 0 forever and never arrives.
        if (Math.Abs(x) < 0.001) x = 0.0;
        if (Math.Abs(y) < 0.001) y = 0.0;

        _previous[triggerId] = (x, y);
        return (x, y);
    }
}
