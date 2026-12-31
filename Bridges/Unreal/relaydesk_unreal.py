"""Run manually in Unreal Editor on Windows after selecting level actors."""
import unreal

def write_snapshot(path, data):
    import json
    if not path.lower().endswith(".relay.json"):
        path += ".relay.json"
    blob = json.dumps(data, ensure_ascii=False, indent=2).encode("utf-8")
    if len(blob) > 200000:
        raise ValueError("Snapshot too large. Use a smaller selection.")
    with open(path, "xb") as out:
        out.write(blob)
    return path

def choose_path(stem):
    """Windows Save As dialog. No Tk installation or secondary process required."""
    import ctypes as c
    from ctypes import wintypes as w

    class OpenFileName(c.Structure):
        _fields_ = [
            ("size", w.DWORD), ("owner", w.HWND), ("instance", w.HINSTANCE),
            ("filter", w.LPCWSTR), ("custom", w.LPWSTR), ("customSize", w.DWORD),
            ("filterIndex", w.DWORD), ("file", w.LPWSTR), ("fileSize", w.DWORD),
            ("fileTitle", w.LPWSTR), ("titleSize", w.DWORD), ("directory", w.LPCWSTR),
            ("caption", w.LPCWSTR), ("flags", w.DWORD), ("offset", w.WORD),
            ("extOffset", w.WORD), ("extension", w.LPCWSTR), ("data", c.c_void_p),
            ("hook", c.c_void_p), ("template", w.LPCWSTR), ("reserved", c.c_void_p),
            ("reserved2", w.DWORD), ("flagsEx", w.DWORD),
        ]

    dlg = c.WinDLL("comdlg32")
    save = dlg.GetSaveFileNameW
    save.argtypes = [c.POINTER(OpenFileName)]
    save.restype = w.BOOL
    foreground = c.WinDLL("user32").GetForegroundWindow
    foreground.restype = w.HWND
    buf = c.create_unicode_buffer(stem + ".relay.json", 32768)
    options = OpenFileName()
    options.size = c.sizeof(options)
    options.owner = foreground()
    options.file = c.cast(buf, w.LPWSTR)
    options.fileSize = len(buf)
    options.filter = "RelayDesk snapshot\0*.relay.json\0\0"
    options.filterIndex = 1
    options.caption = "Export a new RelayDesk snapshot"
    options.flags = 0x80000 | 0x800 | 0x8
    if save(c.byref(options)):
        return buf.value
    error = dlg.CommDlgExtendedError()
    if error:
        raise OSError("Save dialog failed (Windows error %s)." % error)
    return None


def snapshot(actors):
    if not actors:
        raise ValueError("Select at least one actor in the level editor.")
    rows = []
    for actor in actors[:150]:
        location = actor.get_actor_location()
        label = actor.get_actor_label()[:110]
        kind = actor.get_class().get_name()[:75]
        rows.append(f"{label} | {kind} | XYZ ({location.x:.1f}, {location.y:.1f}, {location.z:.1f}) cm")
    return {
        "app": "Unreal Editor",
        "title": "Selected level actors",
        "summary": f"{len(actors)} actors selected. Showing {len(rows)} world positions.",
        "items": rows,
    }


def run():
    try:
        subsystem = unreal.get_editor_subsystem(unreal.EditorActorSubsystem)
        data = snapshot(list(subsystem.get_selected_level_actors()))
        path = choose_path("level-actors")
        if path:
            write_snapshot(path, data)
            unreal.log("RelayDesk snapshot saved.")
    except FileExistsError:
        unreal.log_error("Choose a new filename. The existing snapshot was preserved.")
    except Exception as exc:
        unreal.log_error("RelayDesk export failed. " + str(exc))


if __name__ == "__main__":
    run()
