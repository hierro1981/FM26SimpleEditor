import unittest

from editor import search_rows


class AdvancedSearchTests(unittest.TestCase):
    def setUp(self):
        self.rows = [
            dict(uid=uid, name=str(uid), team="", onLoan=None, positions={"MC": familiarity, "DM": 12},
                 clubUid=club, ownerClubUid=owner)
            for uid, familiarity, club, owner in
            [(1, 15, 70, 70), (2, 20, 70, 45), (3, 11, 80, 80), (4, 12, 80, 80)]
        ]
        self.raw = {1: {"passing": 78, "decisions": 50}, 2: {"passing": 60, "decisions": 99},
                    3: {"passing": 125, "decisions": 100}, 4: {"passing": 0, "decisions": 100}}

    def search(self, **request):
        return search_rows(self.rows, request, None, lambda uid, fields: self.raw[uid], {"passing", "decisions"})

    def test_numeric_columns_sort_and_missing_goes_last(self):
        result = self.search(attributeColumns=["passing"], sort="attr:passing", descending=True)
        self.assertEqual(result["uids"], [3, 1, 2, 4])
        self.assertEqual(result["metrics"][1]["passing"], 16)
        self.assertNotIn("passing", result["metrics"][4])

    def test_combines_minimums_and_role_profiles(self):
        targets = [{"position": "MC", "weights": {"passing": 2, "decisions": 1}},
                   {"position": "DM", "weights": {"decisions": 3}}]
        result = self.search(roleTargets=targets, attributeMinimums={"passing": 12, "decisions": 10},
                             sort="roleScore", descending=True)
        self.assertEqual(result["uids"], [2, 1])
        self.assertAlmostEqual(result["metrics"][1]["roleScore"], 12)
        outside = self.search(roleTargets=targets, excludeClubUid=45, sort="roleScore")
        self.assertEqual(outside["uids"], [1])

    def test_score_is_sorted_before_the_result_limit(self):
        self.rows = [dict(uid=uid, name=str(uid), team="", onLoan=None, positions={"MC": 12}) for uid in range(2501)]
        self.raw = {uid: {"passing": 100 if uid == 2500 else 50} for uid in range(2501)}
        result = self.search(roleTargets=[{"position": "MC", "weights": {"passing": 1}}],
                             sort="roleScore", descending=True)
        self.assertEqual((result["total"], len(result["uids"]), result["uids"][0]), (2501, 2500, 2500))
