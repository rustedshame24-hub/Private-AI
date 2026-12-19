// Shows the text Private AI will read from a PDF, page by page, with the same PdfPig reader the API uses.
// Use it to check a PDF before uploading: an empty page usually means a scanned image (no OCR yet).
//
//   dotnet run scripts/pdf-text.cs -- "D:\Dokumen\sop.pdf"
//   dotnet run scripts/pdf-text.cs                      (no file: creates and reads a sample PDF)
//
// Run it from inside D:\Development\Private-AI so the package versions and the D: NuGet cache of the repo apply.
#:package PdfPig
// File-based apps default to Native AOT, which pulls the ILCompiler package; this tool does not need it.
#:property PublishAot=false

using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

const int PreviewCharacters = 300;

string path;
if (args.Length == 0)
{
    // Kept in the repo's git-ignored .cache folder (D:), not in %TEMP% on C:.
    var cache = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, ".cache"));
    path = Path.Combine(cache.FullName, "private-ai-sample.pdf");
    File.WriteAllBytes(path, CreateSamplePdf());
    Console.WriteLine($"No file given, created a sample: {path}");
}
else if (File.Exists(args[0]))
{
    path = args[0];
}
else
{
    Console.Error.WriteLine($"File not found: {args[0]}");
    return 1;
}

using var document = PdfDocument.Open(path);
var emptyPages = 0;
foreach (var page in document.GetPages())
{
    var text = ContentOrderTextExtractor.GetText(page);
    var empty = string.IsNullOrWhiteSpace(text);
    emptyPages += empty ? 1 : 0;
    Console.WriteLine($"--- Page {page.Number}: {text.Length} characters{(empty ? " (EMPTY: probably a scanned image)" : string.Empty)}");
    Console.WriteLine(text.Length > PreviewCharacters ? text[..PreviewCharacters] + " ..." : text);
}

Console.WriteLine($"=== {document.NumberOfPages} pages, {emptyPages} without text.");
return 0;

static byte[] CreateSamplePdf()
{
    using var builder = new PdfDocumentBuilder();
    var font = builder.AddStandard14Font(Standard14Font.Helvetica);
    var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
    page.AddText("SOP Ganti Mold", 14, new PdfPoint(50, 780), font);
    page.AddText("1. Matikan heater dan tunggu 15 menit.", 12, new PdfPoint(50, 755), font);
    builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4); // a page without text, like a scan
    return builder.Build();
}
