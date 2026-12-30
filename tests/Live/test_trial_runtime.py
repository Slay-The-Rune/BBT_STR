"""Run directly with Python 3.10+ on a volume supporting hard links."""

import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from trial_runtime import link_assets, pin, prepare, validate


class TrialTest(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.cache = self.root / "cache"
        self.cache.mkdir()
        self.trial = self.root / "trial"
        self.game = self.trial / "game"
        self.pack = self.game / "SlayTheSpire2.pck"
        self.mod = self.game / "mods/BBT_STR"
        self.mod.mkdir(parents=True)
        (self.mod / "mod_manifest.json").write_bytes(b"{}")
        (self.mod / "private.dll").write_bytes(b"mod")
        self.pack.write_bytes(b"pack")
        (self.game / "SlayTheSpire2.exe").write_bytes(b"exe")
        (self.game / "data_sts2_windows_x86_64").mkdir()
        (self.game / "data_sts2_windows_x86_64/sts2.dll").write_bytes(b"data")
        (self.game / "settings.json").write_bytes(b"settings")
        self.assertEqual(pin(self.trial, self.cache, {}), 3)
        self.index = json.loads((self.trial / "runtime.sha256.json").read_text())
        self.blob = self.cache / self.index[self.pack.name]

    def stage(self, action, fallback=None):
        return prepare(self.trial, self.cache, fallback, {}, action)

    def test_adopt_attach_and_interrupted_run(self):
        self.assertFalse(self.pack.samefile(self.blob))
        self.assertEqual(self.stage("adopt"), 3)
        self.assertTrue(self.pack.samefile(self.blob))
        self.assertEqual(self.stage("attach"), 0)
        self.assertEqual(self.stage("detach"), 3)
        self.assertFalse(self.pack.exists())
        self.assertEqual(self.stage("attach"), 3)
        self.assertEqual(self.pack.read_bytes(), b"pack")
        self.assertEqual((self.mod / "private.dll").read_bytes(), b"mod")
        self.assertEqual((self.game / "settings.json").read_bytes(), b"settings")

    def test_never_unlink_private_replacements(self):
        self.stage("adopt")
        self.pack.unlink()
        self.pack.write_bytes(b"edit")
        self.assertEqual(self.stage("detach"), 2)
        with self.assertRaises(ValueError):
            self.stage("adopt")
        self.assertEqual(self.pack.read_bytes(), b"edit")
        self.assertEqual(self.blob.read_bytes(), b"pack")

    def test_mapped_images_are_retried(self):
        self.stage("adopt")
        busy = PermissionError()
        busy.winerror = 5
        with patch.object(Path, "unlink", side_effect=busy):
            self.assertEqual(self.stage("detach"), 0)
        self.assertTrue((self.trial / ".runtime.pending").is_file())
        self.assertEqual(self.stage("detach"), 3)
        self.assertFalse((self.trial / ".runtime.pending").exists())

    def test_restore_requires_matching_build(self):
        self.stage("adopt")
        self.stage("detach")
        self.blob.unlink()
        fallback = self.root / self.pack.name
        fallback.write_bytes(b"next")
        with self.assertRaises(ValueError):
            self.stage("attach", self.root)
        fallback.write_bytes(b"pack")
        self.assertEqual(self.stage("attach", self.root), 3)
        self.assertFalse(self.pack.samefile(fallback))
        self.stage("detach")
        self.blob.write_bytes(b"fake")
        with self.assertRaises(ValueError):
            self.stage("attach")
        self.assertFalse(self.pack.exists())

    def test_invalid_paths(self):
        for key in ("../other.dll", "mods/private.dll", "C:/other.exe", "data_sts2_windows_x86_64/../../other.dll"):
            with self.assertRaises(ValueError):
                validate({**self.index, key: "0" * 64})

    def test_static_assets(self):
        content = self.root / "Content"
        content.mkdir()
        original = content / "map.bin"
        original.write_bytes(b"map")
        for name in ("first", "second"):
            out = self.root / name
            out.mkdir()
            self.assertEqual(link_assets(self.root, out, self.cache, ["Content"]), 1)
            self.assertFalse(original.samefile(out / "Content/map.bin"))
        self.assertTrue(os.path.samefile(self.root / "first/Content/map.bin", self.root / "second/Content/map.bin"))
        with self.assertRaises(ValueError):
            link_assets(self.root, out, self.cache, ["Saves"])


if __name__ == "__main__":
    unittest.main()
