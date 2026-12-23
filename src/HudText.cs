using System.Numerics;
using Dalamud.Plugin.Services;
using Dalamud.Interface.Textures;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.System.Memory;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

// Native HUD layout and styling adapted from Simple Tweaks' Combo Timer (AGPL-3.0).
internal sealed unsafe class HudText(ITextureProvider textures)
{
    private const uint NodeId = 0x57544354;
    private string? lastText;
    private byte lastFontSize;
    private nint activeHost;
    private float? secondsRemaining;
    private float progressFraction;
    private readonly ComboProgress progress = new();
    private readonly ComboHint[] nextHints = new ComboHint[8];
    private int hintCount;
    private bool previewCountdown;
    private readonly PlacementDragOwner placementOwner = new();
    private readonly ComboPlacementFrame iconsFrame = new();
    private readonly ComboPlacementFrame countdownFrame = new();

    internal void Draw(AtkUnitBase* addon, Configuration config, float? seconds, bool showIdle, bool viper = false, uint actor = 0, ReadOnlySpan<ComboHint> hints = default, bool editIcons = false, bool editCountdown = false)
    {
        if (addon == null || addon->RootNode == null)
            return;

        if (activeHost != (nint)addon) { lastText = null; progress.Reset(); }
        activeHost = (nint)addon;
        secondsRemaining = seconds;
        previewCountdown = editCountdown && seconds is null;
        hintCount = config.NextCombo.Enabled ? Math.Min(hints.Length, nextHints.Length) : 0;
        hints[..hintCount].CopyTo(nextHints);
        progressFraction = progress.Fraction(seconds, viper, actor);
        var text = (AtkTextNode*)FindNode(addon);
        if (seconds == null && !showIdle && !editIcons && !editCountdown && hintCount == 0)
        {
            if (text != null)
                text->AtkResNode.ToggleVisibility(false);
            return;
        }
        if (text == null)
        {
            text = Create(addon);
            if (text == null)
                return;
            lastText = null;
        }

        ref var node = ref text->AtkResNode;
        node.ToggleVisibility(true);
        var original = new Vector2(-45f + config.OffsetX, 15f + config.OffsetY);
        var geometry = ComboHintLayout.Calculate(original, config.NextCombo, hintCount);
        node.SetPositionFloat(geometry.Timer.X, geometry.Timer.Y);
        var fontSize = (byte)Math.Clamp(config.FontSize, 6, 255);
        if (lastFontSize != fontSize) { lastText = null; lastFontSize = fontSize; }
        text->FontSize = text->LineSpacing = fontSize;
        // Use the original Simple Tweaks text box in both modes; icon visibility never changes font or alignment.
        if (node.Height != ComboHintLayout.NativeTextHeight) node.SetHeight(ComboHintLayout.NativeTextHeight);
        var c = Vector4.Clamp(DisplayRules.ComboColor(config.Color, config.ComboVisual, seconds), Vector4.Zero, Vector4.One) * 255f;
        var e = Vector4.Clamp(config.EdgeColor, Vector4.Zero, Vector4.One) * 255f;
        text->TextColor.R = (byte)c.X; text->TextColor.G = (byte)c.Y;
        text->TextColor.B = (byte)c.Z; text->TextColor.A = (byte)c.W;
        text->EdgeColor.R = (byte)e.X; text->EdgeColor.G = (byte)e.Y;
        text->EdgeColor.B = (byte)e.Z; text->EdgeColor.A = (byte)e.W;
        var places = Math.Clamp(config.DecimalPlaces, 0, 4);
        var format = (config.LeadingZero ? "00" : "0") + (places > 0 ? "." + new string('0', places) : "");
        var display = (seconds ?? (previewCountdown ? 20f : 0f)).ToString(format);
        if (!config.NoComboText)
            display = "Combo\n" + display;
        if (seconds is null && !showIdle && !editCountdown) display = ""; // Invisible text keeps the preview anchor current.
        if (display != lastText)
        {
            text->SetText(display);
            lastText = display;
        }
    }


    internal void ClearProgress()
    {
        activeHost = 0; secondsRemaining = null; progressFraction = 0; progress.Reset(); lastText = null; hintCount = 0; previewCountdown = false;
        iconsFrame.Reset(); countdownFrame.Reset(); placementOwner.Reset();
    }

