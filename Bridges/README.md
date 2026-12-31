# RelayDesk bridge kit for Windows

These optional adapters let you review app context in RelayDesk without handing over the project file. They operate on demand. Each export writes one new UTF-8 snapshot to a destination you choose. No adapter starts a server, uploads content, executes data from a snapshot or changes the scene.

## First use

1. Install only the adapter you need. The scripts and extension are editable source. Review them before enabling them in an editor.
2. Select the objects or open the document described below. Run the export command. Choose a **new** filename ending in `.relay.json` in a local folder. Avoid synced folders for sensitive projects. Existing files are preserved.
3. In RelayDesk open **Community → Bridges** and choose the saved snapshot. Inspect the details before creating a draft or sharing any text. Names, counts, dimensions and positions can be sensitive. A snapshot describes a moment in time. Export again when the selection changes.
4. When finished, remove snapshots you no longer need. To remove an adapter, disable the Blender add-on or remove just the script or extension folder you installed, then restart the host app.

## Blender

In Preferences → Add-ons choose **Install from Disk** or **Install**, depending on your Blender version. Select `Blender/relaydesk_blender.py` and enable **RelayDesk snapshot**. Select objects and choose **File → Export → RelayDesk snapshot**. In versions that support legacy add-ons, you can also load the script in Blender's Text Editor and run it once for the current session. The snapshot includes the scene name and up to 160 selected objects with types, dimensions and modifier counts.

## Unreal Editor

Enable the **Python Editor Script Plugin** in the project and restart if prompted. Select actors in the level editor. Choose **Tools → Execute Python Script** or the Python script command in your version of the editor, then pick `Unreal/relaydesk_unreal.py`. The dialog saves up to 150 actor labels, class names and positions. The Output Log reports success or errors. This utility runs in the Windows editor only.

## Unity

Copy `Unity/RelayDeskSnapshot.cs` into the project's `Assets/Editor` folder. Wait for Unity to compile, select GameObjects, then choose **Tools → RelayDesk → Export selection**. The snapshot contains names, positions, active states and layer numbers for up to 150 objects. Save outside Assets to avoid importing the snapshot as a project asset. Unity may generate a companion .meta file beside the installed script.

## Visual Studio Code

Use desktop VS Code with the default profile. Close VS Code and copy the entire `VSCode` folder as `%USERPROFILE%\.vscode\extensions\relaydesk.selection-export-1.0.0`. Confirm that package.json and extension.js are directly inside that folder. Restart VS Code. Open a text file, make a selection and run **RelayDesk: Export Selection Metadata** from the Command Palette. It exports the file's basename, language, line count, unsaved status and up to 150 selection ranges. Source text and full paths are excluded. Custom profiles, portable installations and managed environments may use a different extension directory.

## DaVinci Resolve

Requires a Resolve edition with Python scripting support and a compatible Python 3 installation. Copy `Resolve/RelayDesk.py` into `%APPDATA%\Blackmagic Design\DaVinci Resolve\Support\Fusion\Scripts\Utility` for the current user. Restart Resolve. Open a timeline and run **Workspace → Scripts → RelayDesk**. Check the console for status. The script exports timeline name, track count and up to 150 video or audio items by name, starting frame and duration. It needs the active Resolve scripting context or a configured local DaVinciResolveScript module. Remote scripting is unnecessary.

## Format and limits

A snapshot is a JSON object with app, title, summary and items. The adapter refuses files above 200,000 UTF-8 bytes. Large selections are sampled in host order. Treat extracted text as untrusted input even if it came from a familiar app.

~~~json
{
  "app": "Blender",
  "title": "Sample scene",
  "summary": "One selected object",
  "items": ["Cube | MESH | dimensions (2, 2, 2) | 0 modifiers"]
}
~~~

The three Python scripts passed syntax and example-data tests. The VS Code extension passed a JavaScript syntax check and a synthetic selection test. The Unity script compiled and exported a fixture using a stand-in editor API. Live editor loading, native dialogs and version-specific behaviour remain to be tested in your installed apps.
