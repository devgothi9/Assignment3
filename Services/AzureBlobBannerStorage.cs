using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
namespace A1_EventSignup.Services;
public class AzureBlobBannerStorage(IConfiguration configuration, ILogger<AzureBlobBannerStorage> logger) : IBannerStorage
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(configuration["AzureStorage:ConnectionString"]);
    public async Task<string> UploadAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        var contentType = await BannerFileValidator.ValidateAsync(file, cancellationToken);
        if (!IsConfigured)
            throw new BannerUploadException("Banner uploads are unavailable. Configure AzureStorage:ConnectionString and a public blob container, then try again.");
        try
        {
            var container = new BlobContainerClient(configuration["AzureStorage:ConnectionString"],
                configuration["AzureStorage:ContainerName"] ?? "event-banners");
            await container.CreateIfNotExistsAsync(PublicAccessType.Blob, cancellationToken: cancellationToken);
            var properties = await container.GetPropertiesAsync(cancellationToken: cancellationToken);
            if (properties.Value.PublicAccess == PublicAccessType.None)
                throw new BannerUploadException("The banner container is private. Enable anonymous blob read access in Azure Storage and try again.");
            var blob = container.GetBlobClient($"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}");
            await using var stream = file.OpenReadStream();
            await blob.UploadAsync(stream, new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
            }, cancellationToken);
            return blob.Uri.AbsoluteUri;
        }
        catch (Exception ex) when (ex is RequestFailedException or FormatException or ArgumentException)
        {
            // Do not log connection strings, request URLs, or SAS tokens.
            logger.LogWarning("Banner upload failed ({FailureType}).", ex.GetType().Name);
            throw new BannerUploadException("The banner could not be uploaded. Check the Azure Storage connection, network access, and public blob permissions, then try again.");
        }
    }
}