    internal void DrawNext(AtkUnitBase* addon, Configuration config, bool enabled, bool editIcons = false)
    {
        bool preview = editIcons && hintCount == 0;
        if (!enabled || !config.NextCombo.Enabled || (!preview && hintCount == 0) ||
            addon == null || !addon->IsVisible || addon->RootNode == null ||
            !addon->RootNode->IsVisible() || (nint)addon != activeHost) return;
        var scale = Math.Clamp(addon->Scale, .1f, 5);
        var root = new Vector2(addon->RootNode->ScreenX, addon->RootNode->ScreenY);
        var viewport = ImGui.GetMainViewport().Pos;
        var original = new Vector2(-45f + config.OffsetX, 15f + config.OffsetY);
        var geometry = ComboHintLayout.Calculate(original, config.NextCombo, hintCount);
        var size = new Vector2(geometry.Size) * scale;
        var draw = ImGui.GetBackgroundDrawList();
        int count = preview ? 2 : hintCount;
        if (config.NextCombo.FrameEnabled || editIcons)
        {
            var bounds = IconBounds(geometry, count, true);
            var min = ComboHintLayout.ToScreen(bounds.Min, root, scale, viewport);
            var max = ComboHintLayout.ToScreen(bounds.Max, root, scale, viewport);
            ComboPlacementFrame.DrawSharedFrame(min, max, scale);
        }
        for (int i = 0; i < count; i++)
        {
            var top = ComboHintLayout.ToScreen(geometry.Icon(i, count), root, scale, viewport);
            if (preview)
            {
                draw.AddRectFilled(top, top + size, 0xA0303030, 4);
                draw.AddRect(top, top + size, ImGui.GetColorU32(ImGuiCol.PlotHistogram), 4);
                string label = i == 0 ? "1" : "2";
                draw.AddText(top + (size - ImGui.CalcTextSize(label)) / 2, ImGui.GetColorU32(ImGuiCol.Text), label);
                continue;
            }
            var texture = textures.GetFromGameIcon(new GameIconLookup(nextHints[i].Icon)).GetWrapOrDefault();
            if (texture != null) draw.AddImage(texture.Handle, top, top + size);
        }
    }

    // Wrap only the visible icons; their saved anchor and the native countdown stay unchanged.
    private static (Vector2 Min, Vector2 Max) IconBounds(ComboHintGeometry geometry, int count, bool framed)
    {
        var padding = new Vector2(framed ? 6 : 0);
        return (geometry.Icon(0, count) - padding,
            geometry.Icon(count - 1, count) + new Vector2(geometry.Size) + padding);
    }

    internal void DrawPlacementFrames(AtkUnitBase* addon, Configuration config, bool enabled,
        ref bool editIcons, ref bool editCountdown, Action changed)
    {
        if ((!editIcons && !editCountdown) || !enabled || addon == null || !addon->IsVisible || addon->RootNode == null ||
            !addon->RootNode->IsVisible() || (nint)addon != activeHost)
        { iconsFrame.Reset(); countdownFrame.Reset(); placementOwner.Reset(); return; }
        placementOwner.BeginFrame(ImGui.IsMouseDown(ImGuiMouseButton.Left));
        var scale = Math.Clamp(addon->Scale, .1f, 5);
        var root = new Vector2(addon->RootNode->ScreenX, addon->RootNode->ScreenY);
        var viewport = ImGui.GetMainViewport().Pos;
        var next = config.NextCombo;
        var original = new Vector2(-45f + config.OffsetX, 15f + config.OffsetY);
        var geometry = ComboHintLayout.Calculate(original, next, hintCount);
        var timer = ComboHintLayout.ToScreen(geometry.Timer, root, scale, viewport);
        if (!next.Enabled) editIcons = false;
        if (editIcons)
        {
            var bounds = IconBounds(geometry, hintCount == 0 ? 2 : hintCount, true);
            var top = ComboHintLayout.ToScreen(bounds.Min, root, scale, viewport);
            var bottom = ComboHintLayout.ToScreen(bounds.Max, root, scale, viewport);
            if (iconsFrame.Draw("###NexusComboIconsPlacement", ref editIcons, top, bottom, placementOwner, 1,
                out var pixels, scale))
            {
                var delta = ComboHintLayout.ScreenDrag(pixels, scale);
                if (delta != Vector2.Zero)
                {
                    next.IconAnchor = (next.IconAnchor ?? ComboHintLayout.LegacyIconAnchor(original, next)) + delta;
                    changed();
                }
            }
        }
        else { iconsFrame.Reset(); placementOwner.Release(1); }
        if (editCountdown)
        {
            var bounds = ComboHintLayout.CountdownBounds(config.FontSize, config.NoComboText);
            var text = (AtkTextNode*)FindNode(addon);
            ushort width = 0, height = 0;
            if (text != null) text->GetTextDrawSize(&width, &height);
            float textWidth = width > 0 ? width : 200;
            float textHeight = height > 0 ? height : bounds.Height;
            // The original native text is centered in its 200 x 14 box. Measure only while editing;
            // the frame fits the glyphs without moving or changing that native text box.
            var top = timer + new Vector2((200 - textWidth) / 2, (ComboHintLayout.NativeTextHeight - textHeight) / 2) * scale;
            var bottom = top + new Vector2(textWidth, textHeight) * scale;
            var padding = new Vector2(6 * scale);
            var edge = new Vector2(2 * scale);
            ComboPlacementFrame.DrawSharedFrame(top - padding, bottom + padding, scale, top - edge, bottom + edge);
            if (countdownFrame.Draw("###NexusComboCountdownPlacement", ref editCountdown, top - padding, bottom + padding, placementOwner, 2,
                out var pixels, scale))
            {
                var delta = ComboHintLayout.ScreenDrag(pixels, scale);
                if (delta != Vector2.Zero) { next.CountdownOffset += delta; changed(); }
            }
        }
        else { countdownFrame.Reset(); placementOwner.Release(2); }
    }

