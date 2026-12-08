FLEET CONNECTIVITY MONITOR 1.2 — INSTALLED EDITION

Windows 11 x64. English interface and reports. No internet, Excel, Python,
Node.js, or administrator rights are required on a standard Windows 11 system.
Uses Windows' .NET Framework 4.8 and system SQLite.

INSTALL
Run FleetMonitor-Setup-1.2.0.exe, select Install, then Finish.
An optional desktop shortcut and a Start menu shortcut are created.
The application appears in Windows Settings > Apps > Installed apps.
Installation is for the current Windows account only.

INITIAL FLEET — 31 VESSELS, IN THE SUPPLIED ORDER
VIRENT, ONEIROI, BELLARIS, VERSA, CAUVERI, DAPHNE V, HORAE, SILVAR,
ASTERI, TYCHE 1, ANAYA, APATE, AETHER, MANASLU, MISHELL, MYRA, GUANYIN,
TOA PAYOH, BRIONT, TAGOR, ETHERA, NEMRUT, TASSOS, SAMOS, BOLU, ORINOCCO,
THALATTA, ASTRAMARIS, LIRICA, PROSPERA, VALTOR.

Previously supplied observations are retained for the original 11 vessels:
4 Online, 7 Degraded. The additional 20 vessels have Unknown status and services.
Source Online vessels without service detail retain Unknown services and a manual
overall Online override. Myra's ambiguous Offline/Not Installed value and
Toa Payoh's OneWeb contradiction are retained. Known contradictions show warnings.
The initial report date is the day of first launch, not the date of observation.

WORKFLOW
New Status Report > choose date > double-click cells to edit > Save Report.
Use Overall override to select Auto or a manual overall status.
Generate WhatsApp Report > Copy to Clipboard. Paste into WhatsApp yourself.
Report History opens saved days and compares two reports.
One report per date; Edit report amends that date without keeping older revisions
of the same date. New reports never overwrite another date.
Fleet Management adds, renames, archives and reorders vessels; custom service
types and equipment configuration apply to newly created reports.
Export CSV opens in Excel. There is no native XLSX export in this version.
Status entry is manual; the application does not poll vessel equipment.

STORAGE
Application files:
%LOCALAPPDATA%\Programs\Fleet Connectivity Monitor
Database:
%LOCALAPPDATA%\Fleet Connectivity Monitor\Data\fleet.db

The initial list is applied only when creating a new database. Reinstalling or
updating replaces application files and retains existing reports, fleet changes,
drafts and backups. A different setup's initial list does not replace working data.
Uninstall removes program files and shortcuts; report data is always kept.
Reinstalling after uninstall reopens those kept reports.
Each Windows account / computer has its own independent database. No sync occurs.

GITHUB UPDATES
Update application contacts the configured public GitHub repository only when
requested. It checks the latest stable GitHub Release, displays release notes,
and downloads the matching FleetMonitor-Setup-<version>.exe asset over HTTPS.
The installer size, GitHub SHA-256 digest, product identity and file version are
checked before it can run. Missing checksums or a failed check block installation.
Offline use remains available; update checks require internet. No reports are sent.
The update button checks, downloads, verifies, backs up the database, keeps the
current draft, closes the app, installs the new version and restarts automatically.
No extra installer steps are needed for updates. The first installation still
uses Install and Finish. Updating retains the separate database; it does not merge
or reset data. Source code is built on GitHub, not on the user's computer.
Automatic update installation is supported at the standard installed location.
Portable copies can check versions but require manual migration / installation.
UpdateSource.json specifies the public repository; no GitHub token is stored.
Private repositories and prereleases are not supported by this update channel.
The publisher must publish a release before a new version can be detected.

Back up database exports the database; Restore database imports a compatible
backup with a safety copy before replacement. This is also how to transfer an
existing portable version's history. Restoring replaces the current database;
it does not merge fleet lists or reports. The installer does not import a portable
database automatically. Make backups before transferring data.

Drafts autosave after about 0.7 seconds of inactivity. On close, save the report,
keep a draft, or cancel. Recovery is offered at the next launch. One draft is kept.

METRICS
Availability = (Online + Degraded) / all vessels; Unknown counts in the denominator.
Unavailable services include Offline, Degraded, Not Delivered, Offline/Not Installed.
Not Installed services are excluded from automatic overall status calculation.
Issue duration and last status change use recorded report observations, not live
telemetry. Gaps are unverified. Filters affect the table; metrics / exports show
the entire selected report. Blue rows indicate changes since the previous date.

InitialFleet.json is a deployment template, not a working database. Do not change
or remove installed.mode; it selects the separate user-data folder.
Application data and backups are local, ordinary files and are not encrypted.
