namespace WealthBank.Application.Abstractions;

/// <summary>
/// FILE-02/FILE-03. A thin seam over whatever actually holds the bytes - S3
/// in both AWS and local dev (LocalStack), never anything app-specific
/// leaking through. Callers only ever get a storage KEY back, never a URL,
/// so nothing downstream can accidentally treat storage as public.
/// </summary>
public interface IFileStorage
{
    Task UploadAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);

    /// <summary>
    /// FILE-03: short-lived (caller passes how long) signed URL. The
    /// authorization check (does this caller have any business seeing this
    /// key?) happens BEFORE this is called, never inside it - this method
    /// trusts that it's already been done.
    /// </summary>
    Task<string> GetPresignedDownloadUrlAsync(string key, TimeSpan expiry, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
