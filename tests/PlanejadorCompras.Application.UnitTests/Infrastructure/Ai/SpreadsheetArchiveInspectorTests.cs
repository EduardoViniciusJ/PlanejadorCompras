using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using PlanejadorCompras.Infrastructure.Services.Ai;

namespace PlanejadorCompras.Application.UnitTests.Infrastructure.Ai;

/// <summary>Audit A-N1: an .xlsx is a ZIP and must be checked before a workbook library expands it.</summary>
public sealed class SpreadsheetArchiveInspectorTests
{
    private const string SheetPart = "xl/worksheets/sheet1.xml";

    [Fact]
    public void AiDocumentReader_RejectsWorkbookThatExpandsFarBeyondItsUploadSize()
    {
        var workbook = CreateWorkbook();
        // Whitespace after the root element is valid XML, so the workbook stays readable;
        // it only grows from a few KB to 30 MB once decompressed.
        var bomb = ReplaceEntry(workbook, SheetPart, original => original + new string(' ', 30 * 1024 * 1024));
        Assert.True(bomb.Length < 1024 * 1024, "The crafted file must be small enough to pass the upload limit.");

        var read = new AiDocumentReader().TryReadSpreadsheetText(bomb, 10_000, out var text);

        Assert.False(read);
        Assert.Empty(text);
    }

    [Fact]
    public void AiDocumentReader_StillReadsARegularWorkbook()
    {
        Assert.True(SpreadsheetArchiveInspector.IsWithinLimits(CreateWorkbook()));
        Assert.True(new AiDocumentReader().TryReadSpreadsheetText(CreateWorkbook(), 10_000, out var text));
        Assert.Contains("Arroz", text);
    }

    [Fact]
    public void IsWithinLimits_RejectsArchiveWithTooManyEntries()
    {
        var archive = CreateZip(Enumerable.Range(0, SpreadsheetArchiveInspector.MaxEntries + 1)
            .Select(index => ($"xl/part{index}.xml", Encoding.UTF8.GetBytes("<a/>"), CompressionLevel.Optimal)));

        Assert.False(SpreadsheetArchiveInspector.IsWithinLimits(archive));
    }

    [Fact]
    public void IsWithinLimits_RejectsEntryWithExcessiveCompressionRatio()
    {
        // 5 MB of zeros: well under the total limit, but it compresses about 1000:1.
        var archive = CreateZip([("xl/sharedStrings.xml", new byte[5 * 1024 * 1024], CompressionLevel.Optimal)]);

        Assert.False(SpreadsheetArchiveInspector.IsWithinLimits(archive));
    }

    [Fact]
    public void IsWithinLimits_RejectsArchiveThatExpandsPastTheTotalLimit()
    {
        // Stored without compression (ratio 1:1): only the total size can catch it.
        var noise = new byte[SpreadsheetArchiveInspector.MaxUncompressedBytes + 1];
        new Random(42).NextBytes(noise);
        var archive = CreateZip([("xl/media/image1.bin", noise, CompressionLevel.NoCompression)]);

        Assert.False(SpreadsheetArchiveInspector.IsWithinLimits(archive));
    }

    [Fact]
    public void IsWithinLimits_RejectsContentThatIsNotAZip()
    {
        Assert.False(SpreadsheetArchiveInspector.IsWithinLimits([0x50, 0x4B, 0x03, 0x04, 0, 1, 2, 3]));
    }

    private static byte[] CreateWorkbook()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Cotação");
        sheet.Cell(1, 1).Value = "Arroz T1 5kg";
        sheet.Cell(1, 2).Value = 24.9;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static byte[] CreateZip(IEnumerable<(string Name, byte[] Content, CompressionLevel Level)> entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content, level) in entries)
            {
                using var entryStream = archive.CreateEntry(name, level).Open();
                entryStream.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static byte[] ReplaceEntry(byte[] zip, string entryName, Func<string, string> transform)
    {
        using var stream = new MemoryStream();
        stream.Write(zip);

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = archive.GetEntry(entryName)
                ?? throw new InvalidOperationException($"Entry '{entryName}' not found.");
            string original;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                original = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(
                archive.CreateEntry(entryName, CompressionLevel.Optimal).Open(),
                new UTF8Encoding(false));
            writer.Write(transform(original));
        }

        return stream.ToArray();
    }
}
