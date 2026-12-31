"""DaVinci Resolve Windows utility. Export a timeline inventory on request."""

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


def snapshot(timeline):
    if not timeline:
        raise ValueError("Open a timeline first.")
    items = []
    tracks = 0
    for kind in ("video", "audio"):
        tracks += timeline.GetTrackCount(kind)
        for index in range(1, timeline.GetTrackCount(kind) + 1):
            if len(items) >= 150:
                break
            clips = timeline.GetItemListInTrack(kind, index) or []
            for clip in clips[:150-len(items)]:
                name = str(clip.GetName())[:135]
                items.append(f"{kind} {index} | {name} | start {clip.GetStart()} | {clip.GetDuration()} frames")
    return {
        "app": "DaVinci Resolve",
        "title": str(timeline.GetName())[:100] or "Current timeline",
        "summary": f"{tracks} audio and video tracks. Showing up to 150 items in track order, video first.",
        "items": items,
    }


def run():
    try:
        app = globals().get("resolve")
        if not app:
            import DaVinciResolveScript
            app = DaVinciResolveScript.scriptapp("Resolve")
        project = app.GetProjectManager().GetCurrentProject()
        if not project:
            raise ValueError("Open a Resolve project.")
        data = snapshot(project.GetCurrentTimeline())
        path = choose_path("timeline")
        if path:
            write_snapshot(path, data)
            print("RelayDesk snapshot saved.")
    except FileExistsError:
        print("Choose a new filename. The existing snapshot was preserved.")
    except Exception as exc:
        print("RelayDesk export failed. " + str(exc))


if __name__ == "__main__":
    run()
