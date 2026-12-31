"""RelayDesk Studio. Install as Blender add-on or run manually in Unreal Editor."""
bl_info = {
    "name": "RelayDesk Studio", "author": "RelayDesk", "version": (3, 0, 0),
    "blender": (4, 0, 0), "category": "Import-Export",
    "location": "File > Import or Export",
    "description": "Review a blockout, create new objects or audit a selection",
}
import json
import math
import os
import re
import unicodedata
from pathlib import Path


def unique(pairs):
    out = dict(pairs)
    if len(out) != len(pairs):
        raise ValueError("Duplicate JSON key.")
    return out


def vector(value, lo, hi):
    if not isinstance(value, list) or len(value) != 3 or not all(
            type(x) in (int, float) and lo <= x <= hi for x in value):
        raise ValueError("Invalid XYZ vector.")
    return value


def plan(raw):
    if len(raw) > 32000:
        raise ValueError("Plan exceeds 32 KB.")
    data = json.loads(raw.decode("utf-8-sig"), object_pairs_hook=unique)
    if (not isinstance(data, dict) or set(data) != {"format", "pieces"}
            or data["format"] != "RelayDesk.Scene.1"
            or not isinstance(data["pieces"], list) or not 1 <= len(data["pieces"]) <= 24):
        raise ValueError("Expected a scene with 1 to 24 items.")
    names = set()
    for piece in data["pieces"]:
        if not isinstance(piece, dict) or piece.get("kind") not in ("box", "camera"):
            raise ValueError("Expected a box or camera.")
        box = piece["kind"] == "box"
        if set(piece) != {"kind", "at", "name", "size" if box else "aim"}:
            raise ValueError("Unexpected scene fields.")
        name = piece["name"]
        if (not isinstance(name, str) or not re.fullmatch(r"[A-Za-z0-9 _-]{1,32}", name)
                or name.strip() != name or name.lower() in names):
            raise ValueError("Invalid or duplicate item name.")
        names.add(name.lower())
        origin = vector(piece["at"], -2000, 2000)
        if box:
            vector(piece["size"], .02, 300)
        elif math.dist(origin, vector(piece["aim"], -2000, 2000)) < .1:
            raise ValueError("Camera target is too close.")
    return data["pieces"]


def local(path):
    p = Path(path)
    if not p.is_absolute() or str(p).startswith(("\\", "//")) or ":" in str(p)[len(p.drive):]:
        raise ValueError("Choose a regular local file.")
    for item in (p, *p.parents):
        if item.is_symlink() or (item.exists() and getattr(item.stat(), "st_file_attributes", 0) & 1024):
            raise ValueError("Links are excluded.")
    if os.name == "nt":
        import ctypes
        if ctypes.windll.kernel32.GetDriveTypeW(str(p.anchor)) != 3:
            raise ValueError("Choose a fixed local drive.")
    return p


def read(path):
    src = local(path)
    if src.suffix.lower() != ".json" or not src.is_file():
        raise ValueError("Choose a JSON file.")
    with src.open("rb") as f:
        return plan(f.read(32001))


def preview(pieces):
    def xyz(v):
        return ", ".join(f"{x:.4g}" for x in v)
    yield "New objects only    /    positions in metres"
    for item in pieces:
        what = "size" if item["kind"] == "box" else "aim"
        yield f"{item['name']}   {item['kind']} ({xyz(item['at'])})   {what} ({xyz(item[what])})"


def unit(name, kind, centre, size, collision="Unknown", triangles=None):
    label = "".join(x for x in str(name) if unicodedata.category(x)[0] != "C").strip()[:64]
    return dict(name=label or "Unnamed", kind=kind,
                at=vector(centre, -1e7, 1e7), size=vector(size, 0, 1e7),
                collision=collision, triangles=triangles)


def write(path, source, items):
    if not 1 <= len(items) <= 200:
        raise ValueError("Select 1 to 200 objects.")
    if not path.lower().endswith(".audit.json"):
        path += ".audit.json"
    payload = json.dumps(dict(format="RelayDesk.Audit.1", source=source, objects=items),
                         ensure_ascii=False, allow_nan=False).encode()
    if len(payload) > 200000:
        raise ValueError("Reduce the selection below 200 KB.")
    with local(path).open("xb") as out:
        out.write(payload)


