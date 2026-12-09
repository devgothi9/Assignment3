# Localhost demonstration in VS Code and Visual Studio

The student reports this instructor exception: "if requesting more credit is denied, then you can work on your own machine and demo using your localhost." Keep the credit-request denial and instructor approval if required. This project supports that alternative without creating Azure resources.

## Start in VS Code

You need the .NET 10 SDK and SQL Server Express LocalDB, which are installed on this machine. Open the repository and use an integrated PowerShell terminal:

~~~powershell
dotnet restore A1_EventSignup.slnx
dotnet tool restore
dotnet build A1_EventSignup.slnx -c Release
dotnet run --project A1_EventSignup.csproj -c Release --launch-profile local-storage
~~~

Open http://localhost:5165/events. No Node.js, Azurite, Azure login, storage key or cloud resource is needed for ordinary local operation.

The development database is **EventManager2_Development** on **(localdb)\MSSQLLocalDB**, with Windows authentication. On an empty database the initializer applies the migration, creates three events and registers two fictional attendees per event. Stop the app with Ctrl+C. SQL data and uploaded images survive restarts.

## Local uploads

The Local provider writes images to **App_Data/event-banners**, outside wwwroot. Only validated image types are served, under **/uploads/banners/**. Directory listing is disabled. Filenames are generated GUIDs, so submitted filenames cannot select a filesystem path.

Choose a PNG, JPEG or WebP image of at most 5 MB on Create/Edit Event. The shared validator checks extension, size and signature. The resulting local URL is stored in Event.BannerUrl and appears in the Details page's image element.

A visible, programmatically authored sample is included at **demo-assets/local-demo-banner.png**. It is labelled as a localhost coursework sample, not a photograph or Azure screenshot.

Existing banners are retained when no new file is selected. Replaced/deleted banners remain on disk for deliberate cleanup, so a record change does not delete files unexpectedly. A failed SQL save after a successful upload can also leave an unused image. The uploads directory is ignored by Git and excluded from publishing; back it up alongside the development database.

## Open and demonstrate in Visual Studio (purple)

1. Open **A1_EventSignup.slnx** in Visual Studio 2026 (18+) with the ASP.NET and web development workload.
2. Set **A1_EventSignup** as the startup project.
3. Restore NuGet packages, then use Build > Build Solution.
4. Select the **local-storage** profile and choose Debug > Start Without Debugging.
5. Open http://localhost:5165/events manually if the browser does not open.
6. Show the event list and the seeded events.
7. Open Career Fair (or another sample event). Show its date, location, description, uploaded local banner and attendees.
8. Create a disposable event with the sample banner, edit its information, replace its banner, and show the saved changes.
9. Open that event's Attendees page. Register an attendee, view details, edit, then delete the registration using its confirmation page.
10. Delete the disposable event. Use sample data only, leaving the three seeded events available for the next demonstration.
11. Restart the app. Show that the retained records and local banners still load.

For a live remote demonstration, share your screen. A localhost URL refers to the computer running the app; it is not a public website address.

## Database table screenshot

In Visual Studio:

1. Choose View > SQL Server Object Explorer.
2. Add SQL Server **(localdb)\MSSQLLocalDB** using Windows Authentication if not already listed.
3. Expand Databases > **EventManager2_Development** > Tables.
4. Right-click **dbo.Events** > View Data. Include Id, Title and BannerUrl.
5. Right-click **dbo.Attendees** > View Data. Include Id, Name, Email and EventId.
6. Capture the real table grids, showing at least three events and two attendees per event. Do not label them Azure SQL.

Read-only queries for Query Editor:

~~~sql
SELECT Id, Title, [Date], Location, BannerUrl FROM dbo.Events ORDER BY Id;
SELECT EventId, Id, Name, Email FROM dbo.Attendees ORDER BY EventId, Name;
SELECT e.Id, e.Title, COUNT(a.Id) AS AttendeeCount
FROM dbo.Events AS e
LEFT JOIN dbo.Attendees AS a ON a.EventId = e.Id
GROUP BY e.Id, e.Title ORDER BY e.Id;
~~~

## Tests

~~~powershell
dotnet test A1_EventSignup.slnx -c Release
~~~

This runs the local application, SQL relationship, migration/seeding, filesystem upload and validation tests. Tests create and clean their own uniquely named databases and folders under tmp/test-uploads. Your development data is preserved.

To run the two optional Azure SDK integration tests against an emulator, start Azurite in a separate terminal:

~~~powershell
npm.cmd install --prefix tmp azurite --no-audit --no-fund
node tmp/node_modules/azurite/dist/src/blob/main.js --silent --location tmp/azurite --blobHost 127.0.0.1 --disableTelemetry
~~~

Then:

~~~powershell
$env:RUN_AZURITE_TESTS = '1'
dotnet test A1_EventSignup.slnx -c Release --logger 'trx;LogFileName=assignment2-localhost.trx'
Remove-Item Env:RUN_AZURITE_TESTS
~~~

To run the app itself through the Azure SDK/emulator rather than filesystem storage, choose the **azurite** launch profile. This is optional. UseDevelopmentStorage=true is an emulator setting, not an Azure credential.

## Azure later, without a code rewrite

The same EF SQL Server provider supports LocalDB and Azure SQL. Storage provider selection is made at startup through configuration.

| Environment setting | Azure deployment value |
| --- | --- |
| ASPNETCORE_ENVIRONMENT | Production |
| ConnectionStrings__DefaultConnection | Private Azure SQL connection, Encrypt=True;TrustServerCertificate=False |
| BannerStorage__Provider | AzureBlob |
| AzureStorage__ConnectionString | Private Azure Storage connection |
| AzureStorage__ContainerName | event-banners |
| Database__InitializeOnStartup | false after applying the migration and seed setup |

Use User Secrets for private local Azure testing, selecting the http/https profile and setting BannerStorage:Provider to AzureBlob. The local-storage profile deliberately overrides provider and database values to stay local.

Changing connection/provider settings requires restarting the same application binary, not rebuilding it. Creating cloud resources, publishing and any paid charges still require explicit permission. Local table rows and images are not automatically copied to Azure; local BannerUrl values must be replaced by actual cloud uploads if migrating.

## Honest submission evidence

Capture the event list, event details with an uploaded banner, attendee list and real LocalDB table grids. Keep the AI disclosure and instructor exception with the submission. Live Azure SQL, public Azure Blob access and a deployed Azure website URL remain unverified and should be identified as such, or treated as waived only when the instructor accepts the conditional localhost alternative.
