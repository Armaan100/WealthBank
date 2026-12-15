using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.Storage;

/// <summary>FILE-02/FILE-03. Same AmazonS3Client either talks to LocalStack (dev) or real S3 (AWS) - see AwsS3Options.</summary>
public sealed class S3FileStorage(IAmazonS3 s3Client, IOptions<AwsS3Options> options) : IFileStorage
{
    private string BucketName => options.Value.BucketName;

    public async Task UploadAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        await s3Client.PutObjectAsync(
            new PutObjectRequest
            {
                BucketName = BucketName,
                Key = key,
                InputStream = content,
                ContentType = contentType,
                // FILE-02: encryption at rest. SSE-S3 (AES256) - no extra
                // KMS key to manage, which is the right default for this
                // app's threat model (private bucket + IAM, not multi-tenant
                // key separation).
                ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256,
            },
            cancellationToken);
    }

    // GetPreSignedURLAsync has no CancellationToken overload - it's a pure
    // local signature computation (HMAC over the request), no network call,
    // so there's nothing to cancel.
    public Task<string> GetPresignedDownloadUrlAsync(string key, TimeSpan expiry, CancellationToken cancellationToken) =>
        s3Client.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
            BucketName = BucketName,
            Key = key,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.Add(expiry),
            // The request's own Protocol defaults to HTTPS regardless of
            // the client's UseHttp setting - LocalStack only serves plain
            // HTTP, so without this every presigned URL would point at a
            // scheme nothing is listening on.
            Protocol = options.Value.ServiceUrl is not null ? Protocol.HTTP : Protocol.HTTPS,
        });

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        await s3Client.DeleteObjectAsync(BucketName, key, cancellationToken);
    }
}
