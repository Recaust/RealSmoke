# Claude Code adapter

Optional. Everything in this folder is a convenience for one assistant; nothing in it enforces a
rule. The enforcement lives in `.agents/tools/*.py` and in the test suite, which every agent and
every person can run. **Delete this folder if you do not use Claude Code, and nothing breaks.**

## Hooks

`settings-hooks.json` holds three hooks that put `.agents/STYLE.md` in front of the model without
it having to remember to look:

| Event | What it does |
| --- | --- |
| `SessionStart` | injects STYLE.md verbatim at the start of a session |
| `SubagentStart` | the same for each subagent, which starts with no context |
| `PostToolUse` on `Write`/`Edit` | restates the rules after an edit, and reports the file's comment density if it has run away |

Merge the `hooks` object into `.claude/settings.json` at the repository root, keeping whatever is
already there. The paths use `${CLAUDE_PROJECT_DIR}` and resolve inside `.agents/`, which moves to
the repository root as one directory, so they need no editing. They do assume `python3` is on
PATH; on Windows that is usually `py -3` instead, and a contributor without Python installed gets
a hook that fails silently rather than a broken session.

Deliberately not included: a `permissions.allow` list. Permissions are per-project and the ones
worth allowing differ entirely between repositories, so copying someone else's is at best noise.

`style_hook.py` is a thin wrapper — the density calculation it reports is
`.agents/tools/style_check.py`'s, imported rather than duplicated, so the hook and the test can
never disagree about what the limit is.

## Memories

The rules themselves live in `.agents/rules/` as plain markdown, where any agent can read them
and a person can read them without a tool. That directory is canonical.

Claude Code's per-project memory store (`~/.claude/projects/<slug>/memory/`) holds a copy of
them, so they are in front of the model without it having to look. That copy was written once, by
hand. **There is deliberately no script that regenerates it**: the memory directory also holds
memories the assistant wrote for itself, and a renderer that runs over the whole directory
overwrites those without asking. Changing a rule in `.agents/rules/` means updating the
corresponding memory file deliberately, in the same change.

Read the rules with `python3 .agents/tools/rules.py`, from the repository root. Before relying on
`tdd-workflow.md`, check that its scoping still matches the project.
