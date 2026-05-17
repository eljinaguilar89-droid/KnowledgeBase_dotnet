using System;
using System.IO;
using System.Threading.Tasks;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace KnowledgeBaseApi.Services;

public class S3Storage
{
    private readonly IAmazonS3 _client;
    private readonly string _bucket;
    private readonly string? _prefix;
    private readonly string? _region;

    public S3Storage(string bucket, string? region = null, string? prefix = null, string? accessKey = null, string? secretKey = null)
    {
        _bucket = bucket;
        _prefix = prefix;
        _region = region;

        var config = new AmazonS3Config();
        if (!string.IsNullOrEmpty(region))
        {
            try
            {
                config.RegionEndpoint = RegionEndpoint.GetBySystemName(region);
            }
            catch
            {
                // ignore and use default
            }
        }

        if (!string.IsNullOrEmpty(accessKey) && !string.IsNullOrEmpty(secretKey))
        {
            var creds = new BasicAWSCredentials(accessKey, secretKey);
            _client = new AmazonS3Client(creds, config);
        }
        else
        {
            _client = new AmazonS3Client(config);
        }
    }

    public async Task<string> UploadBase64Async(string base64Data, string fileName)
    {
        if (string.IsNullOrEmpty(base64Data)) throw new ArgumentException("empty data", nameof(base64Data));

        // If already a URL, return as-is
        if (base64Data.StartsWith("http://") || base64Data.StartsWith("https://")) return base64Data;

        var data = base64Data;
        var idx = data.IndexOf("base64,", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0) data = data[(idx + "base64,".Length)..];

        var bytes = Convert.FromBase64String(data);

        var key = string.IsNullOrEmpty(_prefix) ? fileName : $"{_prefix.TrimEnd('/')}/{fileName}";

        using var ms = new MemoryStream(bytes);
        var put = new PutObjectRequest
        {
            BucketName = _bucket,
            Key = key,
            InputStream = ms,
            AutoCloseStream = false,
            CannedACL = S3CannedACL.PublicRead
        };

        // set a sensible content-type based on extension
        var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
        put.ContentType = ext switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".txt" => "text/plain",
            _ => "application/octet-stream",
        };

        await _client.PutObjectAsync(put);

        // Construct public URL
        if (!string.IsNullOrEmpty(_region))
            return $"https://{_bucket}.s3.{_region}.amazonaws.com/{Uri.EscapeUriString(key)}";
        return $"https://{_bucket}.s3.amazonaws.com/{Uri.EscapeUriString(key)}";
    }
}
