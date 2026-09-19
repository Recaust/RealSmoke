---
summary: Every test must live in the repository behind a standing command, never be driven ad hoc by the agent during a session.
always_apply: true
---

# Every test must be runnable without me

All tests in this project are committed to the repository and runnable through the project's own
tooling by a single command. This applies to every kind of test, not just one.

The rule has two halves, and both matter:

- Nobody should have to rely on an agent being in the session to run the tests. A test that only
  exists because an agent typed it into a scratch file, or that is executed by hand with a one-off
  `python3 -c` or an ad hoc script in a temporary directory, does not count as a test. It has to
  be a file in the repository, picked up by the project's runner.
- No test should need an agent to remain actively controlling it while it runs. A test that has to
  be watched, poked, or driven step by step is not finished. It should run to completion on its
  own and report a pass or a fail.

Combined with the project's test-driven-development rule, this means the failing test written
first should be written into its permanent home in the repository from the start, not drafted in
a scratch directory and relocated later.
