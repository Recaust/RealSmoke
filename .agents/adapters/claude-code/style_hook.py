#!/usr/bin/env python3
"""Claude Code hooks that keep .agents/STYLE.md in front of the model.

    style_hook.py session   # SessionStart/SubagentStart: inject STYLE.md verbatim
    style_hook.py edit      # PostToolUse: re-state the rules after an edit

This is a convenience, not an enforcement mechanism: it makes the rules harder to
forget for one assistant, while `.agents/tools/style_check.py` is what actually
fails the build for anyone. Deleting this file loses nothing that is enforced.
"""

import json
import os
import sys


def project_dir():
    return os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()


sys.path.insert(0, os.path.join(project_dir(), ".agents", "tools"))

import style_check  # noqa: E402  (the path above is what makes this importable)
from project_conventions import STYLE_SUFFIXES  # noqa: E402

EDIT_REMINDER = """\
The file you just edited is subject to this project's code style (full text: {style_path}).
Check your edit against these before moving on:

- Do not comment what the next line obviously does, and never write a summary comment above a function.
- Push "why" into a named constant, an assertion, or a function name before falling back to a comment.
- Keep a comment only for reasoning that genuinely cannot be expressed in code: an external spec
  reference, or a numeric constant whose origin is not derivable.
- Names must read correctly out of context. Prefer `trigger_count`/`remaining_chance` over
  `count`/`pool`, which only make sense because of the file they sit in.
- Define the public function before the helpers it uses. Inline any helper that is only one line.
- No magic numbers: hoist tuneable values to named constants at the top of the file.
"""


def style_path():
    return os.path.join(project_dir(), ".agents", "STYLE.md")


def emit(event, context):
    json.dump(
        {"hookSpecificOutput": {"hookEventName": event, "additionalContext": context}},
        sys.stdout,
    )


def edited_file_path(payload):
    response = payload.get("tool_response") or {}
    if isinstance(response, dict) and response.get("filePath"):
        return response["filePath"]
    return (payload.get("tool_input") or {}).get("file_path")


def run_session_start():
    try:
        with open(style_path(), encoding="utf-8") as handle:
            style = handle.read()
    except OSError:
        return
    emit(
        "SessionStart",
        "This project's mandatory code style, from .agents/STYLE.md. Apply it to every file "
        "you write or edit in this session; do not wait to be reminded.\n\n" + style,
    )


def run_post_edit():
    try:
        payload = json.load(sys.stdin)
    except (json.JSONDecodeError, ValueError):
        return
    path = edited_file_path(payload)
    if not path or not path.endswith(STYLE_SUFFIXES):
        return
    try:
        with open(path, encoding="utf-8") as handle:
            source = handle.read()
    except OSError:
        return
    density = style_check.density_report(os.path.relpath(path, project_dir()), source)
    emit("PostToolUse", EDIT_REMINDER.format(style_path=style_path()) + "\n" + density)


COMMANDS = {"session": run_session_start, "edit": run_post_edit}

if __name__ == "__main__":
    command = COMMANDS.get(sys.argv[1] if len(sys.argv) > 1 else "")
    if command is None:
        sys.exit(f"usage: style_hook.py {{{'|'.join(COMMANDS)}}}")
    command()
