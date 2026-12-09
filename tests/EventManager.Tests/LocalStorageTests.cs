using System.Net;
using System.Text.RegularExpressions;
using A1_EventSignup.Data;
using A1_EventSignup.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventManager.Tests;

public class LocalStorageTests
{
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRz8AAAAASUVORK5CYII=");

    [Fact]
    public async Task Local_upload_is_saved_served_and_replaced_without_azure_or_an_emulator()
    {
        using var factory = new AppFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost")
        });
        await factory.SignInOrganizer(client);
        var created = await Submit(client, "/events/create", "Local banner event", fileName: "../../untrusted.png");
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var eventPath = created.Headers.Location!.OriginalString;
        var id = int.Parse(eventPath.Split('/').Last());
        string original;
        using (var scope = factory.Services.CreateScope())
        {
            Assert.IsType<LocalBannerStorage>(scope.ServiceProvider.GetRequiredService<IBannerStorage>());
            original = (await factory.Db(scope).Events.FindAsync(id))!.BannerUrl;
        }
        Assert.Matches("^/uploads/banners/[0-9a-f]{32}\\.png$", original);
        var path = Path.Combine(factory.UploadDirectory, Path.GetFileName(original));
        Assert.True(File.Exists(path));
        Assert.Equal(Png, await File.ReadAllBytesAsync(path));
        var downloaded = await client.GetAsync(original);
        Assert.Equal(HttpStatusCode.OK, downloaded.StatusCode);
        Assert.Equal("image/png", downloaded.Content.Headers.ContentType!.MediaType);
        Assert.Contains("nosniff", downloaded.Headers.GetValues("X-Content-Type-Options"));
        Assert.Equal(Png, await downloaded.Content.ReadAsByteArrayAsync());
        Assert.Contains(original, await client.GetStringAsync(eventPath));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/uploads/banners/")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/tmp/test-uploads/{factory.DatabaseName}/{Path.GetFileName(original)}")).StatusCode);

        Assert.Equal(HttpStatusCode.Redirect,
            (await Submit(client, eventPath + "/edit", "Retained local banner", includeFile: false)).StatusCode);
        using (var scope = factory.Services.CreateScope())
            Assert.Equal(original, (await factory.Db(scope).Events.FindAsync(id))!.BannerUrl);

        Assert.Equal(HttpStatusCode.Redirect,
            (await Submit(client, eventPath + "/edit", "Replaced local banner")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var replacement = (await factory.Db(scope).Events.FindAsync(id))!.BannerUrl;
            Assert.NotEqual(original, replacement);
            Assert.Equal(Png, await client.GetByteArrayAsync(replacement));
            Assert.Contains(replacement, await client.GetStringAsync(eventPath));
        }
        Assert.Equal(2, Directory.GetFiles(factory.UploadDirectory).Length);
    }

    [Theory]
    [InlineData("bad.png", false)]
    [InlineData("bad.svg", false)]
    [InlineData("empty.png", true)]
    public async Task Invalid_local_uploads_do_not_create_files(string name, bool empty)
    {
        using var factory = new AppFactory();
        using var scope = factory.Services.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IBannerStorage>();
        byte[] bytes = empty ? [] : [1, 2, 3];
        var file = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "Banner", name);
        await Assert.ThrowsAsync<BannerUploadException>(() => storage.UploadAsync(file));
        Assert.Empty(Directory.GetFiles(factory.UploadDirectory));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData(".")]
    public void Upload_directory_cannot_escape_or_expose_the_application_root(string relative)
    {
        using var factory = new AppFactory();
        using var scope = factory.Services.CreateScope();
        var environment = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["BannerStorage:LocalDirectory"] = relative }).Build();
        Assert.Throws<InvalidOperationException>(() => LocalBannerStorage.GetDirectory(environment, configuration));
    }

    [Fact]
    public void Absolute_upload_directory_is_rejected()
    {
        using var factory = new AppFactory();
        using var scope = factory.Services.CreateScope();
        var environment = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["BannerStorage:LocalDirectory"] = Path.GetTempPath() }).Build();
        Assert.Throws<InvalidOperationException>(() => LocalBannerStorage.GetDirectory(environment, configuration));
    }

    private static async Task<HttpResponseMessage> Submit(HttpClient client, string path, string title,
        bool includeFile = true, string fileName = "banner.png")
    {
        var html = await client.GetStringAsync(path);
        var token = WebUtility.HtmlDecode(Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        using var body = new MultipartFormDataContent();
        body.Add(new StringContent(token), "__RequestVerificationToken");
        body.Add(new StringContent(title), "Title");
        body.Add(new StringContent("A local filesystem banner test."), "Description");
        body.Add(new StringContent("2027-06-01T10:00"), "Date");
        body.Add(new StringContent("Local venue"), "Location");
        if (includeFile) body.Add(new ByteArrayContent(Png), "Banner", fileName);
        return await client.PostAsync(path, body);
    }
}
