# RelayDesk 4.0 Desktop · Windows release candidate

Direct a team of local and cloud agents from a Windows 11 x64 desktop app. Your workspace stays under your Windows account. The app has no operating system installer, startup service or unattended desktop controller.

**Building from GitHub?** Run `pwsh -NoProfile -File .\scripts\Build.ps1 -Package` in the repository root. Use the Windows ZIP under `artifacts/<run-id>/` for the steps below. GitHub source downloads contain code only. See the [build instructions](https://github.com/Brembar/RelayDesk#build-test-and-package) for prerequisites.

**Fastest tour without an account** — Extract the entire ZIP and run **RelayDeskSetup.exe**. Choose **Open RelayDesk**, press **Ctrl + D** and select **Game tools**. The example room opens without a model or an editor. Try **Test walking route** and **Walk through**. For sample performance data import **StudioKit/Example.csv**. The sample is synthetic.

**Before upgrading** — Close all older copies. Make a separate backup of your workspace and project folder. The app keeps the first pre-4.0 workspace it loads in %LOCALAPPDATA%\RelayDesk\workspace-before-4.0.json. Older versions do not understand all the new data. Avoid switching back and forth on the same workspace.

## What's new in 4.0

Press **Ctrl + H** to open Home. Try the appearance switch in the title bar or choose **Settings → Look**. Both dark and light modes use a neutral palette. Creative output and your own photographs retain their colours. Home search finds tasks, briefs and drafts across your projects. Opening an interrupted task leaves its draft for review.

| Where to go | What you can do |
|---|---|
| Home → Create | Compose a procedural landscape, animate it, and synthesise a short original score and effects. Export PNG, AVI or WAV locally. The optional still-image connector needs a running local Automatic1111 WebUI API. |
| Home → Develop | Review a local Git repository, create a branch, inspect staged changes and confirm a local commit. Draft a pull request. Run the .NET test and publish pipeline and review a local ZIP with its SHA-256 fingerprint. Use trusted repositories only. Build scripts can execute code. Submitting the pull request or releasing to an external service remains a separate step. |
| Home → Connect | Prepare a mail draft, .eml file, calendar invitation or message. Open a reviewed destination or copy the text for Discord, Slack, Teams or WhatsApp. Delivery stays in the receiving application. There is no inbox or calendar sync. |
| Home → Teams | Choose from six starter teams. Each adds restricted roles, a reusable workflow and a checklist. Review any prepared mission before running it. |
| Home → Personalise | Choose a workstation, motion, profile photos, voices and working styles. |
| Mission Control → Autopilot | Select an unfinished mission and attach a 15-minute to 12-hour limit for each run. Specify minimum length, JSON output and required or excluded phrases on its final assignment. Optional local recovery allows one fresh attempt per failed step. Gaming mode can defer new local assignments while the timer continues. Review unsuccessful replies in Tasks. Night shifts keep their own approval process. |
| Project → Recall | Save reviewed text, search it by common topics and keywords, and choose which cards can enter a manual local text chat. This uses offline term expansion and ranked excerpts. Smaller chat budgets retain the current question and extract relevant recent lines. A later cloud conversation may still include prior local replies. Check the transfer preview. |
| Project → Rewind | Keep up to ten compressed snapshots within 4 MB per project. Open an earlier snapshot as a fresh restricted copy. Recall notes return in search-only mode. For files use Timeline. Keep independent backups of binary assets, workspace data and project files. |
| Lab → Arena | Give two to four contenders a shared brief, compare blind answers and validation results, then reveal rankings, elapsed time and available cost estimates. |
| Tools → Fleet | Share work using a single encrypted Team folder with atomic file creation. Select queued text and local model profiles. The next available worker claims a job. Results remain drafts in Workers until you publish one. Synced replicas can race. No model server or network port is exposed by Fleet. |

## Track remaining usage

Use **AI usage** on the sidebar or in Accounts. Linked cloud profiles show the selected model and other models used under the same connection. Account reports are dated. Refresh supported connections to check Codex CLI and Google CLI allowances, OpenRouter key limits or DeepSeek balances. Shared plans can cover several models. Direct ChatGPT, Claude, Gemini and Grok connections offer a dashboard link when a plan balance is unavailable.

- **Provider rate** captures reported request and token windows on ordinary replies. A window may be shared by multiple models. After a reset, its last reading becomes historical. Rate windows measure throughput and do not indicate the remaining subscription or credit balance.
- **Set tracker** accepts the calls left when you last checked a model and a local reset date. It subtracts one for every completed call through that profile and model. It expires at the entered time. External calls and provider weightings can make the estimate inaccurate. A separate monthly call target starts over each calendar month.
- **Estimates** use your entered prices and an approximate token count. The overall ledger retains historical calls. Per-model attribution starts with 4.0 and uses a separate identity for each connection. Supplying a replacement key, changing endpoint or signing out can start a new tracking history. Use the provider's own billing page to verify charges.
- No provider credentials are included. Example usage figures under verification come from local test data.

## First five minutes

1. Close earlier versions and extract the full ZIP. Open **RelayDeskSetup.exe**. It checks both x64 .NET 11 runtimes. Choose **Open RelayDesk** to run the portable app or **Install for this user** to open the installation page. If needed, confirm each missing runtime or use [Microsoft's downloads](https://dotnet.microsoft.com/en-us/download/dotnet/11.0). **RelayDesk.exe** starts the app directly once both runtimes are available.
2. Open **Settings → Accounts** and select a provider. Choose **Install CLI** if offered, review the installer and sign in with the provider. For a local model, load one in Bionic, enable its server and choose **Find local servers**. The default Bionic address is http://127.0.0.1:1235/v1. Choose **Check connection**, select a model and press **Save & use for Lead**.
3. Use **Test reply** in the account editor for a small inference test without project context. A provider can charge for this. Then open **Mission Control → Tools → Compute**. Check VRAM and choose a local fallback if you operate a second model server. To keep AI traffic on this PC, turn on **Private mode** and use a local server that you trust to process requests offline.
4. Click **+** beside the project name to create a separate workspace. Enter project rules and decisions under **Memory**. Select **Agents** in Settings to change names, instructions, hosts, team order, reporting lines and permissions.
5. For game development, open **Mission Control → Community → Exchange**. Review **Unreal performance clinic** or **Blender asset review**. Choose the target host, membership and workflow. Imported agents start without cloud, file, desktop or terminal grants. Review and enable only the capabilities you want.
6. Choose **Settings → Install → Install this build** if you want a versioned per-user copy and Start menu shortcut. The portable app works without installation. No administrator access is required for a normal per-user installation.

## Direct a production

1. In **Director** select one of the five production types. Type an objective, choose **Use example**, or select **Dictate brief** to capture a single Windows speech phrase. Add measurable acceptance criteria. Check the text before proceeding.
2. Choose your lead, click team members to include or exclude them and set the number of concurrent calls. Start with **1 · Sequential** on a single-slot local server. The lead plus up to seven team members participate. Use **Readiness** to review availability, check local model catalogues and open account settings.
3. **Review plan** saves a proposed production without calling a model. Check the people and actual connections on the assignment cards. Use the pencil to edit a waiting assignment. Start a single step or the full production. Use **Office** to see live tasks. Return with **Ctrl + D**. A stopped or interrupted assignment stays available for review.
4. **Briefing** shows the result, time, estimates and next decision. Save the report, create a follow-up, review evidence or prepare text edits. The generated work remains a proposal until you choose how to use it. Linked task history is read-only in chat. Use Director to rerun or redirect work.

| Mode | What happens |
| --- | --- |
| Production | The lead makes a plan. Specialists contribute independently. A reviewer checks the drafts before the lead assembles the handover. |
| Parliament | Give the team two alternatives. Each agent submits an independent ballot. The app counts at most one per agent. Only an absolute majority wins. The chair sees the tally and objections. A vote never applies a change. Several agents can use the same model. |
| Dream mode | Three independent local experiments feed a critique and a morning brief. Approve one immediate or scheduled run. The PC must stay awake with the app open. Restarting disarms scheduled shifts. Use a trusted model server. |
| Blockout | The team plans the layout, reviews its likely gameplay issues and drafts a restricted scene description. Choose **Review blockout** and inspect the proposal. Save it to the project to open Game tools. Loading anything into an editor is a separate step. |
| Swarm | The lead proposes up to eight assignments. Inspect them before continuing. Temporary specialists use the lead's connection and have no file, terminal or desktop controls. Invalid plans fall back to a reviewable team plan. |

### Routing and costs

**Local only** is the default. **Assigned models** selects the connections configured for each agent. **Lowest estimate** considers assigned, team and previously successful connections, recent failures, the last VRAM benchmark and configured prices. It selects a connection when planning. Inspect the assigned connection before running. The estimate uses model-name hints and your configured rates. It cannot reserve GPU memory, unload another app's models or guarantee the cheapest final bill.

Cloud productions require a positive GBP estimate limit and a rate in **Compute**. Set the provider rate explicitly, including zero for a flat-rate plan if appropriate. A production reserves estimated cloud cost across concurrent calls and retries. Unconfirmed attempts keep their reserve. A longer answer can cost more than forecast. The provider determines actual charges. Branch proposals, separate tasks and voice have their own controls outside this production estimate. Each regular cloud transfer opens a preview. **Ctrl + Alt + F12** requests emergency stop.

### Studio tools

- **Office** shows agent work, reporting lines and experience derived from results and feedback. Click a desk to assign an unsent task, review a coaching suggestion or save a specialism. **Preferences** stores approved project style instructions independently of memory. Changes to coaching and preferences require affected schedules to be reviewed again. Nothing trains a model on the PC.
- **Branches** holds up to eight independent sets of 1–16 supported UTF-8 files, at most 64 KB each and 320 KB total per set. Branch contents stay readable in the local workspace. Edit by hand or request a one-file proposal and optionally one repair using validation output. Run checks, inspect the diff and confirm the merge. A changed original stops the operation. Each write has its own checkpoints. If a batch stops partway through, inspect the recorded files and Timeline. A reverse branch lets you review a restoration. Keep separate backups for binary assets and whole projects.
- **Game tools** includes a 3D room generator, camera views, flat-floor clearance checks, selection audits, before/after image review and frame-time comparisons. See [StudioKit/README.md](StudioKit/README.md) for the optional Blender add-on and Unreal Editor Python utility. Keep the original extracted folder for the kit and the bridge scripts when installing per user. The route probe tests a simplified layout. Use your editor for real playtesting, collision, performance and final builds.
- **Walk through** plays the proposed route at eye height. Switch to the placed camera views or export a four-frame PNG. Choose **Prepare bug cards** to inspect route obstructions, slow p95 frame times and selection warnings. Choose only the issues you want to investigate. Board cards require no model calls.
- **Screen review** lists permitted windows only on request. Capture up to four snapshots and drag over sensitive details to black them out. The tray clears on navigation. An image attached to an unsent draft remains in memory. Drafts are tied to the reviewing agent and window permissions. The snapshots provide visual context only. Check all pixels before sending. Replies may describe what was shown.
- **Backups** restores studio mission history and approval rules in a separate project. Restored productions start local-only. Branch copies, drafts in Director, game data, Office development records, project style preferences, connections and evidence files need separate protection. A project export cannot replace a complete workspace and project-folder backup.

After building from source, look in the **checks** directory for that run to see interface previews and test results. The model tests use loopback fixtures. The Python editor tests use stand-ins. Live account sign-ins, physical hardware, other PCs, speech and editor versions require hands-on testing. Nothing is published or enrolled when you open this build.

## Workflows and Lab

**Start with Workflows.** In Mission Control open Workflows and select the Release review example. Click the Performance condition. The sample brief contains the word performance, so Review mission should include Speed checks. Remove that word and try again to see the other path. Drag steps to arrange them. Save your own version before leaving. You can review the plan without using model credits. Conditions based on an earlier reply are checked during a run.

| Page | What you can do |
| --- | --- |
| Lab → Sandbox | Pick one UTF-8 file up to 36 KB. Compare independent proposed copies, edit one, run checks and review the diff. A change to the original blocks the merge. A successful merge saves checkpoints before and after the edit. |
| Lab → Trials | Give up to four agents the same prompt without individual roles or project history. Add required phrases or prefix a forbidden phrase with !. Rate the answers before revealing model names. Use Challenge for an additional review. Each generation or challenge can consume credits. |
| Lab → Evidence | Require a human review before marking a mission verified. Select evidence, review it and explain the decision. Recheck saved evidence when files change. A digest can show that a file changed. It cannot establish whether the content is correct. |
| Lab → Suggestions | Enable Shadow mode to detect repeated prompts in this project. Review suggestions for a workflow, schedule or skill. This tracks references to requests inside RelayDesk only. |
| Project → Search and Project DNA | Find prior work, examine conventions and inspect dependencies. File indexing is opt-in. Review any selected excerpts before using them in requests. |
| Tools → Offline | Check a local server and assign a local connection to this project's team. Private mode changes apply across the app. Use Test reply to confirm actual inference. |
| Community → Workers | Offer scheduled jobs in an encrypted team folder. A worker claims a request, runs it using a local model and reviews the result before sharing. Use a shared filesystem that supports atomic file creation across PCs. Delayed sync can lead to duplicate work. |
| Community → Backups | Save a passphrase-protected .rdproject file. Inspect and restore a separate project with new IDs, disabled schedules and agent permissions off. Rules, conversations, graph notes, skills, workflow templates and mission history travel with it. Verify evidence again. Back up your actual project files separately. |
| Community → Bridges | Follow Bridges/README.md or Bridges/Office/README.md. Export selected app context, review a .relay.json file and add chosen information to a draft. The optional scripts and Windows helper require manual setup. Exports are plain text. |
| Community → Deployment | Review one-time permission changes and estimated budgets before applying a template. Export a local review tied to this build. The checklist records your own decisions and does not provide code signing or continuous policy enforcement. |

Sandbox keeps separate text copies in the local workspace. It does not isolate processes or build a whole project. Checks include JSON and XML parsing, phrase checks and standalone C# compilation with a local .NET 11 SDK. The sandbox never executes candidate code. Keep secrets out of prompts, trial files and exports. Portable backups omit trials, evidence, account credentials, file bindings, attachments, team settings and installed extensions. Free text in a backup can still contain private information.

The phone companion also shows mission progress. Pause and stop controls require PC authorisation. Evidence approval stays on the PC. No hosted worker service or native mobile installation is included.

## Run a mission

1. Open **Mission Control → Missions**. Enter a clear objective with any necessary constraints. Try “Design an inventory feature for a single-player game, outline the implementation and identify three acceptance tests.”
2. Choose the lead. **In sequence** suits single-slot local models. **Parallel** allows up to four independent assignments at a time. **Director proposes steps** asks the lead to draft up to eight assignments and pauses for review. Unknown roles become temporary text specialists with the lead's connection and budget. Invalid plans leave the standard assignments available for review.
3. Drag a team member onto a waiting assignment. Use its pencil to change the brief, model or dependencies. Choose **Run next step** to inspect the plan before continuing or run the full mission. Cloud model calls wait for individual approval. Use **Redirect** to change the brief for remaining work.
4. Open a step to inspect its conversation or use its save icon. The task's **Output** tab can preview a project text change before you save it. The mission report records the filenames saved from linked assignments. Agents generate proposals. For changes to files or desktop controls, review and approve the action on the PC.
5. **Pause after step** finishes work in progress. **Stop now** requests cancellation. **Retry** resets a failed step. Rerunning a completed step also resets its dependants while retaining the earlier conversations. Reassign or change the connection before resuming.

## Agent management and meetings

- **People** manages portraits, job titles, preferred connections, working hours, memory and estimated monthly allowances. Matching start and end hours mean all day. Agent memory travels with the agent's requests. Use **Role & access** for permissions and reporting lines.
- **Adaptive selection** is opt-in. It ranks assigned, configured or previously successful connections using task category, ratings, failure history, speed, configured costs and available memory from the last benchmark. Manual Compute rules take priority in regular chat. Vision uses its configured route. Every cloud task request still requires approval.
- **Local standby** can retry a failed cloud text request on a designated local teammate before any output arrives. The original prompt, supplied memory and history go to that local agent. A declined transfer, partial output, image or cancellation does not trigger it. Provider errors vary. Use manual reassignment when required.
- Right-click an assistant reply to ask for a **Second opinion** or record feedback. **People → Coach** proposes a memory change using recent feedback. Review and edit it before saving.
- **Meetings** uses turn-taking and records minutes. Choose a chair, enable the team in agent settings and optionally turn on spoken replies. Assign voices in **Settings → Live controls**. Use a typed or dictated follow-up to reopen discussion before regenerating minutes. This uses separate model and speech turns.

## Night shift

Pick local agents, create the brief and choose **Run now** or **Schedule**. A scheduled shift runs once while RelayDesk remains open and the PC is awake. A restart disarms it. Use **Morning report** to save contributions, test output and blockers. Gaming mode and a paused queue can defer work. The emergency shortcut is **Ctrl + Alt + F12**.

An optional **Add .NET test** step runs a user-selected C# test project with the installed .NET SDK, using dotnet test with restore disabled. The lead needs Files and Terminal access without a subfolder restriction. Approve only trusted code. Build scripts and tests run as your Windows user and can use files and the network. RelayDesk checks the selected project file at launch. It cannot verify changes to every dependency. Output is shortened and included in the local brief. A zero process exit alone does not establish test coverage.

## Project, Tools and Community

| Page | What to try |
| --- | --- |
| Project → Graph | Explore links across tasks, missions, people and memory. Pin a note, screenshot or project file. Choose exactly what to add to a draft. |
| Project → Timeline | Capture a folder snapshot. Compare and restore up to 24 selected supported text files in one review. A changed file requires a new preview. Files outside the captured set, binary assets and application state need their own backups. |
| Tools → Overlay | Press Ctrl + Alt + Space for the floating assistant. Explicitly read clipboard text or select a window region for review. Choose per-agent displays. |
| Tools → Models | Measure free RAM, VRAM and memory copy speed. Suggestions are estimates. Use a running local Ollama service on port 11434 to pull a model. Cancelling may leave partial downloads. |
| Tools → Subscriptions | Check limits and usage where the provider reports them. Other connections link to provider dashboards. |
| Tools → Privacy | Inspect grants and recent cloud task approvals. Before sending, inspect the instructions, conversation and image. The log stores decision metadata. Other external programs can add their own context. |
| Community → Team | Open a passphrase-protected shared folder, sync reviewed task revisions, post updates or publish an agent to the private market. See SDK/TeamGuide.md for trust and sharing limits. |
| Community → Extensions | Review and run data-only forms. Build a JSON extension with SDK/PluginSDK.md and the example. Extensions cannot execute arbitrary native code. |

The team folder uses your chosen file-sharing service and manual sync. Team names are self-reported. No public marketplace, hosted accounts, billing backend or public deployment is included.

## Ways to run a task

| Mode | Behaviour |
| --- | --- |
| Single | Select an agent. Its answer goes into the conversation and Output. |
| In order | Each participating agent receives earlier replies. Start here on a single-slot server. |
| Parallel | Agents answer the same request independently. The provider can still queue work. |
| Council | Independent answers are compared by the lead in an extra call. |
| Director | Select the lead before switching on Team. The lead makes a plan, its direct reports work from it and the lead synthesises the result. Independent agents step in when there are no direct reports. |

**Final review** adds a check by the last eligible team member in single, parallel and ordered modes. Each call consumes model capacity. Review is an AI assessment. It cannot establish that a test really ran without evidence. **Redirect remaining steps** changes later phases and becomes a follow-up draft if the last phase has started. Stop cancels requests.

**Output** lets you copy, save, remember, create a skill, hand off a reply or apply a reviewed text change to your project. **Ctrl + N** starts a new task. **Ctrl + comma** opens Settings. **Esc** returns. **Enter** sends and **Shift + Enter** inserts a line break.

## Other Mission Control pages

- **Board** organises tasks, bugs, decisions, research and milestones. Edit cards with the pencil. The activity list records agent steps. Interrupted turns return to Review with the draft available for manual retry.
- **Memory** holds manually curated project notes and standing instructions. Starting another task in this project keeps its memory. Starting a new project creates separate memory, tasks, agents and plans. Host credentials and machine preferences are shared by the Windows user.
- **Files** binds a chosen local folder. Use **Folder access** to restrict an agent to an existing subfolder. Select text to preview, edit or add to your draft. Review a diff before saving. **History** compares and restores individual checkpoints. Replacing a text file through this editor creates a checkpoint first. Folder snapshots cover up to 1,000 supported UTF-8 files of at most 1 MB each and 32 MB in total. Binary assets, links, hidden and generated files are excluded. External editor changes need a separate snapshot. Keep normal version control and backups, particularly for Unreal assets.
- **Apps** opens selected files in a located VS Code, Visual Studio, Unreal Editor, Blender, Photoshop or Excel installation. **Inspect locally** reads supported metadata from project files, workbooks, uncompressed Blender files and Photoshop documents. These integrations use editor launches, file metadata and reviewed screen assistance. No editor plugins are installed. User-initiated PowerShell and local Streamable HTTP MCP tools require corresponding access. Restricted folder users cannot use these to leave their folder. External applications have their own permissions.
- **Queue** runs pre-approved text prompts against local models while RelayDesk stays open. Run once, hourly, daily, weekly or when the modification time of a selected file changes. A change trigger does not read or send the file itself. Missed periodic runs catch up once. One schedule runs at a time. The queue waits for active work, respects gaming mode, blocks remote routing and never approves input. **Morning report** includes the last 24 hours of scheduled work.
- **Exchange** includes five bundled packs. Review, import and export JSON locally. A skill starts an editable draft. Workflow files do not carry host secrets, access grants or task history. Inspect the free text yourself before sharing. There is no public marketplace service.
- **Compute** shows Windows CPU and RAM plus NVIDIA counters when the driver exposes them. Gaming mode checks full-screen Direct3D or named processes before new local work. In-flight requests continue. Load or unload an installed Ollama model, or supply a trusted llama-server.exe, GGUF and optional vision projector. The single-slot server can stop after idle time. The app only manages the server it starts. A provider's model quantisation is determined by its model file.
- **Companion** is a temporary mobile-friendly web page served from the PC. Use loopback to test on the PC, or select a private IP on a trusted network. Compare the temporary certificate's SHA-256 fingerprint before typing the pairing code. If the browser cannot verify it, stop. Confirm the requesting IP on the PC. The code expires in ten minutes and the paired session lasts one hour. Reloading the phone page loses its token. End the session and pair again. No port forwarding, cloud relay or firewall changes are needed or made by the app.

A paired device sees task status and names, can send drafts, stop tasks and mark eligible items reviewed. Optional reply sharing includes up to 2,200 characters per task. You can authorise one extra local run per selected schedule during pairing. Changing its prompt, roster or memory invalidates approval. Desktop actions always need review on the PC. Switching projects, entering Private mode or invoking emergency stop ends the session. This is a browser companion, not a separately published mobile app.

## Models, subscriptions and privacy

Use **Settings → Accounts → Add an account** to keep an existing connection when changing providers or login methods. **Save connection** adds it to the list. **Save & use** assigns it to the current agent. Use **Settings → Agents** to change assignments and review Cloud permission for each agent. Editing one saved connection affects all agents that use it, including agents in other projects.

| Provider | How to connect | Model and usage information |
| --- | --- | --- |
| ChatGPT | Continue with ChatGPT and authorise plan access, sign in through Codex CLI or enter an OpenAI API key | Direct plan models and Manage usage, Codex model list and reported limits, or API models and dashboard |
| Claude | Sign in through Claude Code or enter an Anthropic API key | CLI default, alias or model ID, API catalogue and dashboard |
| Google Gemini | Sign in to Antigravity CLI with Google or enter a Gemini API key | Models and available CLI quota information, or API dashboard |
| Grok | Sign in through Grok Build or enter a Grok API key | Model list where available and account dashboard |
| OpenRouter | Approve a new key in your browser or paste an existing key | Account-filtered model list and reported key usage |
| DeepSeek | API key | Models and reported balance |
| Fireworks AI | API key | Models and dashboard |
| Bionic and Ollama | Local server | Loaded or available local model IDs |
| Custom API | OpenAI-compatible HTTPS address with an optional key | Model list if supported, or a manual ID |

**Sign-in and installation**

- Use a separate connection for each direct ChatGPT account or API key. CLI profiles for the same provider share the CLI's Windows session. Switching or signing out can affect other apps. CLI requests use text only. Choose an image-capable model on a direct or API connection for screenshots.
- Missing tools have an **Install CLI** action. Review the named package and confirm before installation. Codex, Claude Code and Google Antigravity use Windows Package Manager. If it is missing, choose **Get App Installer**, complete setup and **Refresh**. Grok installs the verified Windows CLI in the current user's RelayDesk tools folder. Older CLI versions may lack required options. **Setup guide** opens the provider's instructions.
- After installation, use **Sign in** and follow the provider window. Already signed in? Use **Check connection**. A status with a time is a recent observation. A model listing alone cannot establish that a particular model will accept requests. A provider may require a paid account or separately billed API credits. A failed sign-in never switches your request to another paid provider.
- CLI tools run as external programs under your Windows account. RelayDesk requests limited access and uses a temporary working directory. The provider's policies and locally installed hooks can still apply. Only use tools and Windows profiles you trust.
- The ChatGPT plan connection uses a browser and a temporary loopback callback. RelayDesk protects its session with Windows DPAPI and requests renewal when supported. Sign out in **Manage**. OpenRouter browser authorisation creates a key, which you can revoke on OpenRouter. Forgetting an API key removes the active local copy. Keep backups protected and revoke unwanted keys with their provider.
- **Find local servers** queries the model lists on loopback ports 1235, 11434, 1234, 8080 and the configured llama.cpp port. No local CLI, sign-in or network-wide discovery is needed. A blank local model uses the first available on-device ID. For a single-slot local server use **In order**.

**Distribution** — This preview runs on the user's PC. Before offering ChatGPT plan usage in a paid or remotely hosted app, follow [OpenAI's process](https://developers.openai.com/siwc/token-sharing-open-source). Review provider terms, sign a production build and complete live account and installer testing before public release.

**Compute → Routing** supports routine, complex and image rules. Select a separate local fallback to retry a local connection failure once if no text arrived. Failed local runs do not automatically escalate to the cloud. **Usage & limits** uses estimated tokens and rates you enter in GBP. Daily and monthly gates reserve the expected cost before sending. They are not provider-enforced billing caps. Image costs are approximate. Speech and external applications are billed separately. Use provider limits as well.

Each request can include agent instructions, project rules and enabled memory, task brief, up to 48,000 recent conversation characters and up to 18,000 characters of earlier work from the current run. An image goes to the selected model for that turn. Window control requires one agent with permission. Regular cloud calls require PC confirmation. Shared conversations and deliberate clipboard, attachment or export actions are separate from file browser restrictions. Avoid pasting secrets.

Local state lives in %LOCALAPPDATA%\RelayDesk. Workspace JSON, drafts, prompts, file checkpoints, recovered content and task replies are readable under your account. Saved API keys use Windows DPAPI. Image attachments stay in memory, though replies may describe them. Private mode blocks new external model requests and disables companion and cloud speech features. It does not firewall other applications or check how an independently installed local server processes requests.

## Voice and visual control

**Ctrl + Alt + F12** requests emergency stop, pauses schedules and ends companion, listening and preview sessions. Check **Settings → Live controls** for successful system-wide registration. If another application owns the shortcut, focus RelayDesk first. Input already delivered and external apps are unaffected.

- The microphone dictates one phrase. The phone button starts a 30-minute Windows speech session with a single agent. The initial wake phrase is **Astra**. Hands-free sending and background listening are optional. Click the phone while speech is playing to interrupt. Use the stop button to end playback and listening.
- **Live controls** assigns voices and allowed processes per agent. Optional OpenAI Realtime playback requests confirmation before sending reply text. Voices are AI-generated. Creating a custom voice requires an eligible account and separate speaker-consent and sample recordings from the same consenting adult. Nothing is enrolled by default.
- **Desktop** lists restored windows by monitor and searches Windows Start. Capture one window and mark up or cover sensitive areas. Review every frame before sending it to a vision model. Live preview lasts up to 15 minutes and keeps up to four changed frames for comparison. Guided runs prepare the next frame after each approved step. Check target, coordinates and current screen before approval. The model can misunderstand a picture.
- Teach records approved clicks and supported keys, up to 20 steps. Typed content is excluded from saved routines. Replay presents actions for approval. It never records global keyboard input. Secure desktops, elevated apps, games and GPU surfaces can block capture or input.

## Release engineering

The source repository includes **ReleaseKit** with PowerShell preflight and optional signing instructions. Local builds are unsigned. No key or publisher identity is included. Run the script in preflight mode to inspect the four runtime files without signing. Treat example names, paths and figures in the kit as placeholders.


The source folder is a standalone .NET 11 WPF project. From that folder with the .NET 11 SDK installed, run the following commands.

~~~powershell
dotnet build -c Release
dotnet .\bin\Release\net11.0-windows\RelayDesk.dll --self-test
~~~

Use a fresh working folder for test output. The test opens an invisible window, writes PNGs and a log, samples hardware, and uses a temporary local HTTP model fixture and loopback HTTPS companion. It never contacts a real AI provider or drives another application. The test output directory contains results and UI renders with synthetic tasks. Test credentials and local workspace files are excluded from the ZIP.

The launcher uses the Windows .NET Framework compiler. Run these commands from the separate setup-source folder in Windows PowerShell.

~~~powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /out:RelayDeskSetup.exe .\RelayDeskSetup.cs
~~~

**Install** also supports opt-in signed local release checks. Pin a public key from an independent trusted source. The channel contains RelayDesk.zip with the four runtime files at its root, release.json with exactly app, version, publisher and sha256, and release.sig with the raw 64-byte IEEE P1363 ECDSA P-256 SHA-256 signature over the exact UTF-8 manifest bytes. The app name must be RelayDesk. Installation requires confirmation. No signing key, public update feed, hosted identity service or billing system is bundled.

### Test boundaries

The tests use disposable account data and a local model fixture. They cover account editors, installer arguments, model selection, agent assignment, routing, mission dependencies, retry, meeting order, night approvals, recovery, shared-room revisions, data-only extensions, model download parsing and interface rendering. A passing test against a fixture does not certify a provider or installer. Live cloud sign-ins, installation on a clean PC, paid inference, real model downloads and servers, voice devices, real desktop control, cross-PC sync, physical phones and installed updates still need hands-on validation. Do not distribute this unsigned preview as a public release.
