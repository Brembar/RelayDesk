# RelayDesk local export tools

These optional helpers produce one-way context files. They have no background listener or account connection. Choose a local destination, review the exported JSON and import it in RelayDesk. Keep sensitive files outside shared folders and review the draft again before sending anything to a cloud provider.

## Windows helper

Build the helper using the commands below or extract the Windows package built by **scripts/Build.ps1**. Open **RelayExport.exe** from the Office bridge folder. The unsigned preview uses x64 Windows and .NET Framework 4.x. Choose the source, review the title, summary and items, then select **Save new .relay.json**. Choose an unused name. All six sources support manual entry.

- **Visual Studio** — Open Tools → External Tools → Add. Name it RelayDesk. Choose the extracted RelayExport.exe as the command. Set arguments to `--vs "$(SolutionFileName)" "$(ItemFileName)$(ItemExt)"`. Run it from Tools while a solution and document are active. Only their names are prefilled. Edit or clear either field before exporting. If macros are unavailable, enter the names manually.
- **Office** — Choose Word, PowerPoint or Excel. Select text or one cell in an open desktop document, then press **Read selection**. Review the document name and text. Only the displayed Excel cell text is included. Multiple open Office processes can expose a different active document, so check the title. If the running instance is unavailable, paste your selection manually.
- **GitHub** — Choose a local Git clone with an ordinary .git directory. The helper reads HEAD and its loose branch reference if available. Packed references can show just the branch name. It does not inspect remotes, diffs, credentials, pull requests or repository contents.
- **Discord** — Paste only messages you can share, one per line. Include a title and short summary. There is no automatic Discord history, sign-in, bot or token access.

## Optional host scripts

- **Photoshop** — With the document open, use File → Scripts → Browse and choose **Photoshop.jsx**. Confirm the displayed document name, dimensions and top-level layer count. Choose a fresh destination. No pixels, file paths or layer names are exported.
- **OBS Studio** — In Tools → Scripts add **OBS.lua**, choose a new local file and press **Export current scene name**. Only the program scene name is saved. Choose another unused path for subsequent exports. Remove the script after use if desired. Recording and streaming controls are untouched.

Files are UTF-8 JSON with app, title, summary and an array of items. Maximums are 128 characters for title, 10,000 for summary, 500 items with 2,000 characters each and 200,000 encoded bytes in total. The Windows form turns line breaks in summaries into spaces. These exports are plain text.

## Developer verification

From this directory on Windows, compile or test the Windows helper using PowerShell.

~~~powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:Microsoft.CSharp.dll /out:RelayExport.exe .\RelayExport.cs
Start-Process -FilePath .\RelayExport.exe -ArgumentList '--self-test' -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -Wait
Get-Content .\export-tests.txt
~~~

The helper's offline checks use synthetic inputs only. Run `node TestPhotoshop.js` or `lua TestOBS.lua` to exercise host-script mocks where available. The Windows helper checks and both host-script mocks passed during development. Live integrations require separate verification.
