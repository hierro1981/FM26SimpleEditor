import unittest

from editor import search_rows


class SearchGenderTests(unittest.TestCase):
    def test_both_club_categories_without_assigning_free_agents_or_conflicting_loans(self):
        def row(uid, club, owner=None, loan=False):
            return dict(uid=uid, clubUid=club, ownerClubUid=owner, onLoan=loan, team="")

        rows = [row(1, 100), row(2, 200), row(3, None), row(4, 200, 100, True),
                row(5, None, 200, True), row(6, None, 100)]
        categories = {100: "men", 200: "women"}
        for gender, uids in [("men", [1]), ("women", [2, 5]), ("unknown", [3, 4, 6]), ("all", list(range(1, 7)))]:
            for loan_team in ("playing", "owner"):
                with self.subTest(gender=gender, loan_team=loan_team):
                    result = search_rows(rows, dict(gender=gender, sort="uid", loanTeam=loan_team), None, club_genders=categories)
                    self.assertEqual(result["uids"], uids)
