using WayneComboTimer;

internal static class DistanceRoutingChecks
{
    internal static void Run()
    {
        string[] hosts = ["_TargetInfo", "_TargetInfoMainTarget", "_FocusTargetInfo", "_ScreenText"];
        int cases = 0, candidates = 0, oldLookups = 0, newLookups = 0;
        for (int attach = -1; attach <= 5; attach++)
        for (int type = -1; type <= 8; type++)
        for (int flags = 0; flags < 256; flags++)
        {
            bool Flag(int bit) => (flags & bit) != 0;
            var widget = new DistanceWidget
            {
                UIAttachType = attach, ApplicableTargetType = type, Enabled = Flag(1),
                HideInCombat = Flag(2), HideOutOfCombat = Flag(4)
            };
            bool combat = Flag(8), split = Flag(16), enabled = Flag(32), hasTarget = Flag(64), hasPlayer = Flag(128);
            string bar = split ? "_TargetInfoMainTarget" : "_TargetInfo";
            // 2.2.1.0 host routing, including automatic attachment and unexpected values.
            string expected = attach == 1 || attach == 4 ? "_ScreenText"
                : attach == 3 || attach == 0 && type == 2 ? "_FocusTargetInfo"
                : attach == 0 && type is 3 or 4 or 5 ? "_ScreenText" : bar;
            foreach (var host in hosts)
            {
                bool oldShow = enabled && widget.Enabled && hasPlayer && hasTarget &&
                    !(combat && widget.HideInCombat) && !(!combat && widget.HideOutOfCombat) && host == expected;
                string? fixedHost = DisplayRules.FixedDistanceHost(widget);
                bool lookup = enabled && hasPlayer && DisplayRules.MayShowDistance(widget, host, combat, fixedHost);
                bool show = lookup && hasTarget && (fixedHost ?? bar) == host;
                if (oldShow != show) throw new InvalidOperationException($"Host mismatch {host}/{type}/{attach}/{flags}");
                cases++;
                if (lookup) candidates++;
                if (enabled && widget.Enabled && hasPlayer && hasTarget && !(combat ? widget.HideInCombat : widget.HideOutOfCombat))
                {
                    oldLookups++;
                    if (lookup) newLookups++;
                }
            }
        }
        if (newLookups > oldLookups/2) throw new InvalidOperationException("Unrelated hosts still query targets.");
        Console.WriteLine($"Distance routing: {cases} matched, {candidates} candidate lookups. Active trace {oldLookups} -> {newLookups}.");
    }
}
