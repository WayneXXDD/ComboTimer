using Lumina.Text.ReadOnly;

namespace WayneComboTimer;

internal static class OccultGate
{
    // Preserve localized punctuation around the single duty-name substitution.
    internal static string Format(ReadOnlySeString template,string duty)
    {
        if(string.IsNullOrWhiteSpace(duty)) return "";
        bool inserted=false;
        var text=new System.Text.StringBuilder();
        foreach(var part in template)
        {
            if(part.Type==Lumina.Text.ReadOnly.ReadOnlySePayloadType.Text) text.Append(part.ToString());
            else
            {
                if(inserted) return "";
                text.Append(duty);
                inserted=true;
            }
        }
        return inserted?text.ToString():"";
    }
}
