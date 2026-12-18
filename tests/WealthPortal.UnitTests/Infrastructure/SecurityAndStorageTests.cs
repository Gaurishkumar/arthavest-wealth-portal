using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using Microsoft.Extensions.Options;
using NSubstitute;
using WealthPortal.Application.Documents;
using WealthPortal.Infrastructure.Email;
using WealthPortal.Infrastructure.Security;
using WealthPortal.Infrastructure.Storage;

namespace WealthPortal.UnitTests.Infrastructure;

public class SecurityAndStorageTests
{
    private static FieldProtector Protector() => new(Options.Create(new FieldProtectionOptions
    {
        EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        HashKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
    }));

    [Fact]
    public void Encryption_round_trips_and_is_randomised()
    {
        var p = Protector();
        var a = p.Encrypt("ABCDE1234F");
        var b = p.Encrypt("ABCDE1234F");
        Assert.NotEqual(a, b);
        Assert.DoesNotContain("ABCDE", a);
        Assert.Equal("ABCDE1234F", p.Decrypt(a));
    }

    [Fact]
    public void Tampering_is_detected()
    {
        var p = Protector();
        var bytes = Convert.FromBase64String(p.Encrypt("ABCDE1234F")[3..]);
        bytes[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => p.Decrypt("v1:" + Convert.ToBase64String(bytes)));
    }

    [Fact]
    public void Another_key_cannot_decrypt_and_hash_depends_on_the_key()
    {
        var p = Protector();
        var q = Protector();
        Assert.ThrowsAny<CryptographicException>(() => q.Decrypt(p.Encrypt("x")));
        Assert.Equal(p.Hash("x"), p.Hash("x"));
        Assert.NotEqual(p.Hash("x"), q.Hash("x"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("c2hvcnQ=")]
    public void Weak_keys_stop_startup(string key) => Assert.Throws<InvalidOperationException>(() =>
        new FieldProtector(Options.Create(new FieldProtectionOptions { EncryptionKey = key, HashKey = key })));

    [Theory]
    [InlineData("a.pdf", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 }, "application/pdf")]
    [InlineData("a.PNG", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png")]
    [InlineData("a.jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData("a.pdf", new byte[] { 0x4D, 0x5A, 0x90 }, null)]                // an .exe renamed to .pdf
    [InlineData("a.html", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }, null)]   // PDF bytes, wrong extension
    [InlineData("a.png", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }, null)]
    [InlineData("a.pdf", new byte[0], null)]
    public void File_type_comes_from_content(string name, byte[] header, string? expected) =>
        Assert.Equal(expected, FileSignature.Detect(header, name));

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("a/../../outside.txt")]
    [InlineData("C:\\Windows\\x.txt")]
    public async Task Local_storage_refuses_to_leave_its_folder(string key)
    {
        var storage = new LocalDocumentStorage(Options.Create(new StorageOptions { LocalRoot = Path.Combine(Path.GetTempPath(), "wp-" + Guid.NewGuid()) }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.OpenReadAsync(key, CancellationToken.None));
    }

    [Theory]
    [InlineData(null, "AES256")]
    [InlineData("key-1", "aws:kms")]
    public async Task S3_upload_always_asks_for_encryption(string? kms, string expected)
    {
        var s3 = Substitute.For<IAmazonS3>();
        var storage = new S3DocumentStorage(s3, Options.Create(new StorageOptions { BucketName = "b", KmsKeyId = kms }));
        await storage.SaveAsync("k", new MemoryStream([1]), "image/png", CancellationToken.None);
        await s3.Received(1).PutObjectAsync(
            Arg.Is<PutObjectRequest>(r => r.BucketName == "b" && r.Key == "k" && r.ServerSideEncryptionMethod.Value == expected),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ses_sends_to_one_recipient()
    {
        var ses = Substitute.For<IAmazonSimpleEmailServiceV2>();
        await new SesEmailSender(ses, Options.Create(new EmailOptions { FromAddress = "from@x.test" }))
            .SendAsync("to@x.test", "S", "B", CancellationToken.None);
        await ses.Received(1).SendEmailAsync(
            Arg.Is<SendEmailRequest>(r => r.FromEmailAddress == "from@x.test" && r.Destination.ToAddresses.Single() == "to@x.test"),
            Arg.Any<CancellationToken>());
    }
}
