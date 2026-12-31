-- OBS Studio > Tools > Scripts. Only a deliberate button press reads the scene name.
local obs = obslua
local destination = ""
function script_description()
    return "Save the current program scene name only. Choose a new file, then press Export."
end
function script_update(settings)
    destination = obs.obs_data_get_string(settings, "destination")
end
local function export_scene()
    if destination == "" then print("Choose an export file first."); return false end
    local target = destination
    if not target:lower():match("%.relay%.json$") then target = target .. ".relay.json" end
    local existing = io.open(target, "rb")
    if existing then existing:close(); print("Choose an unused file name."); return false end
    local scene = obs.obs_frontend_get_current_scene()
    if not scene then print("No scene available."); return false end
    local name = obs.obs_source_get_name(scene)
    obs.obs_source_release(scene)
    if not name or #name > 1500 then print("Unsupported scene name."); return false end
    local clean = name:gsub("%c"," "):gsub("\\","\\\\"):gsub('"','\\"')
    local data = '{"app":"OBS Studio","title":"Current scene","summary":"Program scene at export","items":["'..clean..'"]}'
    if #data > 200000 then print("Export too large."); return false end
    local output = io.open(target, "wb")
    if not output then print("Destination unavailable."); return false end
    local ok = output:write(data)
    output:close()
    if ok then print("RelayDesk file saved.") else print("Export failed.") end
    return false
end
function script_properties()
    local props = obs.obs_properties_create()
    obs.obs_properties_add_path(props,"destination","New export file",obs.OBS_PATH_FILE_SAVE,"JSON (*.relay.json)",nil)
    obs.obs_properties_add_button(props,"export","Export current scene name",export_scene)
    return props
end
