using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;
using Microsoft.Extensions.Options;

namespace WealthBank.Infrastructure.Storage;

/// <summary>
/// Creates the bucket if it doesn't exist yet - but ONLY when ServiceUrl is
/// set (i.e. LocalStack, never real AWS S3). A real deployment's bucket is
/// provisioned by infrastructure-as-code with its own least-privilege IAM
/// policy, which deliberately does NOT grant the app's own role
/// s3:CreateBucket - the app should never be able to create a new bucket in
/// production even if it wanted to.
/// </summary>
public static class S3BucketInitializer
{
    public static async Task EnsureBucketExistsAsync(IAmazonS3 s3Client, IOptions<AwsS3Options> options)
    {
        if (string.IsNullOrEmpty(options.Value.ServiceUrl))
        {
            return;
        }

        var bucketName = options.Value.BucketName;
        var exists = await AmazonS3Util.DoesS3BucketExistV2Async(s3Client, bucketName);
        if (!exists)
        {
            // S3 (and LocalStack, which enforces this just as strictly) rejects
            // PutBucket with no region on any region-specific endpoint other
            // than us-east-1 - "unspecified location constraint is incompatible
            // for the region specific endpoint". Only ever hit on a cold
            // LocalStack with no persisted volume (e.g. fresh CI runs), since a
            // dev machine's bucket from a prior run makes DoesS3BucketExistV2Async
            // short-circuit above.
            await s3Client.PutBucketAsync(new PutBucketRequest { BucketName = bucketName, BucketRegionName = options.Value.Region });
        }
    }
}
