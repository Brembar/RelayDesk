# RelayDesk

**Give a team of AI agents a job, choose where each one runs, and review their work in a single Windows app.**

Windows 11 x64  ·  C# and WPF  ·  .NET 11  ·  4.0.0-rc.1  ·  [MIT](LICENSE)

[Get started](#get-started) · [Screenshots](#relaydesk-x-black) · [User guide](docs/UserGuide.md) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

## RelayDesk X Black

[![The virtual office shows six desks. Atlas is blocking out the marina while Piper reviews the frame budget.](docs/images/01-Virtual-Office.png)](docs/images/01-Virtual-Office.png)

| Workspace | Agent Arena | AI providers |
| :--- | :--- | :--- |
| [![New task with a six-agent team and controls for choosing who replies next](docs/images/02-Workspace.png)](docs/images/02-Workspace.png) | [![Three answers to the same patch notes brief, with scores and checks for required words](docs/images/03-Agent-Arena.png)](docs/images/03-Agent-Arena.png) | [![Accounts and connections with a local Bionic server and cloud provider options](docs/images/04-AI-Providers.png)](docs/images/04-AI-Providers.png) |
| Choose who replies and in what order. | Score answers before revealing the models. | Connect a local server or a cloud account. |

[**Download all four screenshots**](https://raw.githubusercontent.com/Brembar/RelayDesk/main/docs/images/RelayDesk-X-Black.zip) · ZIP · 1920 × 1080 PNGs

The screenshots show the Harbour Studio demo project. Timings, costs and scores are examples.

## A project from brief to review

In the virtual office above, Atlas is planning the marina for a game level. Assign Indigo to check whether players can reach the east pier. In Mission Control, set Indigo’s task to start when Atlas finishes the plan. Select either desk to read the result or reassign the work.

| Open | What you can do |
| --- | --- |
| **Director** | Write a production brief, choose a team and review the plan before running it. |
| **Mission Control** | Set dependencies, time limits and output checks. Pause a job and keep completed steps. |
| **Agent Arena** | Give several models the same prompt, score the answers blind, then reveal speed, cost estimates and identities. |
| **Recall and Rewind** | Save reviewed notes, look up project decisions or reopen a snapshot as a separate project. |
| **AI usage** | Check supported provider balances and rate windows. Set a personal counter when a provider does not report an allowance. |
| **Creative Studio** | Generate a landscape, preview animation and synthesise audio locally. Export PNG, AVI or WAV. |
| **Developer Studio** | Inspect Git changes, draft a pull request and test a trusted .NET project before packaging it. |

## Get started

For a quick source build, install the [x64 .NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) on Windows. From the repository root, run

~~~powershell
dotnet run --project .\source\RelayDesk.csproj -c Release
~~~

**Try it without an account.** Press **Ctrl + H**, open **Create**, choose a landscape seed and press **Play**. Or open **Studio → Game tools** and try the walking route in the sample room.

**Connect a model.** Go to **Settings → Accounts**. For a local server, load a model in Bionic or Ollama, then choose **Find local servers**. For a cloud account, choose a provider and follow the sign-in, CLI or API key instructions. Use **Test reply** to verify the connection. A provider may charge for this request.

Connection methods and eligibility vary by provider. See the [account guide](docs/UserGuide.md#models-subscriptions-and-privacy) for details.

## Build, test and package

The complete check needs Windows x64, PowerShell 7.4 or newer, the .NET 11 SDK, the Windows .NET Framework 4.x compiler, Git for Windows and Python 3. Run from the repository root.

~~~powershell
pwsh -NoProfile -File .\scripts\Build.ps1 -Package
~~~

The script builds the desktop app and both Windows helpers, runs the offline checks and creates an unsigned ZIP under `artifacts/<run-id>/`. Omit `-Package` to skip the ZIP. Test reports and sample screens stay in the run's `checks` directory.

The release candidate uses simulated provider responses during testing. Live sign-in, provider billing, different PCs and real editor sessions need separate verification. Review the [release operator guide](ReleaseKit/README.md) before distributing a build.

## What leaves your PC?

Keep private work on a trusted local server and review the transfer preview before sending material to a provider. Project history can include earlier local answers. Desktop capture and file access are powerful permissions. Grant them only where needed. **Ctrl + Alt + F12** requests an emergency stop.

Never share your workspace file or credentials. Read the [security notes](SECURITY.md) before enabling team folders, external tools or the phone companion.

## Explore the source

- [Desktop application](source/) and [setup launcher](setup-source/)
- [Editor bridges](Bridges/README.md) and [game studio tools](StudioKit/README.md)
- [Extension guide](SDK/PluginSDK.md) and [team folders](SDK/TeamGuide.md)
- [Windows build script](scripts/Build.ps1) and [release notes](CHANGELOG.md)

## Licence

RelayDesk is released under the [MIT License](LICENSE). External providers, tools and models have their own terms.
