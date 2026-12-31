# RelayDesk Studio · 3.0 Desktop

Create a small test scene in Blender or Unreal Editor, inspect the selection and compare performance captures in **Studio → Game tools**. The optional editor script runs when you invoke it. It never opens a project, saves a level or connects to a server. Treat it as code that runs with the editor’s permissions. Review it and try the workflow on a disposable copy first.

## First scene

1. Choose **Generate** to design a room in metres. Change the dimensions or edit the JSON. Thin green lines show planned boxes and amber markers show camera origin and aim. **Ask agent** opens a draft. You can paste a proposed plan into **Edit JSON**. Preview the proposal before saving it locally.
2. Select **Export plan** and choose a new filename on a local fixed drive. Alternatively, load the bundled Example.scene.json. It contains three boxes and one camera. Example.csv contains synthetic timing data.
3. Follow the editor steps below. Review the scene before confirming. Every import adds another copy. Use undo or close the disposable copy without saving if anything looks wrong.
4. Select the created items in your editor and export an audit to a new .audit.json file. Choose **Import audit**, inspect the names and coordinates, then save. The report checks selected meshes for intersecting bounding boxes and very small dimensions. It flags disabled actor collision in Unreal and high base triangle counts in Blender. These checks highlight places to investigate. They cannot prove playability or navigation coverage.
5. **Save report** writes a local text report with measurements and flagged names. **QA draft** creates an unsent task with aggregate figures and test steps. Check the destination before sharing any draft. The plan, saved audit, frame durations and baseline remain in the local project workspace. Exports are plain text.

## Blender

With a new scene open, install relaydesk_studio.py as a legacy add-on via Preferences → Add-ons → Install from Disk and enable **RelayDesk Studio**. Alternatively run it once from the Blender Text Editor for this session. Use Object mode. Choose File → Import → RelayDesk blockout, pick the plan and review the confirmation list. The script adds meshes and cameras in a separate collection and leaves the active camera unchanged. In the Outliner select the new collection's objects, then use File → Export → RelayDesk selection audit. To remove the integration, disable the add-on or restart after running it as a session script.

## Unreal Editor on Windows

Enable the Python Editor Script Plugin, restart the editor if requested and open an editable test map. Stop Play or Simulate. Run relaydesk_studio.py using **Execute Python Script**. Choose Yes for a blockout, select the plan and review the object list. Confirm to add engine cubes and Cine Camera actors in one editor transaction. Inspect the Outliner for labels beginning with RD. To export an audit, select the desired actors and run the script again. Choose No on the first prompt and Yes on the second. Check the Output Log for any errors. If the editor reports partial failure, inspect the new actors and discard the unsaved test map if necessary.

## Repeatable QA pass

In **Test walking route**, set start and goal XY coordinates, player radius and standing height. A blue line runs from the solid start to the hollow goal when there is enough space. The probe uses the largest box footprint as a single flat floor. It traces orthogonal segments around solid boxes at player height, expanding faces by the radius and keeping an extra millimetre around corners. The square footprint is conservative. It can reject a tight turn a circular character might make. If no route appears, check for an obstructed endpoint, a narrow doorway or a low lintel. This geometric check assumes solid surfaces and ignores stairs, jumping, slopes and engine navigation data. Editing or generating a new plan resets the route to defaults.

Choose **Walk through** for an in-app 3D scale preview. Play, pause or click along the slider to inspect a clear route at 90% of standing height. The camera looks ahead towards turns while following the computed path. The menu switches to any authored camera, including when a route is blocked. **Save 4 views** writes a new 1600 × 1000 PNG with four evenly spaced route views. Selecting a camera replaces the last frame with its view. Without a clear route, available camera views repeat to fill four panels. The floor grid, colours and 78-degree field of view are preview aids. The in-app preview never drives your editor or measures game performance.

1. Fix the camera transform, resolution, scalability settings, test hardware and input route. Give the scene time to warm up.
2. In a playable test project walk from the doorway to the plinth, turn, check the walls and return. Repeat the route at least three times. Preserve screenshots from the same camera. Check the floor, entry clearance and collision in the running game.
3. Export durations from your profiler in simple comma-separated form. Use one frame_ms column, decimal points, no embedded commas, 10 to 12,000 positive values and a maximum file size of 1 MB. Other recognised timing headings include Frame Time (ms), frametime_ms, frametime (ms) and MsBetweenPresents.
4. Set the target FPS, **Import CSV**, then **Set baseline**. Change one thing and repeat the same pass. Import the new CSV without replacing the baseline. Mean FPS uses elapsed time. The p95 frame time uses nearest rank. The chart shows the maximum duration in each horizontal group of frames. Amber highlights groups over the selected budget. Keep test conditions and sample windows comparable.
5. Use **Load before** and **Load after** to compare matching PNG or JPEG files up to 12 MB each. Pictures stay on the current page, so do this after importing the timing and audit data. Save the report and keep the original captures with it.

## Data contract and checks

Plans contain 1–24 boxes or cameras and at most 32 KB of UTF-8 JSON. Use the exact fields in Example.scene.json. Each name is unique, 1–32 ASCII letters, digits, spaces, underscores or hyphens. Coordinates use metres, with +X forward, +Y right and +Z up. Box positions are centres. Full dimensions are 0.02–300 m on each axis. Positions and targets stay within 2,000 m of zero per axis. Camera target distance is at least 0.1 m. Blender mirrors Y and accounts for unit scale. Unreal positions use centimetres. Only the standard Unreal Engine cube is used for geometry.

Audits cover 1–200 selected objects and up to 200 KB. World-space bounds can include empty space. Blender triangle counts use base mesh data. Unreal actor-level collision flags do not guarantee collision at the component level. No gameplay bot, remote control or automatic footage capture is included.

Run **python -B test_studio.py** from this folder for offline checks with mock editor APIs. Actual editor loading, dialogs, camera orientation, undo and scene results require live verification with your installed versions.
