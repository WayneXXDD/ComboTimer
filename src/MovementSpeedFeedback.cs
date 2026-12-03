using System.Globalization;

namespace WayneComboTimer;

internal readonly record struct MovementSpeedChange(float Previous, float Current);

// Observed on the framework thread, after the speed state has been updated.
// Keep the previous applied multiplier across loading screens; skip intermediate native-speed frames.
internal sealed class MovementSpeedFeedback
{
    private float previous = 1f;

    internal MovementSpeedChange? Observe(bool ready, float effective, bool notify, bool suppress)
    {
        if (!ready) return null;
        effective = MovementSpeedRules.Normalize(effective);
        float before = previous;
        previous = effective;
        return notify && !suppress && before != effective ? new(before, effective) : null;
    }

    internal static float Effective(MovementSpeedState state, float selected)
        => state == MovementSpeedState.Active ? MovementSpeedRules.Normalize(selected) : 1f;

    internal static string Factor(float value)
        => value.ToString("0.00####", CultureInfo.InvariantCulture);

    internal static string Message(MovementSpeedChange change, string reason)
    {
        string before = Factor(change.Previous);
        string after = Factor(change.Current);
        // Distinguish very small valid changes even when the friendly format rounds them alike.
        if (before == after)
        {
            before = change.Previous.ToString("G9", CultureInfo.InvariantCulture);
            after = change.Current.ToString("G9", CultureInfo.InvariantCulture);
        }
        return $"移速: {before}x -> {after}x ({reason})";
    }
}
