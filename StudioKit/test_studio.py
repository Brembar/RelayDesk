"""Run with python -B test_studio.py. Uses synthetic objects only."""
import json
import sys
from contextlib import nullcontext
from pathlib import Path
from types import SimpleNamespace as N
from unittest.mock import Mock
from tempfile import TemporaryDirectory
from unittest import TestCase, main
import relaydesk_studio as studio

source = Path(__file__).resolve().with_name("Example.scene.json")
sample = source.read_bytes()
pieces = studio.plan(sample)


class V(list):
    def __init__(self, *coords):
        super().__init__(coords[0] if len(coords)==1 else coords)
        self.x, self.y, self.z = self

    def __sub__(self, other):
        return V(a - b for a, b in zip(self,other))

    def __mul__(self, k):
        return V(x*k for x in self)

    def to_track_quat(self, forward, up):
        return N(to_euler=lambda: self)


class TestKit(TestCase):
    def test_format(self):
        self.assertEqual(4, len(pieces))
        for bad in [sample.replace(b'"Foundation"', b'"Plinth"'),
                    sample.replace(b'"pieces":', b'"run":"bad","pieces":'),
                    sample.replace(b'"pieces":', b'"pieces":[],"pieces":'),
                    sample.replace(b'"camera"', b'"script"'),
                    sample.replace(b'1.6', b'NaN'),sample+b' '*32000]:
            with self.assertRaises(ValueError):
                studio.plan(bad)

    def test_unreal(self):
        sub = Mock()
        sub.get_selected_level_actors.return_value = [7]
        ue = N(load_asset=lambda p:"cube", ScopedEditorTransaction=lambda name:nullcontext(),
               Vector=V, MathLibrary=Mock(), Rotator=Mock(), CineCameraActor=Mock())
        studio.ue_blockout(ue, sub, pieces)
        self.assertEqual(3, sub.spawn_actor_from_object.call_count)
        self.assertEqual([-500,0,160],sub.spawn_actor_from_class.call_args.args[1])
        sub.set_selected_level_actors.assert_called_once_with([7])
        actor = Mock()
        sub.spawn_actor_from_object.side_effect = [actor,None]
        with self.assertRaises(ValueError):
            studio.ue_blockout(ue, sub, pieces)
        sub.destroy_actor.assert_called_once_with(actor)

    def test_unreal_audit(self):
        actor = Mock()
        actor.get_actor_label.return_value = "Test"
        actor.get_actor_bounds.return_value = V(100,0,0), V(100,40,30)
        actor.get_actor_enable_collision.return_value = False
        unit = studio.ue_audit(N(StaticMeshActor=Mock), N(get_selected_level_actors=lambda:[actor]))[0]
        self.assertEqual(unit["at"], [1,0,0])
        self.assertEqual(unit["size"], [2,.8,.6])
        self.assertEqual(unit["collision"],"Off")

    def test_blender(self):
        from unittest.mock import patch
        with patch.dict(sys.modules, {"mathutils":N(Vector=V)}):
            context=Mock(mode="OBJECT")
            context.scene.unit_settings.scale_length=1
            bpy=Mock()
            bpy.data.objects.new.side_effect=lambda *args:N()
            studio.blender_blockout(bpy,context,pieces)
            self.assertEqual(3,bpy.data.meshes.new.call_count)
            linked = bpy.data.collections.new.return_value.objects.link.call_args_list
            self.assertEqual(4, len(linked))
            self.assertEqual([0,3.9,2],linked[1].args[0].location)
            self.assertEqual([-5,0,1.6],linked[-1].args[0].location)
            context.selected_objects=[N(name="Shot",type="CAMERA",matrix_world=N(translation=V(2,5,3)))]
            self.assertEqual([2,-5,3],studio.blender_audit(context)[0]["at"])

    def test_files(self):
        with TemporaryDirectory() as folder:
            path = str(Path(folder)/"test.audit.json")
            item = studio.unit("Site", "Mesh", [0,0,1],[1,1,1])
            studio.write(path,"Blender",[item])
            with self.assertRaises(FileExistsError):
                studio.write(path,"Blender",[item])
            self.assertEqual("RelayDesk.Audit.1",json.loads(Path(path).read_text())["format"])


if __name__ == "__main__":
    main()
