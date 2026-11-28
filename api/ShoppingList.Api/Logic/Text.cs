using System.Globalization;
using System.Text;

namespace ShoppingList.Api.Logic;

public static class Text
{
    /// <summary>Lower-case, accent-free, single-spaced form used to compare product names ("Pâtes " == "pates").</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var decomposed = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;
        foreach (var c in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            var ch = c switch { '’' or '\'' or '`' => '\'', _ => c };
            if (char.IsWhiteSpace(ch) || ch == '-' || ch == '_')
            {
                if (!lastWasSpace && sb.Length > 0) sb.Append(' ');
                lastWasSpace = true;
                continue;
            }
            sb.Append(ch);
            lastWasSpace = false;
        }
        return sb.ToString().TrimEnd().Normalize(NormalizationForm.FormC);
    }

    public static string NewId() => Guid.NewGuid().ToString("n")[..12];
}
