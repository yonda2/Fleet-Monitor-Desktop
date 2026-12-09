Fleet Connectivity Monitor
Windows 11 x64 desktop application for daily vessel connectivity reports.

BUILD
Run installer\Build-Setup.ps1 in PowerShell. No packages are downloaded.
The .NET Framework C# compiler provided with Windows is used.
Result: installer\build\FleetMonitor-Setup-<version>.exe.

RELEASE
Each push to main builds, checks and publishes a stable GitHub Release. The first
release uses the source version; subsequent releases increment the latest patch
version automatically. A numeric tag such as v1.3.0 can request a specific newer
version. Superseded main runs skip publication. Releases include EXE and SHA-256.

UPDATE CHANNEL
https://github.com/yonda2/Fleet-Monitor-Desktop
The installed application uses the public Releases API without a token.
Update application checks, downloads and verifies a newer installer, backs up
the database, keeps a current draft, updates and restarts the application.
Compilation runs on GitHub; users do not need a compiler or build tools.
Automatic installation is supported for the standard installed edition.

USER DATA
%LOCALAPPDATA%\Fleet Connectivity Monitor\Data\fleet.db
This database is separate from installation files and is preserved by updates
and uninstall. Initial fleet configuration is used only for a new database.
The initial list contains the supplied 31 vessels; no live database is tracked.

See UPDATES-README-RU.txt and installer\README.txt for usage and deployment details.

VERSION 1.3 WORKSPACE
Personal vessel lists consistently scope dashboard counts, history, CSV and WhatsApp.
Reports have independent IDs and timestamps, saved revision history and restoration.
Known connectivity availability is separated from data coverage; manual statuses
show calculation explanations and conflict warnings. Vessel details include full
notes, per-service issue durations, equipment and confirmation times. Undo/redo,
Ctrl+S, active-cell cancellation and daily backups improve routine reporting.
Existing v1 databases are backed up and migrated atomically to v2 without reseeding.
