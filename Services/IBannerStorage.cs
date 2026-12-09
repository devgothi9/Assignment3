namespace A1_EventSignup.Services;
public interface IBannerStorage
{
    bool IsConfigured { get; }
    Task<string> UploadAsync(IFormFile file, CancellationToken cancellationToken = default);
}
public class BannerUploadException(string message) : Exception(message);
