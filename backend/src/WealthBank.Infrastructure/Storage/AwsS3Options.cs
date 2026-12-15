namespace WealthBank.Infrastructure.Storage;

/// <summary>
/// FILE-02. ServiceUrl/ForcePathStyle/AccessKey/SecretKey are only ever set
/// locally (pointing at LocalStack) - in AWS they're left blank and the SDK
/// falls back to the real S3 endpoint and the instance's IAM role, exactly
/// the "only the connection string changes" pattern already used for
/// Postgres and SMTP in this app.
/// </summary>
public sealed class AwsS3Options
{
    public const string SectionName = "Aws:S3";

    public string BucketName { get; set; } = string.Empty;

    public string Region { get; set; } = "ap-south-1";

    public string? ServiceUrl { get; set; }

    public bool ForcePathStyle { get; set; }

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }
}
