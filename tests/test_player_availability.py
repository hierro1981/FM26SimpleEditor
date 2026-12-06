import datetime as dt
import struct
import unittest
from types import SimpleNamespace as Record

from editor import current_injuries, player_availability, read_injury_windows
from fmsave.readers.injuries import find_injury_manager_layout


class AvailabilityTests(unittest.TestCase):
    today = dt.date(2028, 8, 1)

    def test_detects_return_dates_without_showing_history_or_expired_entries(self):
        def injury(uid, date, kind="typed"):
            return Record(kind=kind, player_uid=uid, date=date, type_name=None, type_id=3)

        records = [injury(1, dt.date(2028, 8, 3)), injury(1, dt.date(2028, 7, 31)),
                   injury(1, dt.date(2028, 8, 2), "history"), injury(3, None)]
        save = Record(info=Record(game_date=self.today), injuries=lambda: records)
        injuries = current_injuries(save)
        self.assertEqual(len(player_availability(Record(uid=1, suspensions=()), self.today, injuries)["injuries"]), 1)
        self.assertFalse(player_availability(Record(uid=2, suspensions=()), self.today, injuries)["injuriesUncertain"])
        self.assertTrue(player_availability(Record(uid=3, suspensions=()), self.today, injuries)["injuriesUncertain"])

    def test_fm27_window_uses_player_selector_and_keeps_only_current_windows(self):
        layout = find_injury_manager_layout(8, "27.0.0+2486695")

        def date_code(date):
            return date.year << 16 | date.timetuple().tm_yday

        def row(first, last, selector):
            return struct.pack("<BIIIB", 1, date_code(first), date_code(last), selector, 0)

        valid = row(self.today, self.today + dt.timedelta(days=10), 321)
        expired = row(self.today - dt.timedelta(days=2), self.today - dt.timedelta(days=1), 321)
        unresolved = row(self.today, self.today, 322)
        fixture = (bytes(layout.arrays_offset) + struct.pack("<I", 5) + valid + expired + unresolved + valid + row(self.today, self.today, 323)[:-1] + b"\x01"
                   + bytes(4 * (len(layout.array_strides) + len(layout.list_entry_bytes) - 1)) + layout.tail)
        record_index = Record(position_by_pindex={320: 0, 322: 1}, uids=[43, 45])
        self.assertEqual(read_injury_windows(fixture, layout, record_index, self.today, "fixture"),
                         {43: [{"windowStart": "2028-08-01", "date": "2028-08-11"}], 45: [{"date": None}]})

    def test_ban_scope_and_unknown_coverage(self):
        ban = Record(scope="competition", competition_id=32, competition_name=None, nation_id=None, issued_date=self.today)
        future = Record(**{**vars(ban), "issued_date": dt.date(2028, 8, 2)})
        self.assertIsNone(player_availability(Record(uid=1, suspensions=None), self.today, (True, {}))["suspensions"])
        bans = player_availability(Record(uid=1, suspensions=(ban, future)), self.today, (True, {}))["suspensions"]
        self.assertEqual([(b["scope"], b["competitionId"]) for b in bans], [("competition", 32)])
