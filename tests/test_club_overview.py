from datetime import date
from types import SimpleNamespace as N
import unittest

from fmsave.models.common import CodedValue
from fmsave.models.training import CoachingCategory
from club_overview import finance_months, training_teams, read_club_overview
from staff_jobs import additional_staff_jobs, preferred_jobs


class ClubOverviewChecks(unittest.TestCase):
    def test_finance_history_filters_club_and_keeps_stored_signed_figures(self):
        def row(club, month):
            return N(club_uid=club, month=date(2028, month, 1),
                     total_income=22, total_expenditure=36, net=-14, net_transfers=-8, wage_bill=12)
        months = finance_months([row(4, 1), row(2, 1), row(4, 3)], 4)
        self.assertEqual([m['month'] for m in months], ['2028-03-01', '2028-01-01'])
        self.assertEqual(months[0], dict(month='2028-03-01', income=22, expenditure=36,
                                         net=-14, transferSpend=-8, wages=12))
        with self.assertRaises(ValueError):
            finance_months([row(4, 1), row(4, 1)], 4)

    def test_training_preserves_multiple_coaches_and_unknown_vs_empty(self):
        categories = [CodedValue.from_raw(CoachingCategory, i) for i in (0, 7, 42)]
        entries = [N(staff_uid=5, person_selector=8, categories=categories),
                   N(staff_uid=None, person_selector=9, categories=categories[:1])]
        def team(club, ident, assignments):
            return N(club_uid=club, team_id=ident, coach_assignments=assignments)
        teams = training_teams([team(4, 1, entries), team(4, 2, ()), team(4, 3, None),
                                team(6, 4, entries), team(4, 8, entries), team(4, 8, entries)], 4, {1, 2, 3, 4, 8})
        self.assertEqual([t['teamId'] for t in teams], [1, 2, 3])
        self.assertEqual(teams[0]['assignments'], [
            dict(staffUid=5, personSelector=8, categories=['AttackTechnical', 'Fitness']),
            dict(staffUid=None, personSelector=9, categories=['Fitness'])])
        self.assertEqual(teams[1]['assignments'], [])
        self.assertIsNone(teams[2]['assignments'])

    def test_finance_reader_failure_does_not_require_other_readers(self):
        def fail():
            raise ValueError('unsupported finance layout')
        store = N(save=N(managed_clubs=lambda: [N(club_uid=4)], finances=fail))
        self.assertEqual(read_club_overview(store, 4, 'finance')['status'], 'unavailable')
        self.assertEqual(read_club_overview(store, 5, 'finance')['status'], 'none')

    def test_preferred_jobs_extend_existing_fields_without_inventing_values(self):
        person = N(job_ratings=N(fitness_coach=16, coach=0, head_of_youth_development=19, scout=21),
                   secondary_job=N(raw=26))
        fields = additional_staff_jobs(person, dict(jobKey='coach', jobPreferences={'coach': 11, 'manager': 10}))
        self.assertEqual(fields, dict(jobKey='coach', secondaryJobKey='fitness_coach', secondaryJobCode=26,
                                      jobPreferences=dict(coach=0, manager=10, fitness_coach=16, head_youth_development=19)))
        self.assertEqual(preferred_jobs(None), {})
