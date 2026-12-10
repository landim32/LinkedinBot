using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace LinkedinBot.Tests.Helpers;

/// <summary>Builds real PDFs with PdfPig for the resume tests.</summary>
public static class TestPdf
{
    /// <summary>A PDF with one page per line of <paramref name="pages"/>.</summary>
    public static byte[] WithText(params string[] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var text in pages)
        {
            var page = builder.AddPage(PageSize.A4);
            page.AddText(text, 12, new UglyToad.PdfPig.Core.PdfPoint(50, 700), font);
        }
        return builder.Build();
    }

    /// <summary>A PDF whose pages have no text layer (like a scanned resume).</summary>
    public static byte[] WithoutText()
    {
        var builder = new PdfDocumentBuilder();
        builder.AddPage(PageSize.A4);
        return builder.Build();
    }
}
