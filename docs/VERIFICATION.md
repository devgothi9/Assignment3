# Verification report

Verified November 15, 2026 for Option 2: Localhost Demonstration.

- Release solution build: zero warnings and zero errors.
- Local automated suite: 31 passed; the two optional emulator tests are run separately.
- Azure SDK emulator checks: two passed against local Azurite. These do not establish live Azure connectivity.
- Actual localhost HTTP checks cover Event and Attendee CRUD, validation, attendee ownership, banner upload/download, banner retention/replacement and event deletion.
- Read-only LocalDB queries confirm three events and six attendees, two per event, with no pending migration.

Tests use disposable databases and upload folders. Runtime verification uses temporary records, removes them after checking, and preserves the demonstration data.

The application runs at http://localhost:5165/events with the local-storage profile. SQL Server LocalDB uses Windows authentication. Local uploads use App_Data/event-banners. The separate Azure Blob provider and configurable SQL Server connection remain available.

Visual Studio 2026 loaded, built and launched the solution during the November 14 verification. Fifteen screenshots were captured that day; the database images are labelled LocalDB query reports. Screenshots, logs, TRX results, database exports and ZIP archives remain local and are excluded from GitHub.

Live Azure SQL, public Azure Blob access and App Service deployment have not been verified. No Azure resources or subscriptions were changed for this publication.
