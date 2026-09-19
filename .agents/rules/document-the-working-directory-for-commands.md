---
summary: Any command written into documentation must state which directory it is run from.
---

# Every documented command states where it is run from

A command written into documentation — a README, an AGENTS.md, a docstring, a comment — says
which directory it is run from. "Run from the repository root" costs four words and removes an
entire class of confusion.

This matters most for commands that do not fail loudly when run from the wrong place. A script
that resolves relative paths against the working directory will happily run from a subdirectory
and do the wrong thing silently, and the person or agent following the documentation has no way
to tell. A command whose directory is unstated is only half documented.
