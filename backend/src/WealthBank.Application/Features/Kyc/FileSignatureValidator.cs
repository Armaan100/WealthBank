namespace WealthBank.Application.Features.Kyc;

/// <summary>
/// FILE-01: "Type is checked on file signature (magic bytes), not just the
/// extension" - a renamed .exe claiming to be a .pdf must still be rejected.
/// Pure byte-sniffing, no I/O, so it needs no seam/interface of its own.
/// </summary>
public static class FileSignatureValidator
{
    public const long MaxSizeBytes = 5 * 1024 * 1024; // FILE-01: 5 MB

    public static bool IsAllowedFileType(byte[] header)
    {
        return IsPdf(header) || IsJpg(header) || IsPng(header);
    }

    private static bool IsPdf(byte[] header) =>
        header.Length >= 4 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46; // "%PDF"

    private static bool IsJpg(byte[] header) =>
        header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;

    private static bool IsPng(byte[] header) =>
        header.Length >= 8
        && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
        && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A;
}
