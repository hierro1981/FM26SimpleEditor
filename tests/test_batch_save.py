import unittest
from types import SimpleNamespace
from unittest.mock import Mock, patch

from editor import PlayerStore


class BatchSaveChecks(unittest.TestCase):
    def setUp(self):
        self.store = PlayerStore.__new__(PlayerStore)
        self.store.save = SimpleNamespace(info=None)

    def test_duplicates_rejected_before_work_on_archive(self):
        for request in (
            {"players": [{"uid": 1}, {"uid": 1}]},
            {"balances": [{"clubUid": 2}, {"clubUid": 2}]},
        ):
            with self.subTest(request=request), patch("editor.rewrite") as rewrite:
                with self.assertRaisesRegex(ValueError, "Duplicate"):
                    self.store.save_changes(request)
                rewrite.assert_not_called()

    def test_invalid_later_change_does_not_write_output(self):
        self.store.path = Mock()
        self.store.path.stat.return_value = SimpleNamespace(st_size=1, st_mtime_ns=1)
        self.store.index = SimpleNamespace(fingerprint=SimpleNamespace(file_size=1, mtime_ns=1))
        self.store.raw = b"original"
        self.store.player_patch = Mock(side_effect=[None, ValueError("Invalid PA")])
        with patch("editor.rewrite") as rewrite:
            with self.assertRaisesRegex(ValueError, "Invalid PA"):
                self.store.save_changes({"players": [{"uid": 1}, {"uid": 2}], "output": "unused.fm"})
            rewrite.assert_not_called()
        self.assertEqual(self.store.raw, b"original")
