# Contributing to RelayDesk

Start with a concrete example. A good issue explains what you were trying to do, which screen you used, what happened and what you expected.

## Work locally

1. Fork the project and make a branch from `main`.
2. Install the tools in the [build guide](README.md#build-test-and-package).
3. Run `dotnet run --project .\source\RelayDesk.csproj -c Release` on Windows x64.
4. Keep the change focused and add a regression check. The native test entry point is [Checks.cs](source/Checks.cs).
5. Run `pwsh -NoProfile -File .\scripts\Build.ps1`. Check the output in `artifacts` and include the test results in your pull request.

## What to include

- Explain the user-visible behaviour and give a short way to reproduce it.
- For UI changes, check dark and light modes at compact and full size. Use a demo project for screenshots.
- For provider changes, use local fixtures and cover missing credentials, cancellation, unavailable limits and private mode. Keep tests independent of accounts and paid services.
- For agent or desktop features, describe which permissions are needed, what the user approves and how the action can be stopped.

Keep local workspaces, screenshots with real account details, exports, backups and generated binaries out of commits. Report suspected vulnerabilities using [SECURITY.md](SECURITY.md).
