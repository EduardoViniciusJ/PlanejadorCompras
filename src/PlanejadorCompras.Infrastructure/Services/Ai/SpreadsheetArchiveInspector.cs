using System.IO.Compression;

namespace PlanejadorCompras.Infrastructure.Services.Ai;

/// <summary>
/// Checks an uploaded .xlsx (a ZIP archive) before it is opened as a workbook. A workbook
/// library expands every part in memory, so a small file that decompresses to gigabytes
/// (a "zip bomb") would exhaust the server's memory before any row limit applies.
/// The limits are far above any real quotation spreadsheet.
/// </summary>
public static class SpreadsheetArchiveInspector
{
    /// <summary>Most entries a workbook may have (sheets, styles, relationships, media).</summary>
    public const int MaxEntries = 1_000;

    /// <summary>Most bytes all entries may expand to, together.</summary>
    public const long MaxUncompressedBytes = 20L * 1024 * 1024;

    /// <summary>Highest expansion ratio accepted for an entry larger than <see cref="RatioCheckMinimumBytes"/>.</summary>
    public const int MaxCompressionRatio = 100;

    /// <summary>Small entries are exempt from the ratio check: a short XML part compresses very well.</summary>
    public const long RatioCheckMinimumBytes = 1024 * 1024;

    private const int BufferSize = 81_920;

    /// <summary>
    /// True when the archive stays within every limit. The declared sizes are checked first and
    /// then every entry is actually decompressed, with a running total, because the sizes in the
    /// ZIP headers are written by whoever made the file and can lie.
    /// </summary>
    public static bool IsWithinLimits(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);

        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

            if (archive.Entries.Count > MaxEntries)
            {
                return false;
            }

            long declaredTotal = 0;
            foreach (var entry in archive.Entries)
            {
                declaredTotal += entry.Length;
                if (entry.Length < 0 || declaredTotal > MaxUncompressedBytes || HasExcessiveRatio(entry.Length, entry.CompressedLength))
                {
                    return false;
                }
            }

            return ActualSizeIsWithinLimits(archive);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException)
        {
            // Not a ZIP, damaged, or using an unsupported compression method.
            return false;
        }
    }

    private static bool ActualSizeIsWithinLimits(ZipArchive archive)
    {
        var buffer = new byte[BufferSize];
        long actualTotal = 0;

        foreach (var entry in archive.Entries)
        {
            long entryBytes = 0;
            using var entryStream = entry.Open();

            int read;
            while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                entryBytes += read;
                actualTotal += read;

                if (actualTotal > MaxUncompressedBytes || HasExcessiveRatio(entryBytes, entry.CompressedLength))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool HasExcessiveRatio(long uncompressedBytes, long compressedBytes) =>
        uncompressedBytes > RatioCheckMinimumBytes
        && uncompressedBytes > (long)MaxCompressionRatio * Math.Max(compressedBytes, 1);
}
