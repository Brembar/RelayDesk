-- Standalone smoke test for stock Lua. No OBS host, user scene or real destination.
local callback, data, released
local test = {
    obslua = {
        obs_frontend_get_current_scene = function() return "fixture" end,
        obs_source_get_name = function() return 'Stage "A"' end,
        obs_source_release = function() released = true end,
        obs_properties_create = function() return {} end,
        obs_properties_add_path = function() end,
        obs_properties_add_button = function(p,id,label,fn) callback=fn end,
        obs_data_get_string = function() return "example.relay.json" end
    },
    io = {open = function(target,mode)
        assert(target=="example.relay.json")
        if mode=="rb" then return nil end
        return {write=function(_,s) data=s; return true end, close=function() end}
    end},
    print = function() end
}
local fn
if setfenv then fn=assert(loadfile("OBS.lua"));setfenv(fn,test)
else fn=assert(loadfile("OBS.lua","t",test)) end
fn()
test.script_properties()
test.script_update({})
assert(not data and not released)
callback()
assert(released and data == '{"app":"OBS Studio","title":"Current scene","summary":"Program scene at export","items":["Stage \\"A\\""]}')
print("PASS    OBS mock scene metadata, escaping and manual trigger")
