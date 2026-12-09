namespace A1_EventSignup.Services;

// Both storage providers apply the same size, extension, and content-signature checks.
public static class BannerFileValidator
{
    public const long MaxBytes = 5 * 1024 * 1024;

    public static async Task<string> ValidateAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        if (file.Length <= 0 || file.Length > MaxBytes)
            throw new BannerUploadException("Choose an image larger than 0 bytes and no larger than 5 MB.");
        await using var stream = file.OpenReadStream();
        var header = new byte[12];
        var count = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (count >= 8 && extension == ".png" && header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return "image/png";
        if (count >= 3 && (extension == ".jpg" || extension == ".jpeg") && header[0] == 255 && header[1] == 216 && header[2] == 255)
            return "image/jpeg";
        if (count >= 12 && extension == ".webp" && System.Text.Encoding.ASCII.GetString(header, 0, 4) == "RIFF" && System.Text.Encoding.ASCII.GetString(header, 8, 4) == "WEBP")
            return "image/webp";
        throw new BannerUploadException("Choose a PNG, JPEG, or WebP image whose contents match its file extension.");
    }
}
