"""Blender add-on. Select objects and use File > Export > RelayDesk snapshot."""
bl_info = {
    "name": "RelayDesk snapshot",
    "description": "Export selected object metadata to a new local JSON file",
    "author": "RelayDesk",
    "version": (1, 0, 0),
    "blender": (4, 0, 0),
    "location": "File > Export",
    "category": "Import-Export",
}
import bpy
from bpy_extras.io_utils import ExportHelper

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


def snapshot(context):
    objects = list(context.selected_objects)
    if not objects:
        raise ValueError("Select at least one object.")
    rows = []
    for obj in objects[:160]:
        size = ", ".join(format(n, ".4g") for n in obj.dimensions)
        rows.append(f"{obj.name[:120]} | {obj.type} | dimensions ({size}) | {len(obj.modifiers)} modifiers")
    return {
        "app": "Blender",
        "title": context.scene.name[:100] or "Blender scene",
        "summary": f"{len(objects)} selected objects. Showing {len(rows)}. Dimensions use scene units.",
        "items": rows,
    }


class RELAYDESK_OT_snapshot(bpy.types.Operator, ExportHelper):
    bl_idname = "export_scene.relaydesk_snapshot"
    bl_label = "Export RelayDesk snapshot"
    filename_ext = ".relay.json"
    filter_glob: bpy.props.StringProperty(default="*.relay.json", options={"HIDDEN"})

    def execute(self, context):
        try:
            write_snapshot(bpy.path.abspath(self.filepath), snapshot(context))
        except FileExistsError:
            self.report({"ERROR"}, "Choose a new filename to keep the existing file.")
            return {"CANCELLED"}
        except Exception as err:
            self.report({"ERROR"}, str(err))
            return {"CANCELLED"}
        self.report({"INFO"}, "RelayDesk snapshot saved")
        return {"FINISHED"}


def menu(self, context):
    self.layout.operator(RELAYDESK_OT_snapshot.bl_idname, text="RelayDesk snapshot (.relay.json)")


def register():
    bpy.utils.register_class(RELAYDESK_OT_snapshot)
    bpy.types.TOPBAR_MT_file_export.append(menu)


def unregister():
    bpy.types.TOPBAR_MT_file_export.remove(menu)
    bpy.utils.unregister_class(RELAYDESK_OT_snapshot)


if __name__ == "__main__":
    register()