def blender_blockout(bpy, context, pieces):
    from mathutils import Vector
    if context.mode != "OBJECT":
        raise ValueError("Use Object mode.")
    scale = context.scene.unit_settings.scale_length

    def point(pos):
        x, y, z = pos
        return Vector((x / scale, -y / scale, z / scale))

    wanted = bpy.data.collections.new("RelayDesk Blockout")
    assets, objects = [], []
    try:
        context.scene.collection.children.link(wanted)
        for item in pieces:
            name = "RD " + item["name"]
            if item["kind"] == "box":
                mesh = bpy.data.meshes.new(name)
                assets.append((bpy.data.meshes, mesh))
                x, y, z = (n / (2 * scale) for n in item["size"])
                mesh.from_pydata([(-x,-y,-z),(x,-y,-z),(x,y,-z),(-x,y,-z),
                                  (-x,-y,z),(x,-y,z),(x,y,z),(-x,y,z)], [],
                                 [(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)])
                mesh.update()
                obj = bpy.data.objects.new(name, mesh)
            else:
                camera = bpy.data.cameras.new(name)
                assets.append((bpy.data.cameras, camera))
                obj = bpy.data.objects.new(name, camera)
            objects.append(obj)
            obj.location = point(item["at"])
            if item["kind"] == "camera":
                obj.rotation_euler = (point(item["aim"]) - obj.location).to_track_quat("-Z", "Y").to_euler()
            wanted.objects.link(obj)
    except Exception:
        for obj in reversed(objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        for library, data in assets:
            if not data.users:
                library.remove(data)
        bpy.data.collections.remove(wanted)
        raise


def blender_audit(context):
    from mathutils import Vector
    objects = list(context.selected_objects)
    if not 1 <= len(objects) <= 200:
        raise ValueError("Select 1 to 200 objects.")
    out = []
    scale = context.scene.unit_settings.scale_length
    for obj in objects:
        kind = {"CAMERA": "Camera", "MESH": "Mesh"}.get(obj.type, "Other")
        tris = None
        centre = list(obj.matrix_world.translation * scale)
        size = [0, 0, 0]
        if kind == "Mesh":
            tris = len(obj.data.loop_triangles)
            corners = [obj.matrix_world @ Vector(v) for v in obj.bound_box]
            axes = list(zip(*corners))
            centre = [(max(a) + min(a)) * .5 * scale for a in axes]
            size = [(max(a) - min(a)) * scale for a in axes]
        centre[1] *= -1
        out.append(unit(obj.name, kind, centre, size, triangles=tris))
    return out


def ue_blockout(ue, subsystem, pieces):
    def pos(v):
        return ue.Vector(*(x * 100 for x in v))

    cube = None
    if any(x["kind"] == "box" for x in pieces):
        cube = ue.load_asset("/Engine/BasicShapes/Cube.Cube")
        if not cube:
            raise ValueError("Engine cube unavailable.")
    previous = list(subsystem.get_selected_level_actors())
    made = []
    with ue.ScopedEditorTransaction("Add RelayDesk blockout"):
        try:
            for item in pieces:
                origin = pos(item["at"])
                if item["kind"] == "camera":
                    angle = ue.MathLibrary.find_look_at_rotation(origin, pos(item["aim"]))
                    actor = subsystem.spawn_actor_from_class(ue.CineCameraActor, origin, angle)
                else:
                    actor = subsystem.spawn_actor_from_object(cube, origin, ue.Rotator())
                if not actor:
                    raise ValueError("Creation failed. Check level permissions.")
                made.append(actor)
                if item["kind"] == "box":
                    actor.set_actor_scale3d(ue.Vector(*item["size"]))
                actor.set_actor_label("RD " + item["name"])
        except Exception:
            for actor in reversed(made):
                if not subsystem.destroy_actor(actor):
                    ue.log_error("Review the level. An added actor could not be removed.")
            raise
        finally:
            subsystem.set_selected_level_actors(previous)


def ue_audit(ue, subsystem):
    actors = list(subsystem.get_selected_level_actors())
    if not 1 <= len(actors) <= 200:
        raise ValueError("Select 1 to 200 level actors.")
    result = []
    for actor in actors:
        kind = "Mesh" if isinstance(actor, ue.StaticMeshActor) else (
            "Camera" if isinstance(actor, ue.CameraActor) else "Other")
        centre, extent = actor.get_actor_bounds(False)
        status = ("Enabled" if actor.get_actor_enable_collision() else "Off") if kind == "Mesh" else "Unknown"
        result.append(unit(actor.get_actor_label(), kind,
                           [centre.x / 100, centre.y / 100, centre.z / 100],
                           [extent.x / 50, extent.y / 50, extent.z / 50], status))
    return result


def choose(saving):
    import ctypes as c
    from ctypes import wintypes as w
    class Options(c.Structure):
        _fields_ = [
            ("size", w.DWORD), ("owner", w.HWND), ("instance", w.HINSTANCE),
            ("filter", w.LPCWSTR), ("custom", w.LPWSTR), ("customSize", w.DWORD),
            ("idx", w.DWORD), ("file", w.LPWSTR), ("count", w.DWORD),
            ("name", w.LPWSTR), ("len", w.DWORD), ("directory", w.LPCWSTR),
            ("caption", w.LPCWSTR), ("flags", w.DWORD), ("offset", w.WORD),
            ("extOffset", w.WORD), ("ext", w.LPCWSTR), ("data", c.c_void_p),
            ("hook", c.c_void_p), ("template", w.LPCWSTR), ("reserved", c.c_void_p),
            ("reserved2", w.DWORD), ("flagsEx", w.DWORD)]
    api = c.WinDLL("comdlg32")
    dialog = api.GetSaveFileNameW if saving else api.GetOpenFileNameW
    dialog.argtypes, dialog.restype = [c.POINTER(Options)], w.BOOL
    fname = c.create_unicode_buffer("Selection.audit.json" if saving else "", 32768)
    o = Options()
    o.size = c.sizeof(o)
    foreground = c.WinDLL("user32").GetForegroundWindow
    foreground.restype = w.HWND
    o.owner = foreground()
    o.filter = "Studio JSON\0*.json\0\0"
    o.idx, o.file, o.count = 1, c.cast(fname, w.LPWSTR), len(fname)
    o.caption = "Export selection to a new file" if saving else "Review a scene"
    o.flags = 0x80000 | 0x800 | 0x8 | (0 if saving else 0x1000)
    if dialog(c.byref(o)):
        return fname.value
    if api.CommDlgExtendedError():
        raise OSError("File dialog unavailable.")


def unreal_run(ue):
    def ask(text):
        return ue.EditorDialog.show_message("RelayDesk Studio", text, ue.AppMsgType.YES_NO, ue.AppReturnType.NO) == ue.AppReturnType.YES
    try:
        editor = ue.get_editor_subsystem(ue.UnrealEditorSubsystem)
        if not editor.get_editor_world() or editor.get_game_world():
            raise ValueError("Stop play or simulation and open a level.")
        sub = ue.get_editor_subsystem(ue.EditorActorSubsystem)
        if ask("Review a scene plan for this level?\nChoose No to access selection export instead."):
            path = choose(False)
            if not path:
                return
            pieces = read(path)
            if ask("\n".join(preview(pieces)) + "\n\nAdd these items to the current level?"):
                ue_blockout(ue, sub, pieces)
                ue.log("Blockout added. Inspect the scene before saving.")
        elif ask("Export names, bounds and collision flags for selected actors?"):
            items = ue_audit(ue, sub)
            path = choose(True)
            if path:
                write(path, "Unreal", items)
                ue.log("Selection audit exported.")
    except Exception as err:
        ue.log_error("RelayDesk Studio. " + str(err))


try:
    import bpy
except ImportError:
    bpy = None

if bpy is not None:
    from bpy_extras.io_utils import ImportHelper, ExportHelper

    class RELAYDESK_OT_add_stage(bpy.types.Operator):
        bl_idname = "scene.relaydesk_add_stage"
        bl_label = "Add new blockout objects"
        bl_options = {"UNDO"}
        packet: bpy.props.StringProperty(options={"HIDDEN", "SKIP_SAVE"})

        def invoke(self, context, event):
            return context.window_manager.invoke_props_dialog(self, width=610)

        def draw(self, context):
            for line in preview(plan(self.packet.encode())):
                self.layout.label(text=line)

        def execute(self, context):
            try:
                blender_blockout(bpy, context, plan(self.packet.encode()))
                return {"FINISHED"}
            except Exception as err:
                self.report({"ERROR"}, str(err))
                return {"CANCELLED"}

    class RELAYDESK_OT_review_stage(bpy.types.Operator, ImportHelper):
        bl_idname = "import_scene.relaydesk_stage"
        bl_label = "Review stage"
        filename_ext = ".json"
        filter_glob: bpy.props.StringProperty(default="*.json", options={"HIDDEN"})

        def execute(self, context):
            try:
                pieces = read(bpy.path.abspath(self.filepath))
                data = json.dumps({"format": "RelayDesk.Scene.1", "pieces": pieces})
                bpy.ops.scene.relaydesk_add_stage("INVOKE_DEFAULT", packet=data)
                return {"FINISHED"}
            except Exception as err:
                self.report({"ERROR"}, str(err))
                return {"CANCELLED"}

    class RELAYDESK_OT_audit(bpy.types.Operator, ExportHelper):
        bl_idname = "export_scene.relaydesk_audit"
        bl_label = "Export selection audit"
        filename_ext = ".audit.json"
        filter_glob: bpy.props.StringProperty(default="*.json", options={"HIDDEN"})

        def execute(self, context):
            try:
                write(bpy.path.abspath(self.filepath), "Blender", blender_audit(context))
                return {"FINISHED"}
            except Exception as err:
                self.report({"ERROR"}, str(err))
                return {"CANCELLED"}

    def entry(self, context):
        self.layout.operator(RELAYDESK_OT_review_stage.bl_idname, text="RelayDesk blockout (.json)")

    def audit_entry(self, context):
        self.layout.operator(RELAYDESK_OT_audit.bl_idname, text="RelayDesk selection audit (.json)")

    classes = [RELAYDESK_OT_add_stage, RELAYDESK_OT_review_stage, RELAYDESK_OT_audit]

    def register():
        for cls in classes:
            bpy.utils.register_class(cls)
        bpy.types.TOPBAR_MT_file_import.append(entry)
        bpy.types.TOPBAR_MT_file_export.append(audit_entry)

    def unregister():
        bpy.types.TOPBAR_MT_file_import.remove(entry)
        bpy.types.TOPBAR_MT_file_export.remove(audit_entry)
        for cls in reversed(classes):
            bpy.utils.unregister_class(cls)

    if __name__ == "__main__":
        register()

elif __name__ == "__main__":
    import unreal
    unreal_run(unreal)
