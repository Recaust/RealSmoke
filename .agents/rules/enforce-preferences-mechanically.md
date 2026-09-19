---
summary: Enforce a standing rule with a check that fails the build, not with another paragraph of documentation.
---

# Enforce standing rules mechanically

When a rule turns out to matter, prefer adding a mechanism that enforces it over writing another
paragraph into a document. A rule someone has to remember to read is a rule that will eventually
be broken, and the next reminder is cheaper to automate than to repeat.

In order of preference: a test that fails the suite; a check command the project's runner already
invokes; a file that is always loaded rather than one an agent is supposed to look up; and only
then prose in a document.

Prefer a mechanism every agent and every person honours — a test, a lint rule, a CI step — over
one that only works inside a single assistant's harness. A vendor-specific hook is a reasonable
extra layer on top, but it must never be the only place a rule is recorded.
