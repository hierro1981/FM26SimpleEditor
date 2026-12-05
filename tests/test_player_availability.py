import datetime as dt
import unittest
from types import SimpleNamespace as Record

from editor import current_injuries, player_availability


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

    def test_ban_scope_and_unknown_coverage(self):
        ban = Record(scope="competition", competition_id=32, competition_name=None, nation_id=None, issued_date=self.today)
        future = Record(**{**vars(ban), "issued_date": dt.date(2028, 8, 2)})
        self.assertIsNone(player_availability(Record(uid=1, suspensions=None), self.today, (True, {}))["suspensions"])
        bans = player_availability(Record(uid=1, suspensions=(ban, future)), self.today, (True, {}))["suspensions"]
        self.assertEqual([(b["scope"], b["competitionId"]) for b in bans], [("competition", 32)])
