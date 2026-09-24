import pathlib
import subprocess
import unittest


class BenchmarkHarnessTest(unittest.TestCase):
    def test_shell_unit_tests_pass(self):
        repository_root = pathlib.Path(__file__).resolve().parents[2]
        subprocess.run(
            ["bash", "bench/run-server_test.sh"],
            cwd=repository_root,
            check=True,
        )


if __name__ == "__main__":
    unittest.main()
