using System.Numerics;
using WayneComboTimer;

internal static class SimultaneousPlacementChecks
{
    internal static void Run()
    {
        int checks = 0;
        void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
        var owner = new PlacementDragOwner();
        owner.BeginFrame(true); owner.Claim(1, true, true); owner.Claim(2, true, true);
        Check(owner.Owns(1) && !owner.Owns(2), "Even overlapping unlocked frames cannot both claim the same click");
        Check(owner.AllowsMove(1) && !owner.AllowsMove(2), "The non-owning frame is immovable while the first frame is dragged");
        owner.Claim(2, false, true);
        Check(owner.Owns(1), "Hovering the second frame mid-drag cannot steal ownership");
        owner.BeginFrame(false);
        Check(owner.Active == 0, "Mouse release clears ownership");
        owner.BeginFrame(true); owner.Claim(2, true, true);
        Check(owner.Owns(2) && !owner.AllowsMove(1), "The countdown can own the next drag without moving the icon frame");
        owner.Release(1);
        Check(owner.Owns(2), "Resetting the other frame cannot release the active drag");
        owner.Release(2);
        Check(owner.Active == 0, "Locking the owning frame releases the drag");
        owner.Claim(1, false, true);
        Check(owner.Active == 0, "A programmatic HUD rebase cannot claim a drag without a click");

        var settings = new NextComboSettings();
        var original = new Vector2(321,456);
        ComboHintLayout.InitializePlacement(original, settings);
        var root = new Vector2(188,720);
        var viewport = new Vector2(1920,-40);
        foreach (float scale in new[] {.75f,1f,1.25f,1.5f,2f})
        {
            var before = ComboHintLayout.Calculate(original, settings, 2);
            var iconScreen = ComboHintLayout.ToScreen(before.IconTop, root, scale, viewport);
            var timerScreen = ComboHintLayout.ToScreen(before.Timer, root, scale, viewport);
            settings.CountdownOffset += ComboHintLayout.ScreenDrag(new(137,-89),scale);
            var moved = ComboHintLayout.Calculate(original, settings, 2);
            Check(ComboHintLayout.ToScreen(moved.IconTop,root,scale,viewport)==iconScreen,
                "Moving the countdown cannot change the icon screen position, even with both frames unlocked");
            Check(Vector2.Distance(ComboHintLayout.ToScreen(moved.Timer,root,scale,viewport)-timerScreen,new(137,-89))<.001f,
                "Countdown screen motion matches the mouse delta");
            timerScreen = ComboHintLayout.ToScreen(moved.Timer,root,scale,viewport);
            settings.IconAnchor += ComboHintLayout.ScreenDrag(new(-91,77),scale);
            var iconMoved = ComboHintLayout.Calculate(original, settings, 2);
            Check(ComboHintLayout.ToScreen(iconMoved.Timer,root,scale,viewport)==timerScreen,
                "Moving the icon frame cannot change the countdown screen position");
            Check(Vector2.Distance(ComboHintLayout.ToScreen(iconMoved.IconTop,root,scale,viewport)-iconScreen,new(-91,77))<.001f,
                "Icon screen motion matches its own mouse delta");
        }
        // Deliberately stale countdown-node coordinates are not an input to the icon transform.
        var fixedGeometry = ComboHintLayout.Calculate(original, settings, 2);
        var fixedIcon = ComboHintLayout.ToScreen(fixedGeometry.IconTop, root, 1.5f, viewport);
        settings.CountdownOffset += new Vector2(500,-300);
        Check(ComboHintLayout.ToScreen(ComboHintLayout.Calculate(original,settings,2).IconTop,root,1.5f,viewport)==fixedIcon,
            "A stale or independently moving countdown node cannot contaminate icon rendering");
        Console.WriteLine($"Passed {checks} simultaneous-unlock, drag-ownership and independent screen-coordinate checks.");
    }
}
