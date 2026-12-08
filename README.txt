Fleet Connectivity Monitor
Windows 11 x64 desktop application for daily vessel connectivity reports.

BUILD
Run installer\Build-Setup.ps1 in PowerShell. No packages are downloaded.
The .NET Framework C# compiler provided with Windows is used.
Result: installer\build\FleetMonitor-Setup-<version>.exe.

RELEASE
Push a new numeric tag such as v1.3.0. The GitHub Actions workflow sets the
version, builds the installer, runs isolated app and setup checks and publishes
a stable GitHub Release. The release includes an EXE and SHA-256 checksum.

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
