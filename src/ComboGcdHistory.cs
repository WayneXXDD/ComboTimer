namespace WayneComboTimer;

// Read-only history from the game's shared GCD recast group; queued commands are never treated as executed.
internal sealed class ComboGcdHistory
{
    private uint observed;
    private float elapsed;
    private bool active, casting;
    private double lastTime = double.NegativeInfinity;
    internal uint Last { get; private set; }
    internal uint Revision { get; private set; }
    internal bool Recent(double now) => Last != 0 && now - lastTime is >= 0 and < 30;

    internal void Reset()
    { observed = Last = Revision = 0; elapsed = 0; active = casting = false; lastTime = double.NegativeInfinity; }

    internal void Observe(uint action, bool recastActive, float recastElapsed, float total, bool isCasting, double now)
    {
        bool valid = action != 0 && double.IsFinite(now) && float.IsFinite(recastElapsed) && float.IsFinite(total) &&
            total is > 0 and <= 10 && recastElapsed >= 0;
        if (!valid) { active = false; casting = false; return; }
        bool started = recastActive && (action != observed || !active || recastElapsed + .05f < elapsed);
        // A completed/cancelled cast is subsequently checked against its real combo/status/gauge state by the planner.
        if (!isCasting && (started || casting && recastActive))
        { Last = action; lastTime = now; Revision++; }
        observed = action; elapsed = recastElapsed; active = recastActive; casting = isCasting;
    }
}
