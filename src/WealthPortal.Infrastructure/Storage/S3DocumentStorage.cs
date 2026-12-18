using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using WealthPortal.Application.Abstractions;

namespace WealthPortal.Infrastructure.Storage;

/// <summary>
/// Production storage. Credentials come from the IAM role of the task, never from configuration.
/// The bucket must be private; files are streamed through the API so every download is authorised and audited.
/// </summary>
internal sealed class S3DocumentStorage(IAmazonS3 s3, IOptions<StorageOptions> options) : IDocumentStorage
{
    private string Bucket => options.Value.BucketName!;

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        var request = new PutObjectRequest
        {
            BucketName = Bucket,
            Key = key,
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
            ServerSideEncryptionMethod = options.Value.KmsKeyId is null
                ? ServerSideEncryptionMethod.AES256
                : ServerSideEncryptionMethod.AWSKMS,
            ServerSideEncryptionKeyManagementServiceKeyId = options.Value.KmsKeyId,
        };
        await s3.PutObjectAsync(request, ct);
    }

    public async Task<Stream> OpenReadAsync(string key, CancellationToken ct) =>
        (await s3.GetObjectAsync(Bucket, key, ct)).ResponseStream;

    public Task DeleteAsync(string key, CancellationToken ct) => s3.DeleteObjectAsync(Bucket, key, ct);
}
