using System;
using SmartCertify.Application.Interfaces;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;


namespace SmartCertify.Application.Services;

public class PdfPigTextExtractor : IPdfTextExtractor
{
    public IReadOnlyList<PdfPageText> ExtractPages(Stream pdfStream)
    {
    using var document=PdfDocument.Open(pdfStream);
    var pages=new List<PdfPageText>();
    foreach(var page in document.GetPages())
        {
            // get the text from the page
            // ContentOrderTextExtractor keeps reading order and spaces between words better than page.Text

          var text  = ContentOrderTextExtractor.GetText(page);
          pages.Add(new PdfPageText(page.Number,text));

        }

      return pages;
    }
}
