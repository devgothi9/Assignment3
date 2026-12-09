namespace A1_EventSignup.Services;

public class LocalBannerStorage(IWebHostEnvironment environment, IConfiguration configuration,
    ILogger<LocalBannerStorage> logger) : IBannerStorage
{
    public const string RequestPath = "/uploads/banners";
    public bool IsConfigured => true;

    public static string GetDirectory(IWebHostEnvironment environment, IConfiguration configuration)
    {
        var relative = configuration["BannerStorage:LocalDirectory"] ?? "App_Data/event-banners";
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(environment.ContentRootPath));
        var directory = Path.GetFullPath(Path.Combine(root, relative));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        if (Path.IsPathRooted(relative) || directory == root || !directory.StartsWith(prefix, comparison))
            throw new InvalidOperationException("BannerStorage:LocalDirectory must be a subdirectory inside the application.");
        return directory;
    }

    public async Task<string> UploadAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        await BannerFileValidator.ValidateAsync(file, cancellationToken);
        var directory = GetDirectory(environment, configuration);
        // The original filename never becomes a path. Only its validated extension is retained.
        var name = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
        var path = Path.Combine(directory, name);
        var created = false;
        try
        {
            Directory.CreateDirectory(directory);
            await using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 81920, FileOptions.Asynchronous))
            {
                created = true;
                await using var source = file.OpenReadStream();
                await source.CopyToAsync(target, cancellationToken);
            }
            return $"{RequestPath}/{name}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // Delete only the incomplete file that this request created.
            if (created)
            {
                try { File.Delete(path); }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning("An incomplete local banner could not be removed.");
                }
            }
            if (ex is OperationCanceledException) throw;
            logger.LogWarning("Local banner upload failed ({FailureType}).", ex.GetType().Name);
            throw new BannerUploadException("The banner could not be saved locally. Check that the application can write to its uploads directory, then try again.");
        }
    }
}
