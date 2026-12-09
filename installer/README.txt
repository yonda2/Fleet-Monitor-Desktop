FLEET CONNECTIVITY MONITOR 1.3 — WINDOWS DESKTOP

INITIAL INSTALLATION
Run FleetMonitor-Setup-1.3.0.exe and choose Install, then Finish.
Windows 11 x64, .NET Framework and Windows SQLite are used. No Excel, Python,
Node.js, internet connection or administrator rights are needed for daily work.
The interface and generated reports are in English.

MY VESSEL LISTS
Open My vessel lists or Manage lists. Create one or more named lists, tick the
vessels you manage, then Save & use list. Choose All vessels or a named list using
the List selector. The active list is remembered on this computer/database.
Dashboard counts, history counts, CSV and WhatsApp use this same scope. Empty lists
stay empty and cannot expose the full fleet. Search/status/problem filters narrow
the table only; WhatsApp/CSV still include every vessel in the selected list.
Lists use stable vessel IDs, so renaming does not lose assignments. Archived ships
remain available in historical scopes. Fleet Management maintains the full fleet.
Selecting a list never deletes or alters other vessels in saved report snapshots.

REPORTS AND HISTORY
New Status Report selects a date, time (24-hour) and optional name. Multiple reports
per day, including identical timestamps, have distinct IDs and never overwrite each
other. New reports copy the nearest saved observation at or before their chosen
time. A report before the earliest observation starts with Unknown service states.
Fleet names, ordering, active vessels and equipment apply to newly created reports.
Edit report enables single-click status dropdowns and text editors. Cell hover and
selection highlights appear only while editing. Ctrl+S saves; Ctrl+Z / Ctrl+Y undo
or redo committed changes. While typing, the text field keeps normal text undo.
Esc cancels the active cell including its confirmation metadata. Unchanged editing
sessions exit without a save prompt. A clear label distinguishes unsaved changes
from an autosaved draft. Drafts autosave after around 0.7 seconds of inactivity.
On close, save the report, keep the draft for recovery, or cancel.

Every saved correction creates a new revision of that report. Report History opens
individual date/time records, compares reports and lists saved revisions. Revisions
can be viewed or compared. Restore as new revision appends another revision and
retains all previous versions. Concurrent stale revisions cannot overwrite a newer
save. Save the current report/draft before switching to another report.

STATUS AND METRICS
Overall status may be Auto or a manual override. Manual values are visibly marked.
Hover the overall value or open vessel details to see the calculation explanation.
Known discrepancies between a manual result and a calculated result are flagged;
manual values are never silently reset. Source Online vessels without service
detail keep their manual Online state and Unknown individual services.
Auto excludes Not Installed services. All remaining Online => Online; all remaining
unavailable => Offline; a known issue with another service available/unknown =>
Degraded. Incomplete service information without a known issue => Unknown.
Known availability = (Online + Degraded) / (Online + Degraded + Offline).
Data coverage = known overall statuses / all vessels in the active list.
Unknown is not silently treated as Offline. With no assessed vessels, availability
shows a dash. Availability indicates some connectivity, not an SLA or full service.
Unavailable counts include Offline, Degraded, Not Delivered, Offline/Not Installed.

VESSEL DETAILS
Use the arrow beside the vessel name or Vessel details. The side panel shows the
full location and remarks, overall explanation, equipment/service observations,
last status changes, per-service issue duration, confirmation times and saved
history. Edit location & remarks provides a full-size notes editor in edit mode.
Confirm vessel marks its recorded states as reviewed without changing any status.
Editing a service updates its confirmation time for the chosen report. Copying a
report does not invent a new confirmation. Issue days count inclusive calendar
days since continuous recorded failure of that particular service. They do not
combine different service failures. Gaps between observations are unverified.

WHATSAPP AND CSV
Generate WhatsApp Report opens a preview for the active vessel list, with a visible
scope name and vessel count. Copy to Clipboard does not send messages. All Online
ships are concise; others include service details, location and remarks. Data
warnings remain visible. CSV exports the same list, including report date/time/name.
CSV is UTF-8 with BOM for Excel; native XLSX export is not provided.

BACKUPS AND EXISTING DATABASES
User data: %LOCALAPPDATA%\Fleet Connectivity Monitor\Data\fleet.db
Program: %LOCALAPPDATA%\Programs\Fleet Connectivity Monitor
The first successful user save per calendar day creates a consistent backup under
Data\Backups\Daily. The newest 30 daily copies are retained. Manual, migration,
restore and update backups are not deleted by that daily retention policy.
If backup fails after a report save, the report remains saved and a warning appears.
Back up database and Restore database remain available. Restore replaces the whole
database, including lists and revisions; it does not merge independent databases.
Legacy v1 databases are backed up before an atomic v2 migration. Original reports,
vessel IDs, snapshots and drafts are retained. Legacy daily reports acquire an ID
and time derived from their saved time (00:00:00 when unavailable). A first revision
is created for each. Migration never reinitializes an existing fleet.
Backups from v1 and v2 can be restored. Older app versions cannot read the v2 schema.
Keep independent backups, and close the app before manually moving database files.

UPDATES
Update application checks the configured public release channel on request. A newer
prebuilt installer is downloaded and checked by size, SHA-256, identity and version.
The draft and a database backup are saved; the app updates and restarts automatically.
Compilation happens on GitHub; users do not need developer tools. With no newer
version, an animated check ends with a green checkmark and You're up to date.
Repository URLs and implementation details are not shown in the update dialog.
Uninstall and reinstall preserve user data. Computers/accounts do not synchronize.
No automatic polling of vessel equipment is performed; observations are entered
manually. Local databases and backups are ordinary files and are not encrypted.
