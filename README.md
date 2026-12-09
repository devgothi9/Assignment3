# Event Manager 3.0 | CST8359 Assignment 3

Assignment 3 builds on Lab 6 Identity and Organizer controls. Signed-in users can register for an event and cancel their own registration. SignalR updates open event pages and sends a private registration alert to the Organizer who created the event. The localhost demo uses SQLite and filesystem banner storage.

## Run locally

Install the .NET 8 SDK for your machine. On Apple Silicon choose Arm64. From the repository root, restore the application and the pinned EF Core tool.

```sh
dotnet restore A1_EventSignup.sln
dotnet tool restore
dotnet build A1_EventSignup.sln --no-restore
```

Use your existing Lab 6 User Secrets, or set two local demo passwords on a fresh clone. On macOS, run these commands in Bash and type the password at each hidden prompt:

```sh
read -rs -p 'Organizer demo password: ' organizer_password
printf '\n'
dotnet user-secrets set 'Lab6Demo:OrganizerPassword' "$organizer_password"
unset organizer_password
read -rs -p 'Attendee demo password: ' attendee_password
printf '\n'
dotnet user-secrets set 'Lab6Demo:AttendeePassword' "$attendee_password"
unset attendee_password
```

The configured local emails are `organizer@example.com` and `attendee@example.com`. The app creates missing demo accounts at startup when their passwords are configured. Use at least six characters with uppercase, lowercase, numeric, and punctuation characters. An existing SQLite database retains its accounts and passwords. Public account registration assigns the Attendee role.

Start the app. The launch profile applies pending SQLite migrations automatically.

```sh
dotnet run --project A1_EventSignup.csproj --launch-profile local-storage
```

Open [the local event list](http://localhost:5165/events). The database is stored in `App_Data/event-manager.db` and local banners are stored in `App_Data/event-banners/`. Both persist across restarts.

## Role permissions

| Action | Guest | Attendee | Organizer |
| --- | --- | --- | --- |
| Browse events and open event details | Yes | Yes | Yes |
| See live attendee counts on event details | Yes | Yes | Yes |
| View the attendee list and attendee details | | Yes | Yes |
| Register for an event and cancel one's own registration | | Yes | Yes |
| Create, edit, or delete events and upload banners | | | Yes |
| Add, edit, or remove event attendees | | | Yes |

## Demo

1. Sign in as the Organizer and create an event. Upload a PNG banner and leave the event detail page open.
2. In an incognito window, sign in as the Attendee. Open the same event and select **Register for this event**.
3. In the Organizer window, observe the new attendee row and count update without reloading. The private alert appears above the event.
4. In the Attendee window, select **Cancel registration**. The row disappears and the count drops in the Organizer window. The Organizer can use **Add attendee** and **Manage attendees** for manual entries.

New events record the signed-in creator as their Organizer. Existing Lab 6 events retain their data and have no recorded Organizer, so create a new event to demonstrate the private alert after an upgrade.

## Verify

```sh
dotnet test A1_EventSignup.sln
sqlite3 App_Data/event-manager.db "SELECT name FROM sqlite_master WHERE type='table' AND name LIKE 'AspNet%' ORDER BY name;"
```

The integration tests use disposable SQLite databases and cover existing CRUD, authorization, migrations, banner uploads, and self-registration, including concurrent duplicate submissions and cancellation by the account that registered. The two optional Azure Blob tests require Azurite.

## Screenshots

Capture the event list, the event detail page with its banner, and the attendee list. For database evidence, run these queries against the local SQLite file while a self-registration is present:

~~~sh
sqlite3 -header -column App_Data/event-manager.db \
  'SELECT Id, Title, OrganizerUserId FROM Events ORDER BY Id;
   SELECT EventId, Name, Email, UserId FROM Attendees ORDER BY EventId, Name;'
~~~

For the localhost submission, identify this as SQLite table data and use [AI_USAGE.md](docs/AI_USAGE.md) for the coursework disclosure.

## SQL Server migration

The SQL Server migration is retained for the existing Azure configuration. Set the private connection string in `ConnectionStrings__DefaultConnection` before applying it.

```sh
ASPNETCORE_ENVIRONMENT=Production dotnet ef database update --context ApplicationDbContext
```
