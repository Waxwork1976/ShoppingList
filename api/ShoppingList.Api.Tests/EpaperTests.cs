using ShoppingList.Api.Logic;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace ShoppingList.Api.Tests;

public class EpaperTests
{
    private const string Url = "https://epaper.coop.ch/index.php?catalog=AM_AKMA_W48_2026_FR_SR--SHORTTERM";

    [Fact]
    public void An_epaper_address_points_to_its_flyer_pdf()
    {
        Assert.True(Epaper.TryParse(new Uri(Url), out var c));
        Assert.Equal("AM_AKMA_W48_2026_FR_SR--SHORTTERM", c.Name);
        Assert.Equal("https://epaper.coop.ch/catalogs/AM_AKMA_W48_2026_FR_SR--SHORTTERM/pdf/complete.pdf", c.Pdf.ToString());
        Assert.Equal("https://epaper.coop.ch/catalogs/AM_AKMA_W48_2026_FR_SR--SHORTTERM/xml/catalog.xml", c.Description.ToString());
    }

    [Theory]
    [InlineData("https://www.coop.ch/fr/actions/les-actions-du-moment/c/m_1011")]
    [InlineData("https://epaper.coop.ch/index.php")]
    [InlineData("https://epaper.coop.ch/index.php?catalog=../../etc/passwd")]
    public void Other_addresses_are_not_epapers(string url) => Assert.False(Epaper.TryParse(new Uri(url), out _));

    [Fact]
    public void This_weeks_flyer_is_tried_first_then_last_weeks()
    {
        Epaper.TryParse(new Uri(Url), out var c);
        // Monday 7 December 2026 is in ISO week 50.
        var names = Epaper.Candidates(c, new DateOnly(2026, 12, 7)).Select(x => x.Name).ToList();
        Assert.Equal(["AM_AKMA_W50_2026_FR_SR--SHORTTERM", "AM_AKMA_W49_2026_FR_SR--SHORTTERM", "AM_AKMA_W48_2026_FR_SR--SHORTTERM"], names);
    }

    [Fact]
    public void Weeks_roll_over_the_new_year()
    {
        Epaper.TryParse(new Uri(Url), out var c);
        // Monday 4 January 2027 is week 1 of 2027; a week earlier is week 53 of 2026.
        var names = Epaper.Candidates(c, new DateOnly(2027, 1, 4)).Select(x => x.Name).Take(2).ToList();
        Assert.Equal(["AM_AKMA_W01_2027_FR_SR--SHORTTERM", "AM_AKMA_W53_2026_FR_SR--SHORTTERM"], names);
    }

    [Fact]
    public void A_name_without_a_week_is_tried_as_is()
    {
        Assert.True(Epaper.TryParse(new Uri("https://epaper.example.ch/index.php?catalog=Noel_special"), out var c));
        Assert.Equal(["Noel_special"], Epaper.Candidates(c, new DateOnly(2026, 12, 7)).Select(x => x.Name));
    }

    [Fact]
    public void Pdf_text_is_read_page_by_page()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4).AddText("Oranges blondes 20% 3.60 au lieu de 4.50", 12, new UglyToad.PdfPig.Core.PdfPoint(50, 700), font);
        builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4).AddText("Clementines bio 4.75", 12, new UglyToad.PdfPig.Core.PdfPoint(50, 700), font);

        var text = Epaper.PdfText(builder.Build());

        Assert.Contains("--- page 1 ---", text);
        Assert.Contains("Oranges blondes 20% 3.60 au lieu de 4.50", text);
        Assert.Contains("--- page 2 ---", text);
        Assert.Contains("Clementines bio 4.75", text);
    }
}
