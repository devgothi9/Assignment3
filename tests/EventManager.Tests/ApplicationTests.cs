using System.Net;
using System.Text.RegularExpressions;
using A1_EventSignup.Data;
using A1_EventSignup.Models;
using A1_EventSignup.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EventManager.Tests;

// Each fixture uses a disposable, uniquely named on-disk SQLite database.
public sealed class AppFactory : WebApplicationFactory<Program>
{
    private int deleted;
    private bool started;
    public string DatabaseName { get; } = "EventManager2_Test_" + Guid.NewGuid().ToString("N");
    public const string OrganizerEmail = "organizer@local.test";
    public const string AttendeeEmail = "attendee@local.test";
    public string OrganizerPassword { get; } = "Org1!" + Guid.NewGuid().ToString("N");
    public string AttendeePassword { get; } = "Att1!" + Guid.NewGuid().ToString("N");
    public string StorageConnection { get; set; } = "";
    public string StorageProvider { get; set; } = "Local";
    public string UploadDirectory => Path.Combine(ProjectRoot, "tmp", "test-uploads", DatabaseName);
    private string DatabasePath => Path.Combine(ProjectRoot, "tmp", "test-databases", DatabaseName + ".db");
    private static string ProjectRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "A1_EventSignup.csproj")))
                directory = directory.Parent;
            return directory?.FullName ?? throw new InvalidOperationException("Could not find the test project's application root.");
        }
    }
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        started = true;
        builder.UseEnvironment("Development");
        builder.UseSetting("Database:Provider", "Sqlite");
        builder.UseSetting("ConnectionStrings:SqliteConnection", $"Data Source={DatabasePath};Foreign Keys=True;Pooling=False");
        builder.UseSetting("Lab6Demo:OrganizerEmail", OrganizerEmail);
        builder.UseSetting("Lab6Demo:OrganizerPassword", OrganizerPassword);
        builder.UseSetting("Lab6Demo:AttendeeEmail", AttendeeEmail);
        builder.UseSetting("Lab6Demo:AttendeePassword", AttendeePassword);
        builder.UseSetting("Database:InitializeOnStartup", "true");
        builder.UseSetting("BannerStorage:Provider", StorageProvider);
        builder.UseSetting("BannerStorage:LocalDirectory", "tmp/test-uploads/" + DatabaseName);
        builder.UseSetting("AzureStorage:ConnectionString", StorageConnection);
        builder.UseSetting("AzureStorage:ContainerName", "test-" + Guid.NewGuid().ToString("N"));
    }
    public Task SignInOrganizer(HttpClient client) => SignIn(client, OrganizerEmail, OrganizerPassword);
    public Task SignInAttendee(HttpClient client) => SignIn(client, AttendeeEmail, AttendeePassword);

    private static async Task SignIn(HttpClient client, string email, string password)
    {
        using var login = await ApplicationTests.Post(client, "/Identity/Account/Login", new()
        {
            ["Input.Email"] = email, ["Input.Password"] = password
        });
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
    }

    public ApplicationDbContext Db(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    protected override void Dispose(bool disposing)
    {
        var cleanup = disposing && started && Interlocked.Exchange(ref deleted, 1) == 0;
        base.Dispose(disposing);
        if (cleanup)
            File.Delete(DatabasePath);
        if (cleanup && Directory.Exists(UploadDirectory))
        {
            var allowedRoot = Path.GetFullPath(Path.Combine(ProjectRoot, "tmp", "test-uploads")) + Path.DirectorySeparatorChar;
            var target = Path.GetFullPath(UploadDirectory);
            if (!target.StartsWith(allowedRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to delete uploads outside the test workspace.");
            Directory.Delete(target, recursive: true);
        }
    }
}

public class ApplicationTests(AppFactory factory) : IClassFixture<AppFactory>
{
    private HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost")
    });
    private static async Task<string> Token(HttpClient client, string path)
    {
        var page = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, $"Missing CSRF token at {path}");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
    internal static async Task<HttpResponseMessage> Post(HttpClient client, string path,
        Dictionary<string, string> fields, string? tokenPath = null)
    {
        fields["__RequestVerificationToken"] = await Token(client, tokenPath ?? path);
        return await client.PostAsync(path, new FormUrlEncodedContent(fields));
    }
    private static Dictionary<string, string> EventFields(string title = "Integration event") => new()
    {
        ["Title"] = title, ["Description"] = "Integration description", ["Date"] = "2027-04-01T10:00",
        ["Location"] = "Test venue"
    };

    [Fact]
    public async Task Migrations_and_seeding_are_idempotent_on_sqlite()
    {
        using var isolated = new AppFactory();
        using var scope = isolated.Services.CreateScope();
        var db = isolated.Db(scope);
        await DbInitializer.SeedAsync(scope.ServiceProvider);
        await DbInitializer.SeedAsync(scope.ServiceProvider);
        Assert.Equal(2, await db.Roles.CountAsync());
        Assert.Equal(2, await db.Users.CountAsync());
        Assert.Equal(2, await db.UserRoles.CountAsync());
        var events = await db.Events.Include(e => e.Attendees).ToListAsync();
        Assert.Equal(3, events.Count);
        Assert.All(events, e => Assert.Equal(2, e.Attendees.Count));
        Assert.Equal(6, await db.Attendees.CountAsync());
        Assert.Equal(2, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task Complete_event_and_attendee_crud_preserves_event_boundaries_and_cascades()
    {
        using var client = Client();
        await factory.SignInOrganizer(client);
        var create = await Post(client, "/events/create", EventFields());
        Assert.Equal(HttpStatusCode.Redirect, create.StatusCode);
        var eventUrl = create.Headers.Location!.OriginalString;
        var eventId = int.Parse(eventUrl.Split('/').Last());
        var details = await client.GetStringAsync(eventUrl);
        Assert.Contains("Integration description", details);
        Assert.Contains("Test venue", details);
        Assert.Contains("No attendees yet", details);

        var edit = await Post(client, eventUrl + "/edit", EventFields("Edited integration event"));
        Assert.Equal(HttpStatusCode.Redirect, edit.StatusCode);
        Assert.Contains("Edited integration event", await client.GetStringAsync(eventUrl));

        var attendeeUrl = eventUrl + "/attendees";
        var register = await Post(client, attendeeUrl + "/create", new()
        {
            ["Name"] = "Integration Attendee", ["Email"] = "integration@example.com",
            ["EventId"] = "99999", ["Id"] = "spoofed"
        });
        Assert.Equal(HttpStatusCode.Redirect, register.StatusCode);
        string attendeeId;
        using (var scope = factory.Services.CreateScope())
        {
            var attendee = await factory.Db(scope).Attendees.SingleAsync(a => a.EventId == eventId);
            attendeeId = attendee.Id;
            Assert.NotEqual("spoofed", attendeeId);
        }
        var personUrl = attendeeUrl + "/" + attendeeId;
        Assert.Contains("Integration Attendee", await client.GetStringAsync(personUrl));
        Assert.Contains("integration@example.com", await client.GetStringAsync(attendeeUrl));
        int otherId;
        using (var scope = factory.Services.CreateScope())
            otherId = await factory.Db(scope).Events.Where(e => e.Id != eventId).Select(e => e.Id).FirstAsync();
        var wrongUrl = $"/events/{otherId}/attendees/{attendeeId}";
        foreach (var suffix in new[] { "", "/edit", "/delete" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(wrongUrl + suffix)).StatusCode);
        foreach (var suffix in new[] { "/edit", "/delete" })
        {
            var wrongPost = await Post(client, wrongUrl + suffix,
                new() { ["Name"] = "Intruder", ["Email"] = "intruder@example.com" },
                $"/events/{otherId}/attendees/create");
            Assert.Equal(HttpStatusCode.NotFound, wrongPost.StatusCode);
        }
        var attendeeEdit = await Post(client, personUrl + "/edit",
            new() { ["Name"] = "Updated Attendee", ["Email"] = "updated@example.com" });
        Assert.Equal(HttpStatusCode.Redirect, attendeeEdit.StatusCode);
        Assert.Contains("Updated Attendee", await client.GetStringAsync(personUrl));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(personUrl + "/delete")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(client, personUrl + "/delete", new())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(personUrl)).StatusCode);

        // Re-register, then prove deleting the event removes its registrations in SQL.
        Assert.Equal(HttpStatusCode.Redirect, (await Post(client, attendeeUrl + "/create",
            new() { ["Name"] = "Cascade attendee", ["Email"] = "cascade@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(eventUrl + "/delete")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(client, eventUrl + "/delete", new())).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            Assert.False(await factory.Db(scope).Events.AnyAsync(e => e.Id == eventId));
            Assert.False(await factory.Db(scope).Attendees.AnyAsync(a => a.EventId == eventId));
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(eventUrl)).StatusCode);
    }

    [Fact]
    public async Task Validation_and_antiforgery_reject_invalid_writes()
    {
        using var client = Client();
        await factory.SignInOrganizer(client);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsync("/events/create", new FormUrlEncodedContent(EventFields()))).StatusCode);
        var invalid = EventFields();
        invalid["Title"] = " ";
        invalid["Date"] = "not-a-date";
        var response = await Post(client, "/events/create", invalid);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("field-validation-error", await response.Content.ReadAsStringAsync());
        int eventId;
        using (var scope = factory.Services.CreateScope())
            eventId = await factory.Db(scope).Events.Select(e => e.Id).FirstAsync();
        var path = $"/events/{eventId}/attendees/create";
        var invalidAttendee = await Post(client, path, new() { ["Name"] = "", ["Email"] = "invalid" });
        Assert.Equal(HttpStatusCode.OK, invalidAttendee.StatusCode);
        Assert.Contains("field-validation-error", await invalidAttendee.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Legacy_signup_and_bookmarked_routes_still_work()
    {
        using var client = Client();
        await factory.SignInOrganizer(client);
        int eventId;
        using (var scope = factory.Services.CreateScope())
            eventId = await factory.Db(scope).Events.Select(e => e.Id).FirstAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Event/Index")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync($"/Event/ManageAttendees?id={eventId}")).StatusCode);
        var post = await Post(client, "/Event/SignUp", new()
        {
            ["id"] = eventId.ToString(), ["name"] = "Legacy Signup", ["email"] = "legacy@example.com"
        }, $"/events/{eventId}/attendees/create");
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        using var cleanup = factory.Services.CreateScope();
        var db = factory.Db(cleanup);
        var item = await db.Attendees.SingleAsync(a => a.Email == "legacy@example.com");
        Assert.Equal(eventId, item.EventId);
        db.Attendees.Remove(item);
        await db.SaveChangesAsync();
    }

    [Theory]
    [InlineData("/events")]
    [InlineData("/Home/Privacy")]
    [InlineData("/lib/bootstrap/dist/css/bootstrap.min.css")]
    public async Task Public_routes_and_assets_respond(string path)
    {
        using var client = Client();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("/events/2147483647")]
    [InlineData("/events/2147483647/edit")]
    [InlineData("/events/2147483647/delete")]
    [InlineData("/events/2147483647/attendees")]
    [InlineData("/events/2147483647/attendees/create")]
    [InlineData("/events/2147483647/attendees/missing")]
    public async Task Missing_events_return_404(string path)
    {
        using var client = Client();
        await factory.SignInOrganizer(client);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Failed_banner_upload_does_not_modify_the_event()
    {
        using var azure = new AppFactory { StorageProvider = "AzureBlob" };
        using var client = azure.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost")
        });
        await azure.SignInOrganizer(client);
        int id;
        string oldTitle;
        using (var scope = azure.Services.CreateScope())
        {
            var item = await azure.Db(scope).Events.FirstAsync();
            id = item.Id;
            oldTitle = item.Title;
        }
        var path = $"/events/{id}/edit";
        using var content = new MultipartFormDataContent();
        foreach (var (key, value) in EventFields("Should not save"))
            content.Add(new StringContent(value), key);
        content.Add(new StringContent(await Token(client, path)), "__RequestVerificationToken");
        content.Add(new ByteArrayContent(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRz8AAAAASUVORK5CYII=")), "Banner", "banner.png");
        var response = await client.PostAsync(path, content);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Banner uploads are unavailable", await response.Content.ReadAsStringAsync());
        using var check = azure.Services.CreateScope();
        Assert.Equal(oldTitle, (await azure.Db(check).Events.FindAsync(id))!.Title);
    }

    [Fact]
    public async Task Organizer_attendee_and_guest_have_distinct_route_and_view_permissions()
    {
        using var guest = Client();
        using var attendee = Client();
        using var organizer = Client();
        await factory.SignInAttendee(attendee);
        await factory.SignInOrganizer(organizer);

        using var scope = factory.Services.CreateScope();
        var item = await factory.Db(scope).Events.Include(e => e.Attendees).FirstAsync(e => e.Attendees.Any());
        var eventPath = $"/events/{item.Id}";
        var attendeePath = eventPath + "/attendees/" + item.Attendees[0].Id;
        var list = await organizer.GetStringAsync("/events");
        Assert.Contains("Create new event", list);
        Assert.Contains($"Edit {item.Title}", list);
        Assert.Contains($"Delete {item.Title}", list);
        var organizerDetails = await organizer.GetStringAsync(eventPath);
        Assert.Contains("Add attendee", organizerDetails);
        Assert.Contains("Remove " + item.Attendees[0].Name, organizerDetails);

        var attendeeList = await attendee.GetStringAsync("/events");
        Assert.Contains(AppFactory.AttendeeEmail, attendeeList);
        Assert.Contains($"View {item.Title}", attendeeList);
        Assert.DoesNotContain("Create new event", attendeeList);
        Assert.DoesNotContain($"Edit {item.Title}", attendeeList);
        Assert.DoesNotContain($"Delete {item.Title}", attendeeList);
        var attendeeDetails = await attendee.GetStringAsync(eventPath);
        Assert.Contains(item.Attendees[0].Name, attendeeDetails);
        Assert.DoesNotContain("Add attendee", attendeeDetails);
        Assert.DoesNotContain("Remove " + item.Attendees[0].Name, attendeeDetails);
        Assert.DoesNotContain("Add a banner", attendeeDetails);
        Assert.DoesNotContain(item.Attendees[0].Name, await guest.GetStringAsync(eventPath));
        Assert.Contains("Login", await guest.GetStringAsync("/events"));

        foreach (var path in new[] { "/events/create", eventPath + "/edit", eventPath + "/delete",
            eventPath + "/attendees/create", attendeePath + "/edit", attendeePath + "/delete" })
        {
            AssertRedirect(await guest.GetAsync(path), "/Identity/Account/Login");
            AssertRedirect(await guest.PostAsync(path, new FormUrlEncodedContent([])), "/Identity/Account/Login");
            AssertRedirect(await attendee.GetAsync(path), "/Identity/Account/AccessDenied");
            AssertRedirect(await attendee.PostAsync(path, new FormUrlEncodedContent([])), "/Identity/Account/AccessDenied");
        }
        AssertRedirect(await attendee.PostAsync("/Event/SignUp", new FormUrlEncodedContent([])), "/Identity/Account/AccessDenied");
        AssertRedirect(await guest.GetAsync(eventPath + "/attendees"), "/Identity/Account/Login");
        AssertRedirect(await guest.GetAsync(attendeePath), "/Identity/Account/Login");
        Assert.Equal(HttpStatusCode.OK, (await attendee.GetAsync(attendeePath)).StatusCode);

        var logout = await Post(organizer, "/Identity/Account/Logout?returnUrl=%2Fevents", new(), "/events");
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        AssertRedirect(await organizer.GetAsync("/events/create"), "/Identity/Account/Login");
    }

    [Fact]
    public async Task Event_registration_uses_the_signed_in_account_and_is_unique_per_event()
    {
        using var guest = Client();
        using var organizer = Client();
        using var attendee = Client();
        await factory.SignInOrganizer(organizer);
        await factory.SignInAttendee(attendee);

        using var create = await Post(organizer, "/events/create", EventFields("Self-registration test"));
        var eventPath = create.Headers.Location!.OriginalString;
        var eventId = int.Parse(eventPath.Split('/').Last());
        var registerPath = eventPath + "/attendees/register";
        var unregisterPath = eventPath + "/attendees/unregister";
        AssertRedirect(await guest.PostAsync(registerPath, new FormUrlEncodedContent([])), "/Identity/Account/Login");
        Assert.Equal(HttpStatusCode.BadRequest, (await attendee.PostAsync(registerPath, new FormUrlEncodedContent([]))).StatusCode);

        var results = await Task.WhenAll(
            Post(attendee, registerPath, new() { ["UserId"] = "another-user" }, eventPath),
            Post(attendee, registerPath, new(), eventPath));
        Assert.All(results, response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));

        using var scope = factory.Services.CreateScope();
        var db = factory.Db(scope);
        var account = await db.Users.SingleAsync(u => u.Email == AppFactory.AttendeeEmail);
        var owner = await db.Users.SingleAsync(u => u.Email == AppFactory.OrganizerEmail);
        Assert.Equal(owner.Id, await db.Events.Where(e => e.Id == eventId).Select(e => e.OrganizerUserId).SingleAsync());
        var registration = await db.Attendees.SingleAsync(a => a.EventId == eventId);
        Assert.Equal(account.Id, registration.UserId);
        Assert.Equal(account.Email, registration.Email);
        Assert.Contains("Cancel registration", await attendee.GetStringAsync(eventPath));
        var guestFeed = await guest.GetStringAsync(eventPath + "/attendee-feed");
        Assert.DoesNotContain(AppFactory.AttendeeEmail, guestFeed);

        using var wrongUserCancellation = await Post(organizer, unregisterPath, new() { ["UserId"] = account.Id }, eventPath);
        Assert.Equal(HttpStatusCode.Redirect, wrongUserCancellation.StatusCode);
        Assert.True(await db.Attendees.AnyAsync(a => a.Id == registration.Id));

        using var cancellation = await Post(attendee, unregisterPath, new(), eventPath);
        Assert.Equal(HttpStatusCode.Redirect, cancellation.StatusCode);
        Assert.False(await db.Attendees.AnyAsync(a => a.Id == registration.Id));
        Assert.Contains("Register for this event", await attendee.GetStringAsync(eventPath));

        using var cleanup = await Post(organizer, eventPath + "/delete", new());
        Assert.Equal(HttpStatusCode.Redirect, cleanup.StatusCode);
    }

    [Fact]
    public async Task Public_registration_creates_an_attendee_account()
    {
        using var client = Client();
        const string path = "/Identity/Account/Register";
        var email = $"new-{Guid.NewGuid():N}@local.test";
        var response = await Post(client, path, new()
        {
            ["Input.Email"] = email,
            ["Input.Password"] = factory.AttendeePassword,
            ["Input.ConfirmPassword"] = factory.AttendeePassword,
            ["Role"] = EventRoles.Organizer
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = await users.FindByEmailAsync(email);
        Assert.NotNull(user);
        Assert.Equal(EventRoles.Attendee, Assert.Single(await users.GetRolesAsync(user)));
        Assert.Contains(email, await client.GetStringAsync("/events"));
        AssertRedirect(await client.GetAsync("/events/create"), "/Identity/Account/AccessDenied");
    }

    private static void AssertRedirect(HttpResponseMessage response, string path)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.StartsWith(path, response.Headers.Location!.IsAbsoluteUri
                ? response.Headers.Location.AbsolutePath : response.Headers.Location.OriginalString);
        }
    }

    [Fact]
    public async Task Sql_foreign_key_rejects_attendee_without_event()
    {
        using var scope = factory.Services.CreateScope();
        var db = factory.Db(scope);
        db.Attendees.Add(new Attendee { EventId = int.MaxValue, Name = "Invalid", Email = "invalid@example.com" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}

public class UploadValidationTests
{
    private static IFormFile File(byte[] bytes, string name, long? reportedLength = null)
        => new FormFile(new MemoryStream(bytes), 0, reportedLength ?? bytes.Length, "Banner", name);

    [Theory]
    [InlineData("banner.exe")]
    [InlineData("banner.svg")]
    [InlineData("banner.png")]
    public async Task Non_images_and_spoofed_extensions_are_rejected(string name)
        => await Assert.ThrowsAsync<BannerUploadException>(() => BannerFileValidator.ValidateAsync(File([1, 2, 3], name)));

    [Fact]
    public async Task Empty_and_oversized_files_are_rejected()
    {
        await Assert.ThrowsAsync<BannerUploadException>(() => BannerFileValidator.ValidateAsync(File([], "banner.png")));
        await Assert.ThrowsAsync<BannerUploadException>(() => BannerFileValidator.ValidateAsync(File([1], "banner.png", BannerFileValidator.MaxBytes + 1)));
    }

    [Theory]
    [InlineData("png", "image/png")]
    [InlineData("jpg", "image/jpeg")]
    [InlineData("webp", "image/webp")]
    public async Task Allowed_signatures_get_server_chosen_content_types(string extension, string type)
    {
        byte[] bytes = extension switch {
            "png" => [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 0],
            "jpg" => [255, 216, 255],
            _ => System.Text.Encoding.ASCII.GetBytes("RIFF0000WEBP")
        };
        Assert.Equal(type, await BannerFileValidator.ValidateAsync(File(bytes, "banner." + extension)));
    }

    [Fact]
    public async Task Missing_storage_configuration_is_reported_without_claiming_upload_success()
    {
        var storage = new AzureBlobBannerStorage(new ConfigurationBuilder().Build(), NullLogger<AzureBlobBannerStorage>.Instance);
        Assert.False(storage.IsConfigured);
        var file = File([255, 216, 255], "banner.jpg");
        var error = await Assert.ThrowsAsync<BannerUploadException>(() => storage.UploadAsync(file));
        Assert.Contains("Configure AzureStorage:ConnectionString", error.Message);
    }
}
