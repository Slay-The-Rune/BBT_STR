"""Launcher checks without a game install. Run python -B test_byrdonis.py."""
import os
from pathlib import Path
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import byrdonis
import capture


def room(name):
    return dict(Room=name, Steps=[[2, 256, 192], [0, 257, 192]],
                Hits=[], Health=80, MaxHealth=80, HalfSpeed=False)


class StudioTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)

    def test_import_only_actions(self):
        profile = self.root/"SlayTheSpire2/steam/test/mod_data/bbt_str-example/data/danmaku_settings.json"
        profile.parent.mkdir(parents=True)
        capture.dump(profile, dict(jump=["J", "Space"], Dash=["K"], Grab=["L"], DebugHit=["F9"],
                                   RedSoulColor="123456", TouchLayouts=[{}]))
        original = profile.read_bytes()
        with patch.dict(os.environ, APPDATA=str(self.root)):
            bindings = byrdonis.controls()
        self.assertEqual(bindings["Jump"], ["J", "Space"])
        self.assertEqual(bindings["Dash"], ["K"])
        self.assertEqual(bindings["Grab"], ["L"])
        self.assertEqual(bindings["DebugHit"], [])
        self.assertNotIn("TouchLayouts", bindings)
        self.assertNotIn("RedSoulColor", bindings)
        self.assertEqual(original, profile.read_bytes())

    def parse(self, inputs, *extra):
        path = self.root/"route.json"
        capture.dump(path, inputs)
        capture.dump(self.root/"version.json", {"schema":1})
        with patch("sys.argv", ["capture.py", "--encounter", "BYRDONIS_ELITE", "--out", "test",
                                "--inputs", str(path), *extra]):
            return capture.options()

    def test_route_and_legacy_frames(self):
        takes = [room("A"), room("B")]
        a = self.parse(takes, "--no-hit")
        self.assertEqual((a.turns, a.route, a.inputs, a.no_hit), (2, takes, [], True))
        events = [dict(turn=1, frame=10, keys=["Right", "X"])]
        a = self.parse(events)
        self.assertEqual((a.turns, a.route, a.inputs), (1, None, events))

    def test_reject_incomplete_or_mixed_routes(self):
        for takes in ([room("B")], [room("A"), room("C")], [dict(room("A"), Steps=[[128,1,1]])],
                      [dict(room("A"), Hits=[99])]):
            with self.assertRaises(ValueError):
                self.parse(takes)
        for args in (("--dm","56"), ("--turns","2"), ("--skip-empty","1"), ("--auto","kin")):
            with self.assertRaises(ValueError):
                self.parse([room("A")], *args)

    def test_retry_reuses_game_and_isolates_attempt(self):
        capture.dump(self.root/"route.json", [room("A")])
        calls = []
        def launch(a, work, game, ff, *, studio, bindings):
            calls.append((work, game, studio["ROOM"], studio["BIRD"]))
            if len(calls) == 1:
                capture.dump(work/"request.json", dict(action="record",room=2,slow=True,draft=False))
            return ""
        with patch.object(byrdonis,"record",launch):
            byrdonis.session(SimpleNamespace(render=False), self.root, self.root, "game", None, self.root, {})
        self.assertEqual([x[1:] for x in calls], [("game",2,"menu"),("game",2,"record")])
        self.assertNotEqual(calls[0][0], calls[1][0])
        self.assertTrue(all(not call[0].exists() for call in calls))
        self.assertEqual(capture.read(self.root/"route.json"), [room("A")])


if __name__ == "__main__":
    unittest.main()
