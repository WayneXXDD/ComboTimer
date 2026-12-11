namespace WayneComboTimer;

internal readonly record struct RequestSlot(uint RequiredItem, uint StagedItem, uint StagedQuantity);
internal readonly record struct RequestOption(uint BaseId, uint EncodedId, uint Quantity, bool HighQuality);

internal static class ItemSubmissionRules
{
    internal const int MaxSlots = 5;
    internal const int MaxOptions = 140;

    // The native button validates any higher quantity, collectability, and materia requirements.
    internal static int NextUnfilled(ReadOnlySpan<RequestSlot> slots)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            if (slot.RequiredItem == 0 || slot.RequiredItem != slot.StagedItem || slot.StagedQuantity == 0)
                return i;
        }
        return -1;
    }

    internal static uint ChooseItem(ReadOnlySpan<RequestOption> options, uint requiredId, bool wantsHq, bool allowHq)
    {
        uint highQuality = 0;
        foreach (var item in options)
        {
            if (item.BaseId != requiredId || item.EncodedId == 0 || item.Quantity == 0) continue;
            if (!item.HighQuality)
            {
                if (!wantsHq) return item.EncodedId;
            }
            else if (allowHq && highQuality == 0)
                highQuality = item.EncodedId;
        }
        return highQuality;
    }

    internal static bool CanConfirmHq(bool allowHq, bool ownsRecentAction, bool knownPrompt) =>
        allowHq && ownsRecentAction && knownPrompt;
}
