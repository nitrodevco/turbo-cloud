"""Which commit of the panel and the site gets pinned, without asking GitHub."""

from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import move_pins


def runs(*commits):
    return {"workflow_runs": [{"head_sha": sha, "conclusion": conclusion} for sha, conclusion in commits]}


class MovePinsTests(unittest.TestCase):
    def moved(self, pinned, listed, status="ahead"):
        answers = iter([listed, {"status": status}])

        with patch.object(move_pins, "run", return_value=pinned), patch("builtins.print"):
            return move_pins.move("turbo-admin", api=lambda _: next(answers))

    def test_pins_the_newest_commit_that_passed(self):
        self.assertEqual("c", self.moved("a", runs(("d", "failure"), ("c", "success"), ("b", "success"))))

    def test_a_commit_still_being_checked_is_not_pinned(self):
        self.assertIsNone(self.moved("a", runs(("b", None))))

    def test_the_pin_stays_on_what_it_has(self):
        self.assertIsNone(self.moved("b", runs(("b", "success"), ("a", "success"))))

    def test_the_pin_never_goes_back_nor_to_another_history(self):
        for status in ("behind", "diverged"):
            with self.subTest(status=status):
                self.assertIsNone(self.moved("c", runs(("b", "success")), status))


if __name__ == "__main__":
    unittest.main()
