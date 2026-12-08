# Fleet Monitor development and publication

This chat develops https://github.com/yonda2/Fleet-Monitor-Desktop.
The user authorizes committing and pushing completed, verified changes to main.

- Use this checkout as the source of truth for application and installer changes.
- After each requested change, run the relevant checks, commit the result and push
  main. Fetch the remote before pushing and resolve divergence without force-pushing.
- Every push to main runs the release workflow, builds and tests a Windows installer,
  assigns the next version and publishes a stable GitHub Release. Follow the run to
  completion and verify its installer asset. Do not claim publication until verified.
- If GitHub write access is unavailable, preserve the local commit and report the
  missing authentication. Do not request passwords or tokens in chat.
- Never track a working database, drafts, backups, build output or credentials.
- Installed user data lives outside the application folder. Updates must preserve
  that data, keep any draft, create a backup and restart the application.
- The initial fleet template applies only to a newly created database.
- Build with installer/Build-Setup.ps1. Run the application --self-test with the
  generated setup EXE as its final argument, then run the setup --self-test.
- Release-version logic is tested by tests/Release-Version.Tests.ps1.
- Compilation happens on GitHub. Users receive a prebuilt, verified installer and
  do not need development tools. The update channel is public GitHub Releases.
