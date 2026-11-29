using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ShoppingList.Api.Logic;

/// <summary>
/// Weekly store flyers published as a "Blätterkatalog" ePaper, e.g.
/// https://epaper.coop.ch/index.php?catalog=AM_AKMA_W48_2026_FR_SR--SHORTTERM.
/// The publisher offers the whole flyer as a PDF download (catalogs/&lt;catalog&gt;/pdf/complete.pdf);
/// that PDF is what we read. Catalog names carry the week ("_W48_2026_"), so next week's flyer is found
/// from the same address without anyone pasting a new link.
/// </summary>
public static partial class Epaper
{
    public sealed record Catalog(Uri Site, string Name)
    {
        public Uri Pdf => new(Site, $"catalogs/{Uri.EscapeDataString(Name)}/pdf/complete.pdf");
        /// <summary>Small file the viewer loads first: tells whether this week's flyer is published yet.</summary>
        public Uri Description => new(Site, $"catalogs/{Uri.EscapeDataString(Name)}/xml/catalog.xml");
    }

    /// <summary>An ePaper viewer address: <c>…/index.php?catalog=&lt;name&gt;</c>.</summary>
    public static bool TryParse(Uri url, out Catalog catalog)
    {
        catalog = null!;
        if (!url.AbsolutePath.EndsWith("/index.php", StringComparison.OrdinalIgnoreCase) && url.AbsolutePath != "/") return false;
        var name = System.Web.HttpUtility.ParseQueryString(url.Query)["catalog"];
        if (string.IsNullOrWhiteSpace(name) || !CatalogName().IsMatch(name)) return false;
        var path = url.AbsolutePath[..(url.AbsolutePath.LastIndexOf('/') + 1)];
        catalog = new Catalog(new Uri($"{url.Scheme}://{url.Authority}{path}"), name);
        return true;
    }

    /// <summary>
    /// The catalogs to try, newest first: this week's, then last week's (this week's may not be out yet),
    /// then the one given. A name without a week is only tried as is.
    /// </summary>
    public static List<Catalog> Candidates(Catalog given, DateOnly today)
    {
        var result = new List<Catalog>();
        var m = WeekPattern().Match(given.Name);
        if (m.Success)
        {
            foreach (var day in new[] { today, today.AddDays(-7) })
            {
                var date = day.ToDateTime(TimeOnly.MinValue);
                var name = $"{m.Groups["prefix"].Value}{ISOWeek.GetWeekOfYear(date):00}_{ISOWeek.GetYear(date)}{m.Groups["suffix"].Value}";
                result.Add(given with { Name = name });
            }
        }
        if (!result.Any(c => c.Name == given.Name)) result.Add(given);
        return result;
    }

    /// <summary>
    /// Text of a PDF, page by page in reading order, for the AI model. Content order keeps each product
    /// with its size, discount and price; a geometric word sort mixes the columns of a flyer.
    /// </summary>
    public static string PdfText(byte[] pdf, int maxChars = 60_000)
    {
        using var doc = PdfDocument.Open(pdf);
        var sb = new StringBuilder();
        foreach (var page in doc.GetPages())
        {
            var words = Spaces().Replace(ContentOrderTextExtractor.GetText(page), " ").Trim();
            if (words.Length == 0) continue;
            sb.Append("--- page ").Append(page.Number.ToString(CultureInfo.InvariantCulture)).AppendLine(" ---").AppendLine(words);
            if (sb.Length >= maxChars) break;
        }
        return sb.Length <= maxChars ? sb.ToString() : sb.ToString(0, maxChars);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^[A-Za-z0-9_.\-]{1,120}$")]
    private static partial Regex CatalogName();

    [GeneratedRegex(@"^(?<prefix>.*_W)\d{1,2}_\d{4}(?<suffix>(?:[_\-].*)?)$")]
    private static partial Regex WeekPattern();
}
