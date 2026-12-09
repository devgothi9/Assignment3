using A1_EventSignup.Data;
using A1_EventSignup.Hubs;
using A1_EventSignup.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();
builder.Services.AddSignalR();

var databaseProvider = builder.Configuration["Database:Provider"];
if (string.Equals(databaseProvider, "Sqlite", StringComparison.OrdinalIgnoreCase))
{
    var connection = builder.Configuration.GetConnectionString("SqliteConnection");
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("Configure ConnectionStrings:SqliteConnection for SQLite.");

    var sqlite = new SqliteConnectionStringBuilder(connection);
    sqlite.DataSource = Path.GetFullPath(sqlite.DataSource, builder.Environment.ContentRootPath);
    Directory.CreateDirectory(Path.GetDirectoryName(sqlite.DataSource)!);
    builder.Services.AddDbContext<ApplicationDbContext, SqliteApplicationDbContext>(
        options => options.UseSqlite(sqlite.ConnectionString));
}
else if (string.Equals(databaseProvider, "SqlServer", StringComparison.OrdinalIgnoreCase))
{
    var connection = builder.Configuration.GetConnectionString("DefaultConnection");
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection for SQL Server.");

    builder.Services.AddDbContext<ApplicationDbContext>(
        options => options.UseSqlServer(connection, sql => sql.EnableRetryOnFailure()));
}
else
{
    throw new InvalidOperationException("Database:Provider must be Sqlite or SqlServer.");
}

builder.Services.AddDefaultIdentity<IdentityUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    if (!builder.Environment.IsDevelopment())
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});

var storageProvider = builder.Configuration["BannerStorage:Provider"] ?? "AzureBlob";
var useLocalStorage = storageProvider.Equals("Local", StringComparison.OrdinalIgnoreCase);
if (useLocalStorage)
    builder.Services.AddScoped<IBannerStorage, LocalBannerStorage>();
else if (storageProvider.Equals("AzureBlob", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddScoped<IBannerStorage, AzureBlobBannerStorage>();
else
    throw new InvalidOperationException("BannerStorage:Provider must be Local or AzureBlob.");

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
if (useLocalStorage)
{
    var directory = LocalBannerStorage.GetDirectory(app.Environment, app.Configuration);
    Directory.CreateDirectory(directory);
    // Uploaded banners are stored outside wwwroot.
    var files = new PhysicalFileProvider(directory);
    app.Lifetime.ApplicationStopped.Register(files.Dispose);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = files,
        RequestPath = LocalBannerStorage.RequestPath,
        ContentTypeProvider = new FileExtensionContentTypeProvider(new Dictionary<string, string>
        {
            [".png"] = "image/png", [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg", [".webp"] = "image/webp"
        }),
        OnPrepareResponse = context => context.Context.Response.Headers["X-Content-Type-Options"] = "nosniff"
    });
}

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.MapRazorPages();
app.MapHub<EventHub>("/hubs/events");

using (var scope = app.Services.CreateScope())
{
    if (app.Configuration.GetValue<bool>("Database:InitializeOnStartup"))
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
    }

    await DbInitializer.SeedAsync(scope.ServiceProvider);
}

if (!useLocalStorage && string.IsNullOrWhiteSpace(app.Configuration["AzureStorage:ConnectionString"]))
    app.Logger.LogWarning("Azure Blob Storage is not configured. Banner uploads require AzureStorage:ConnectionString.");

app.Run();

public partial class Program;
