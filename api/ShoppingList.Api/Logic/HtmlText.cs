using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ShoppingList.Api.Logic;

/// <summary>Turns a store web page into compact text for the model: visible text plus JSON-LD product data.</summary>
public static partial class HtmlText
{
    [GeneratedRegex(@"<script[^>]*type\s*=\s*[""']application/ld\+json[""'][^>]*>(.*?)</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex JsonLd();

    [GeneratedRegex(@"<(script|style|noscript|svg|template|iframe|head)\b[^>]*>.*?</\1\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Invisible();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"</?(p|div|li|tr|br|h[1-6]|section|article|ul|ol|table|header|footer|figure|figcaption|a)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTags();

    [GeneratedRegex(@"<img\b[^>]*\balt\s*=\s*[""']([^""']*)[""'][^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ImgAlt();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyTag();

    [GeneratedRegex(@"[ \t\f\v ]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s*\n\s*(\n\s*)+")]
    private static partial Regex BlankLines();

    public static string Extract(string html, int maxChars = 60_000)
    {
        if (string.IsNullOrEmpty(html)) return "";

        var jsonLd = new StringBuilder();
        foreach (Match m in JsonLd().Matches(html))
        {
            var block = m.Groups[1].Value.Trim();
            if (block.Contains("Offer", StringComparison.OrdinalIgnoreCase) || block.Contains("Product", StringComparison.OrdinalIgnoreCase))
                jsonLd.AppendLine(block);
        }

        var text = Comments().Replace(html, " ");
        text = Invisible().Replace(text, " ");
        text = ImgAlt().Replace(text, " $1 ");
        text = BlockTags().Replace(text, "\n");
        text = AnyTag().Replace(text, " ");
        text = WebUtility.HtmlDecode(text);
        text = Spaces().Replace(text, " ");
        text = BlankLines().Replace(text, "\n").Trim();

        var result = new StringBuilder();
        if (jsonLd.Length > 0)
        {
            result.AppendLine("## Structured data (JSON-LD)");
            result.AppendLine(Truncate(jsonLd.ToString(), maxChars / 2));
            result.AppendLine("## Page text");
        }
        result.Append(text);
        return Truncate(result.ToString(), maxChars);
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
