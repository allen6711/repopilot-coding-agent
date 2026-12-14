"""Regression checks for the offline scorer."""

import copy
import unittest

from baselines import counts
from verify_results import score


class RetrievalScoreTests(unittest.TestCase):
    def setUp(self):
        self.tasks = {"a": {"id": "a", "repositorySlug": "api", "relevantFiles": ["src/A", "src/B"]}}
        self.report = {
            "recallDepth": 5, "taskSetSize": 1, "relevantFileInTopFive": 1, "recallAt5": 1,
            "tasks": [{"taskId": "a", "repositorySlug": "api", "relevantFiles": ["src/A", "src/B"],
                       "relevantFileInTop5": True, "topPaths": ["src\\a"]}],
        }

    def test_runner_failures_cannot_substitute_for_a_failed_assertion(self):
        line = "Failed:  1, Passed:  2, Skipped:  0, Total:  3,"
        self.assertEqual(counts(line, 1)["failed"], 1)
        for output, code in [(line, 0), (line, 125), ("", 1), (line + line, 1), (line.replace("1", "0"), 0)]:
            with self.subTest(output=output, code=code), self.assertRaises(ValueError):
                counts(output, code)

    def test_only_one_of_two_labels_found(self):
        self.assertEqual(score(self.report, self.tasks), {"hits": 1, "n": 1, "fileRecall": 0.5})

    def test_invalid_rows(self):
        for field, value in [
            ("relevantFileInTop5", False), ("taskId", "unknown"), ("repositorySlug", "other"),
            ("relevantFiles", []), ("topPaths", ["src/A", "src/a"]),
            ("topPaths", ["1", "2", "3", "4", "5", "src/A"]),
        ]:
            with self.subTest(field=field), self.assertRaises(ValueError):
                changed = copy.deepcopy(self.report)
                changed["tasks"][0][field] = value
                score(changed, self.tasks)

    def test_bad_aggregates_and_incomplete_sets(self):
        for key, value in [
            ("taskSetSize", 0), ("tasks", []), ("tasks", self.report["tasks"] * 2),
            ("recallAt5", 0), ("relevantFileInTopFive", 2), ("recallDepth", 4),
        ]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                score(dict(self.report, **{key: value}), self.tasks)


if __name__ == "__main__":
    unittest.main()
