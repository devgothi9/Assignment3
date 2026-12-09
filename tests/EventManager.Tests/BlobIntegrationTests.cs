using System.Net;
using System.Text.RegularExpressions;
using A1_EventSignup.Data;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using A1_EventSignup.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventManager.Tests;

public sealed class AzuriteFactAttribute : FactAttribute
{
    public AzuriteFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RUN_AZURITE_TESTS") != "1")
            Skip = "Set RUN_AZURITE_TESTS=1 and run Azurite on 127.0.0.1:10000.";
    }
}

public class BlobIntegrationTests
{
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRz8AAAAASUVORK5CYII=");

    [AzuriteFact]
    public async Task Banner_upload_persists_public_url_and_edit_replaces_or_preserves_it()
    {
        using var factory = new AppFactory { StorageProvider = "AzureBlob", StorageConnection = "UseDevelopmentStorage=true" };
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost")
        });
        await factory.SignInOrganizer(client);
        using var scope = factory.Services.CreateScope();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var container = new BlobContainerClient("UseDevelopmentStorage=true", configuration["AzureStorage:ContainerName"]);
        try
        {
            var created = await Submit(client, "/events/create", "Blob integration");
            Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
            var eventPath = created.Headers.Location!.OriginalString;
            var id = int.Parse(eventPath.Split('/').Last());
            string original;
            using (var read = factory.Services.CreateScope())
            {
                original = (await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Events.FindAsync(id))!.BannerUrl;
            }
            Assert.StartsWith("http://127.0.0.1:10000/", original);
            using var anonymous = new HttpClient();
            var downloaded = await anonymous.GetAsync(original);
            Assert.Equal(HttpStatusCode.OK, downloaded.StatusCode);
            Assert.Equal("image/png", downloaded.Content.Headers.ContentType!.MediaType);
            Assert.Equal(Png, await downloaded.Content.ReadAsByteArrayAsync());
            Assert.Contains(original, await client.GetStringAsync(eventPath));

            var edit = await Submit(client, eventPath + "/edit", "Blob retained", includeFile: false);
            Assert.Equal(HttpStatusCode.Redirect, edit.StatusCode);
            using (var read = factory.Services.CreateScope())
                Assert.Equal(original, (await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Events.FindAsync(id))!.BannerUrl);

            var replace = await Submit(client, eventPath + "/edit", "Blob replaced");
            Assert.Equal(HttpStatusCode.Redirect, replace.StatusCode);
            using (var read = factory.Services.CreateScope())
            {
                var current = (await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Events.FindAsync(id))!.BannerUrl;
                Assert.NotEqual(original, current);
                Assert.Equal(Png, await anonymous.GetByteArrayAsync(current));
                Assert.Contains(current, await client.GetStringAsync(eventPath));
            }
        }
        finally { await container.DeleteIfExistsAsync(); }
    }

    [AzuriteFact]
    public async Task Private_existing_container_is_rejected_without_uploading_a_blob()
    {
        using var factory = new AppFactory { StorageProvider = "AzureBlob", StorageConnection = "UseDevelopmentStorage=true" };
        using var scope = factory.Services.CreateScope();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var container = new BlobContainerClient("UseDevelopmentStorage=true", configuration["AzureStorage:ContainerName"]);
        await container.CreateAsync(PublicAccessType.None);
        try
        {
            var storage = scope.ServiceProvider.GetRequiredService<IBannerStorage>();
            var file = new FormFile(new MemoryStream(Png), 0, Png.Length, "Banner", "banner.png");
            var error = await Assert.ThrowsAsync<BannerUploadException>(() => storage.UploadAsync(file));
            Assert.Contains("container is private", error.Message);
            await using var blobs = container.GetBlobsAsync().GetAsyncEnumerator();
            Assert.False(await blobs.MoveNextAsync());
        }
        finally { await container.DeleteIfExistsAsync(); }
    }

    private static async Task<HttpResponseMessage> Submit(HttpClient client, string path, string title, bool includeFile = true)
    {
        var html = await client.GetStringAsync(path);
        var token = WebUtility.HtmlDecode(Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        using var body = new MultipartFormDataContent();
        body.Add(new StringContent(token), "__RequestVerificationToken");
        body.Add(new StringContent(title), "Title");
        body.Add(new StringContent("A banner integration test."), "Description");
        body.Add(new StringContent("2027-05-01T10:00"), "Date");
        body.Add(new StringContent("Test venue"), "Location");
        if (includeFile) body.Add(new ByteArrayContent(Png), "Banner", "banner.png");
        return await client.PostAsync(path, body);
    }
}
