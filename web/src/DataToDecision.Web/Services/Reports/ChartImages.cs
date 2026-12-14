namespace DataToDecision.Web.Services.Reports;

public record ChartImage(string Title, byte[] Png);

/// <summary>Validates the chart pictures sent by the browser before they go into a PDF (RF-46).</summary>
public static class ChartImages
{
    public const int MaxCount = 4;
    public const int MaxBytes = 1024 * 1024;
    private const string Prefix = "data:image/png;base64,";
    private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly string[] Titles = { "Monthly revenue", "Revenue by category" };

    /// <returns>Null when one of the images is refused.</returns>
    public static List<ChartImage>? Parse(IReadOnlyList<string>? dataUrls)
    {
        var images = new List<ChartImage>();
        if (dataUrls is null) return images;
        if (dataUrls.Count > MaxCount) return null;

        for (var i = 0; i < dataUrls.Count; i++)
        {
            var url = dataUrls[i];
            if (string.IsNullOrEmpty(url)) continue;
            if (!url.StartsWith(Prefix, StringComparison.Ordinal) || url.Length > Prefix.Length + MaxBytes * 4 / 3 + 4) return null;

            var buffer = new byte[url.Length];
            if (!Convert.TryFromBase64String(url[Prefix.Length..], buffer, out var written)) return null;
            if (written > MaxBytes || written < 33 || !buffer.AsSpan(0, Signature.Length).SequenceEqual(Signature)) return null;

            // Dimensions from the IHDR chunk, to refuse "decompression bombs".
            var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(buffer.AsSpan(16, 4));
            var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(buffer.AsSpan(20, 4));
            if (width is <= 0 or > 6000 || height is <= 0 or > 6000) return null;

            images.Add(new ChartImage(i < Titles.Length ? Titles[i] : $"Chart {i + 1}", buffer[..written]));
        }

        return images;
    }
}
