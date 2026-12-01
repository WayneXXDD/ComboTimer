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

    internal void Draw(AtkUnitBase* addon, Configuration config, float? seconds, bool showIdle, bool viper = false, uint actor = 0, ReadOnlySpan<ComboHint> hints = default)
    {
        if (addon == null || addon->RootNode == null)
            return;

        if (activeHost != (nint)addon) { lastText = null; progress.Reset(); }
        activeHost = (nint)addon;
        secondsRemaining = seconds;
        hintCount = config.NextCombo.Enabled && seconds is > 0 ? Math.Min(hints.Length, nextHints.Length) : 0;
        hints[..hintCount].CopyTo(nextHints);
        progressFraction = progress.Fraction(seconds, viper, actor);
        var text = (AtkTextNode*)FindNode(addon);
        if (seconds == null && !showIdle)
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
        var position = config.NextCombo.Enabled ? ComboHintLayout.Calculate(original, config.NextCombo, hintCount).Timer : original;
        node.SetPositionFloat(position.X, position.Y);
        var fontSize = (byte)Math.Clamp(config.FontSize, 6, 255);
        if (lastFontSize != fontSize) { lastText = null; lastFontSize = fontSize; }
        text->FontSize = text->LineSpacing = fontSize;
        // Keep the native text box tall enough for its configured font, so its centered alignment
        // cannot pull a large countdown back into the skill icon above it.
        ushort height = config.NextCombo.Enabled ? (ushort)(fontSize * (config.NoComboText ? 1 : 2)) : (ushort)14;
        if (node.Height != height) node.SetHeight(height);
        var c = Vector4.Clamp(DisplayRules.ComboColor(config.Color, config.ComboVisual, seconds), Vector4.Zero, Vector4.One) * 255f;
        var e = Vector4.Clamp(config.EdgeColor, Vector4.Zero, Vector4.One) * 255f;
        text->TextColor.R = (byte)c.X; text->TextColor.G = (byte)c.Y;
        text->TextColor.B = (byte)c.Z; text->TextColor.A = (byte)c.W;
        text->EdgeColor.R = (byte)e.X; text->EdgeColor.G = (byte)e.Y;
        text->EdgeColor.B = (byte)e.Z; text->EdgeColor.A = (byte)e.W;
        var places = Math.Clamp(config.DecimalPlaces, 0, 4);
        var format = (config.LeadingZero ? "00" : "0") + (places > 0 ? "." + new string('0', places) : "");
        var display = (seconds ?? 0f).ToString(format);
        if (!config.NoComboText)
            display = "Combo\n" + display;
        if (display != lastText)
        {
            text->SetText(display);
            lastText = display;
        }
    }


    internal void ClearProgress()
    {
        activeHost = 0; secondsRemaining = null; progressFraction = 0; progress.Reset(); lastText = null; hintCount = 0;
    }

    internal void DrawNext(AtkUnitBase* addon, Configuration config, bool enabled)
    {
        if (!enabled || !config.NextCombo.Enabled || hintCount == 0 || secondsRemaining is not > 0 ||
            addon == null || !addon->IsVisible || addon->RootNode == null ||
            !addon->RootNode->IsVisible() || (nint)addon != activeHost) return;
        var node = FindNode(addon);
        if (node == null || !node->IsVisible()) return;
        var geometry = ComboHintLayout.Calculate(Vector2.Zero, config.NextCombo, hintCount);
        var scale = Math.Clamp(addon->Scale, .1f, 5);
        var timer = new Vector2(node->ScreenX, node->ScreenY) + ImGui.GetMainViewport().Pos;
        var size = new Vector2(geometry.Size) * scale;
        var draw = ImGui.GetBackgroundDrawList();
        for (int i = 0; i < hintCount; i++)
        {
            var texture = textures.GetFromGameIcon(new GameIconLookup(nextHints[i].Icon)).GetWrapOrDefault();
            if (texture == null) continue;
            var top = timer + (geometry.Icon(i, hintCount) - geometry.Timer) * scale;
            draw.AddImage(texture.Handle, top, top + size);
        }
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
