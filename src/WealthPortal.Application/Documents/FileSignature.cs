namespace WealthPortal.Application.Documents;

/// <summary>
/// Decides a file's type from its first bytes. The file name and the browser's
/// Content-Type header are both chosen by the sender and cannot be trusted.
/// </summary>
public static class FileSignature
{
    private static readonly (byte[] Magic, string ContentType, string[] Extensions)[] Known =
    [
        ([0x25, 0x50, 0x44, 0x46, 0x2D], "application/pdf", [".pdf"]),                        // %PDF-
        ([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], "image/png", [".png"]),
        ([0xFF, 0xD8, 0xFF], "image/jpeg", [".jpg", ".jpeg"]),
    ];

    /// <summary>Returns the real content type, or null if it is not allowed or disagrees with the extension.</summary>
    public static string? Detect(ReadOnlySpan<byte> header, string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        foreach (var (magic, contentType, extensions) in Known)
        {
            if (header.StartsWith(magic) && extensions.Contains(extension))
                return contentType;
        }
        return null;
    }
}