    internal void DrawProgress(AtkUnitBase* addon, Configuration config, bool enabled)
    {
        if (!enabled || !config.ComboVisual.ProgressBarEnabled || secondsRemaining is not > 0 ||
            addon == null || !addon->IsVisible || addon->RootNode == null ||
            !addon->RootNode->IsVisible() || (nint)addon != activeHost) return;
        var node = FindNode(addon);
        if (node == null || !node->IsVisible()) return;
        var visual = config.ComboVisual;
        var scale = Math.Clamp(addon->Scale, .1f, 5);
        var top = new Vector2(node->ScreenX, node->ScreenY) + Dalamud.Bindings.ImGui.ImGui.GetMainViewport().Pos;
        top += new Vector2(visual.ProgressOffset.X,
            config.FontSize * (config.NoComboText ? 1 : 2) + 4 + visual.ProgressOffset.Y) * scale;
        var size = new Vector2(visual.ProgressWidth, visual.ProgressHeight) * scale;
        var draw = Dalamud.Bindings.ImGui.ImGui.GetBackgroundDrawList();
        draw.AddRectFilled(top, top + size, Dalamud.Bindings.ImGui.ImGui.GetColorU32(visual.ProgressBackground), 2);
        if (progressFraction > 0)
            draw.AddRectFilled(top, top + new Vector2(size.X * progressFraction, size.Y),
                Dalamud.Bindings.ImGui.ImGui.GetColorU32(DisplayRules.ComboColor(config.Color, visual, secondsRemaining)), 2);
    }

    private static AtkResNode* FindNode(AtkUnitBase* addon)
    {
        if (addon == null || addon->UldManager.NodeList == null || addon->UldManager.NodeListCount > 4096)
            return null;
        for (int i = 0; i < addon->UldManager.NodeListCount; i++)
        {
            var node = addon->UldManager.NodeList[i];
            if (node != null && node->NodeId == NodeId && node->Type == NodeType.Text)
                return node;
        }
        return null;
    }

    private static AtkTextNode* Create(AtkUnitBase* addon)
    {
        var text = IMemorySpace.GetUISpace()->Create<AtkTextNode>();
        if (text == null)
            return null;
        var node = &text->AtkResNode;
        node->Type = NodeType.Text;
        node->NodeId = NodeId;
        node->NodeFlags = NodeFlags.AnchorLeft | NodeFlags.AnchorTop;
        node->SetWidth(200);
        node->SetHeight(14);
        node->Color.R = node->Color.G = node->Color.B = node->Color.A = 255;
        text->AlignmentFontType = 0x14;
        text->CharSpacing = 1;
        text->TextFlags = TextFlags.Edge | TextFlags.MultiLine;
        var root = addon->RootNode;
        node->ParentNode = root;
        var sibling = root->ChildNode;
        if (sibling == null)
            root->ChildNode = node;
        else
        {
            while (sibling->PrevSiblingNode != null)
                sibling = sibling->PrevSiblingNode;
            node->NextSiblingNode = sibling;
            sibling->PrevSiblingNode = node;
        }
        addon->UldManager.UpdateDrawNodeList();
        return text;
    }

    internal void Remove(AtkUnitBase* addon)
    {
        if (addon == null)
            return;
        if (activeHost == (nint)addon) ClearProgress();
        var node = FindNode(addon);
        if (node == null || node->ParentNode == null || node->ParentNode != addon->RootNode)
            return;
        if (node->ParentNode->ChildNode == node)
            node->ParentNode->ChildNode = node->PrevSiblingNode;
        if (node->NextSiblingNode != null)
            node->NextSiblingNode->PrevSiblingNode = node->PrevSiblingNode;
        if (node->PrevSiblingNode != null)
            node->PrevSiblingNode->NextSiblingNode = node->NextSiblingNode;
        node->PrevSiblingNode = node->NextSiblingNode = node->ParentNode = null;
        addon->UldManager.UpdateDrawNodeList();
        node->Destroy(false);
        IMemorySpace.Free(node, (ulong)sizeof(AtkTextNode));
        lastText = null;
    }
}
