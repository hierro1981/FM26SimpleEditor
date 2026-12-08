import datetime as dt
import unittest
from types import SimpleNamespace as Record

from fmsave.models.staff import StaffAttributes
from staff_candidates import merge_candidates


def candidate(uid=12, public_id=34, **kwargs):
    defaults = dict(uid=uid, unique_id=public_id, name='Coach', birth_date=None, age=40,
                    nation_id=None, ability=None, personality=None, preferences=None, appointments=(),
                    attributes=StaffAttributes(15, possession=81, technical=0, authority=14),
                    job_ratings=Record(coach=18, manager=0), employment='free_agent', is_human_manager=False)
    return Record(**(defaults | kwargs))


class StaffCandidateChecks(unittest.TestCase):
    def test_merge_fills_missing_fields_without_overwriting_staff_ratings_or_contracts(self):
        rows = [dict(uid=12, id=34, clubUid=2, hasContract=True, attributes={'coaching_possession': 17},
                     jobPreferences={'coach': 11, 'assistant_manager': 13})]
        merge_candidates(rows, [candidate()], {}, {})
        self.assertEqual(len(rows), 1)
        self.assertNotIn('employmentStatus', rows[0])
        self.assertEqual(rows[0]['attributes'], {'coaching_possession': 17, 'discipline': 14, 'adaptability': 15})
        self.assertEqual(rows[0]['jobPreferences'], {'coach': 18, 'assistant_manager': 13, 'manager': 0})

    def test_free_agent_inference_is_not_applied_to_unknown_board_or_conflicting_id(self):
        rows = [dict(uid=12, id=34, noClubRecord=True, possibleBoardReference=True),
                dict(uid=13, id=99, noClubRecord=True)]
        rows = merge_candidates(rows, [candidate(), candidate(13), candidate(14, employment='unknown'), candidate(15)], {}, {})
        self.assertNotIn('employmentStatus', rows[0])
        self.assertNotIn('employmentStatus', rows[1])
        self.assertEqual(rows[2]['employmentStatus'], 'unknown')
        self.assertEqual(rows[3]['employmentStatus'], 'free_agent_inferred')

    def test_known_appointment_replaces_a_recovered_record_to_keep_own_club_exclusion(self):
        row = dict(uid=12, id=34, noClubRecord=True)
        club = Record(nation_id=1, reputation=6800)
        appointment = Record(club_uid=8, club_name='Club', team_id=9, team_slot=0,
            has_contract=True, wage=200, contract_start=dt.date(2028, 1, 1),
            contract_end=dt.date(2029, 6, 30), job=Record(raw=2))
        rows = merge_candidates([row], [candidate(appointments=(appointment,), employment='employed')], {8: club}, {})
        self.assertEqual(len(rows), 1)
        self.assertEqual((rows[0]['clubUid'], rows[0]['jobKey'], rows[0]['contractEnd']), (8, 'coach', '2029-06-30'))
        self.assertFalse(rows[0].get('noClubRecord'))
