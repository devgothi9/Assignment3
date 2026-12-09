# Visual Studio and Azure deployment

No resources have been created and nothing has been published. Provision resources yourself only after checking your subscription, student credits, and selected tiers.

## Open and run in Visual Studio (purple)

1. Use Visual Studio 2026 version 18 or newer with the **ASP.NET and web development** workload and the .NET 10 SDK. This project retains Assignment 1's net10.0 target. VS Code is not the publishing tool.
2. Choose File > Open > Project/Solution and open A1_EventSignup.slnx.
3. In Solution Explorer, set A1_EventSignup as the startup project.
4. Restore NuGet packages, then Build > Build Solution.
5. Select the local-storage launch profile and start without debugging. Visit /events. It uses LocalDB and direct filesystem banner uploads. See LOCAL_DEVELOPMENT.md for the instructor-approved localhost alternative and exact demo steps.
6. Run Test > Run All Tests with LocalDB installed. The Blob tests are skipped unless the documented emulator environment variable is enabled.

Microsoft confirms .NET 10 requires Visual Studio 2026/18+:
https://learn.microsoft.com/en-us/dotnet/core/install/windows

## Prepare Azure resources and access

1. In your approved Azure subscription, prepare a Windows App Service running .NET 10, an Azure SQL logical server/database, and a StorageV2 account with a Blob container named event-banners. Review tiers before creating paid resources.
2. Follow the course's Content > Extra Material > Azure Database instructions for Azure SQL. Set the SQL firewall to allow your development machine for migration and the deployed application's network access. Do not leave broad IP rules unnecessarily.
3. Obtain an application SQL connection string. Use encrypted transport: Encrypt=True;TrustServerCertificate=False. Use a suitably limited application principal and keep credentials in secrets/settings.
4. In the dedicated Storage account, Configuration > Allow Blob anonymous access must be enabled for this assignment's public banners. Open the event-banners container and set access level to **Blob (anonymous read access for blobs only)**.
5. Obtain a storage connection string privately. Do not paste it into source or commit it. The SDK supports account connection strings or appropriate SAS connection strings; account SAS must permit the operations used, including container creation/properties and blob writes.

Public access needs both account and container configuration:
https://learn.microsoft.com/en-us/azure/storage/blobs/anonymous-read-access-configure

## Configure and initialize Azure SQL

Right-click the project > Manage User Secrets and privately enter ConnectionStrings:DefaultConnection for Azure SQL. For Azure banners, also set BannerStorage:Provider to AzureBlob and AzureStorage:ConnectionString. Choose http/https rather than the local-storage launch profile when deliberately testing cloud services. Do not run the app against the same database concurrently while first provisioning it.

From Visual Studio's View > Terminal at the repository root:

~~~powershell
dotnet tool restore
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project A1_EventSignup.csproj
~~~

User secrets override the Development LocalDB connection. Confirm privately that the intended Azure SQL server/database is selected before running the command. EF creates the schema and runs DbInitializer through its seeding delegate. Verify dbo.Events has at least three rows and dbo.Attendees has two per event.

The checked-in docs/azure-schema.sql is an idempotent schema-only alternative for review/execution in Azure SQL Query Editor or SSMS. It does not contain credentials or sample rows. After applying it, run the EF update command above to execute the seeding delegate even when no migration remains pending.

An alternative initial-deployment approach is to set Database__InitializeOnStartup=true on App Service, deploy/restart once, verify schema and samples, then set it back to false. This temporarily requires a SQL principal with DDL permissions. The initializer uses EF's migration lock; avoid leaving schema privileges on a routine application identity.

## Publish from Visual Studio

1. Right-click A1_EventSignup > Publish.
2. Select Azure > Azure App Service (Windows).
3. Sign in and select the approved existing subscription/resource group/App Service. If creating an App Service here, review cost/tier before confirming.
4. Finish the profile. Choose Release and .NET 10. Prefer framework-dependent deployment if the App Service supports the .NET 10 runtime; otherwise deliberately configure a matching Windows self-contained deployment.
5. In the Azure Portal App Service > Settings > Environment variables, add the following application settings, save/apply them, and restart the app. Menu labels can vary by portal/VS update.

| App setting | Value |
| --- | --- |
| ASPNETCORE_ENVIRONMENT | Production |
| BannerStorage__Provider | AzureBlob |
| ConnectionStrings__DefaultConnection | Your private Azure SQL connection string |
| AzureStorage__ConnectionString | Your private Azure Storage connection string |
| AzureStorage__ContainerName | event-banners |
| Database__InitializeOnStartup | false after schema/seeding is complete |

You may instead add DefaultConnection under App Service **Connection strings** with type SQLAzure. Do not configure conflicting versions in both places.

6. Enable HTTPS Only on App Service.
7. Click Publish in Visual Studio. Do not publish the tests project or set Development on the hosted app.
8. Open the actual HTTPS URL from the Publish result or App Service Overview. Do not invent a hostname.
9. Visit /events. Create an event with a real PNG/JPEG/WebP banner. Open details and verify the banner loads.
10. Open the banner URL in a private browser window. It must load without signing in.
11. Register an attendee; verify details, edit and delete. Test event edits, banner replacement, and delete using disposable demo records.
12. Restart App Service and verify events/attendees persist and seed counts do not duplicate. Query Azure SQL to confirm BannerUrl contains the real Azure Blob HTTPS URL.
13. Capture the required screenshots from this live app and Azure SQL. A LocalDB or Azurite screenshot is not proof of cloud integration.

Visual Studio publishing reference:
https://learn.microsoft.com/en-us/aspnet/core/tutorials/publish-to-azure-webapp-using-vs

## Troubleshooting

- Missing connection error on startup: set DefaultConnection securely and restart.
- SQL login/network failure: check server/database name, principal, firewall, and App Service networking.
- Invalid object name Events: apply the checked-in migration to the same database the application uses.
- Banner configuration message: configure AzureStorage__ConnectionString and restart.
- PublicAccessNotPermitted/private-container message: allow anonymous blobs at account level and set the dedicated container's access to Blob.
- 413 while uploading: select an image under 5 MB; the form request limit is 6 MB including multipart overhead.
- Review App Service Log stream privately; do not capture credentials in submission evidence.

The app deliberately has no authentication because it was not required by this assignment. Everyone who can reach it can manage events and view registrations. Use fictional attendee information and treat it as a course demonstration, not a public production registration service.
