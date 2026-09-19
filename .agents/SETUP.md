# Setting this up in a new repository

This directory is a set of techniques for keeping a coding agent oriented in a codebase, extracted
so they can be dropped into another project. It is language-agnostic and agent-agnostic: the
tools are plain Python scripts with no dependencies, run by a documented command, and the rules
they enforce live in `AGENTS.md` and `.agents/`, which any agent reads. Nothing here is specific
to one vendor's assistant; `.agents/adapters/` holds the optional conveniences that are.

**If you are an agent reading this because someone copied this directory into their project: work
through the checklist below, in order.** Steps 2 and 3 are the ones nothing else works without,
and step 7 is the one the whole thing is worth doing for. Ask the user before guessing at
anything in steps 4–6 and 8, since those record decisions only they can make.

## What it gives you

| File | What it does |
| --- | --- |
| `.agents/INDEX.md` | maps a feature to the files that implement it — the "where does this live" question |
| `.agents/PLAN.md` | design intent, with every section marked implemented, partial, planned or reference |
| `.agents/STYLE.md` | the code style, including the parts a checker can enforce |
| `.agents/tools/symbols.py` | where a name is defined and who calls it, with no index to go stale |
| `.agents/tools/index_check.py` | fails when INDEX.md stops being true of the tree |
| `.agents/tools/plan_check.py` | fails when a PLAN.md section doesn't say whether it is built |
| `.agents/tools/style_check.py` | fails when a file's comments outgrow its code |
| `.agents/rules/` | the standing rules — how work is done here — one plain markdown file each |
| `.agents/tools/check.py` | runs every check in one command, for a project with no test runner |
| `AGENTS.md` | the root agent document, pointing at all of the above |
| `.agents/adapters/claude-code/` | optional Claude Code hooks and memory files; delete if not wanted |

The idea holding them together: **a document an agent reads has to be enforced, or it rots into a
confident source of wrong answers.** The index and the plan are useful precisely because a failing
check says when they have drifted.

## Checklist

1. **Put the files in place.** From the repository root, move `agent-scaffold/.agents/` and
   `agent-scaffold/AGENTS.md` to the root, then delete the empty `agent-scaffold/` wrapper.
   `.agents/` moves as one directory, adapters included, so no path inside it needs editing.

   Merge rather than overwrite wherever the project already has something:

   - An existing `AGENTS.md` or `CLAUDE.md` keeps its project-specific content — build commands,
     domain notes, gotchas — and gains this one's Workflow and "Keeping the documents true"
     sections plus the tools table. Where both say something about the same topic, keep the
     project's own wording; it was written from experience with this codebase.
   - An existing design document, roadmap or architecture note **is** `PLAN.md`. Move its content
     in under the template's headings and add the `**Status:**` lines, rather than leaving the
     project with two design documents that will disagree within a month. Say in the commit which
     file was absorbed.
   - Existing per-directory READMEs stay where they are. `INDEX.md` points across files; a README
     describes one place. They do not compete.

2. **Fill in `.agents/tools/project_conventions.py`, then set `CONFIGURED = True`.** It is the
   only file with project-specific values in it, and every tool reads from it. The tools refuse to
   run until that flag is flipped, because the shipped values describe a Python project under
   `src/` and would otherwise match nothing and pass.

   Set `INDEXED_DIRECTORIES`, `SOURCE_SUFFIXES`, `FILE_EXTENSIONS`, `STYLE_SUFFIXES` and
   `COMMENT_PREFIXES` from what the repository actually contains. `INDEXED_DIRECTORIES` entries
   may be nested paths (`Mod/src`) and match whole path segments, so `src` will not claim
   `srcgen/`. Getting `COMMENT_PREFIXES` wrong is the quiet failure to watch for: leaving `#` in
   place for a `//`-commented language makes `style_check.py` count zero comments everywhere and
   always pass.

   Then run `python3 .agents/tools/check.py` from the repository root and read the output. If a
   check reports that it covered no files, the settings are still wrong — that is what the report
   is there to tell you.

3. **Rewrite `DEFINITION_PATTERNS` for this project's language.** Each entry is a regular
   expression matched against the start of a line, capturing the declared name in group 1.
   [`.agents/tools/definition_patterns_reference.md`](.agents/tools/definition_patterns_reference.md)
   has worked sets for C#, TypeScript, Go, Ruby, Rust, Java and Lua, and explains the two things
   that decide whether a set behaves: first match wins, so order specific before general; and
   under-matching beats over-matching.

   Languages that put modifiers, a return type and generics before the name — C#, Java, Kotlin —
   are the case that needs care, because group 1 has to be the last identifier before the
   parenthesis, not the first word on the line. Cover every form the codebase uses: classes,
   records, interfaces, enums, methods, properties, and `const`/`static readonly` fields.

   Then rewrite the `MODULE` fixture in `.agents/tools/symbols_test.py` in that language, keeping
   every assertion — each one names a form the patterns must find, and a green run is how you know
   the new set works. Finish by running `python3 .agents/tools/symbols.py --outline <a real file>`
   and comparing the result against the file.

4. **Write the first `INDEX.md`.** Read the tree and write one `##` section per feature area, each
   a list of entries in the template's form: a bold feature name, the files that implement it with
   a few words on each file's part, the exception a reader would otherwise get wrong, and the
   PLAN.md section that explains why. Only real files go in backticks — that is what lets the
   checker tell a path from prose.

   Then run `python3 .agents/tools/index_check.py --accept` **once**, from the repository root, to
   record the files you have not covered yet. The listing comes from git and includes files that
   are new but not yet staged, so you do not have to commit first; it excludes anything the
   project gitignores, which is what you want. That baseline only ever shrinks: a file added
   tomorrow is reported the moment it lands, and rerunning `--accept` to silence it defeats the
   whole mechanism.

5. **Write `PLAN.md`'s skeleton.** Sections, and an honest status word for each. `planned` on
   something half-built is better than `implemented` on it — the marker exists so that an agent
   does not write code against described behaviour that has no implementation.

6. **Finish `STYLE.md` and `AGENTS.md`.** `STYLE.md`'s `# Architecture invariants` section is a
   stub and is the most valuable part of the file; fill it with the decisions this project has
   made and does not intend to revisit. `AGENTS.md` has a bracketed note asking you to scope its
   test-driven-development rule to this codebase (see step 8), and placeholders for the project
   structure and the test command.

7. **Make the checks run automatically.** This is the step the rest is worth doing for: a document
   nobody checks stops being true within a month. Find the project's test command and add to it,
   run from the repository root:

   ```
   python3 -m unittest discover -s .agents/tools -t .agents/tools -p '*_test.py'
   ```

   There is deliberately no `__init__.py` in `.agents/tools`; the `-t` flag puts that directory on
   `sys.path` so the tests can `import index_check` directly.

   **If the project has no test suite to attach to**, do not skip this and move on — the whole
   value proposition has nowhere to attach. In rough order of preference:

   - Add a test project in the project's own language and run the line above from it as well, so
     one command still runs everything. This is the right answer, and step 8 depends on it.
   - Failing that, add `python3 .agents/tools/check.py` to the build script or CI job. It runs
     every check and exits non-zero. It does not run the tools' own unit tests, so it will not
     notice a broken pattern set, but it does notice a stale index.
   - If the project builds on Windows too, remember that a `build.sh` change does not reach
     `build.ps1`, and that `python3` is usually `py -3` there. Make both, or say plainly in
     `AGENTS.md` that the checks run on one platform only.

8. **Add the live checks back, once a suite exists.** The shipped tests cover the tools against
   fixtures only. Add to `.agents/tools/index_check_test.py`:

   ```python
   class ProjectIndexTest(unittest.TestCase):
       """The check applied to this repository, so a stale entry fails the suite."""

       def test_the_index_is_still_true_of_the_tree(self):
           report = index_check.check_project()
           self.assertEqual(report.dangling, [], "paths that no longer exist")
           self.assertEqual(report.unindexed, [], "in neither INDEX.md nor the baseline")
           self.assertEqual(report.stale_baseline, [], "rerun index_check.py --accept")
           self.assertEqual(report.stale_symbols, [], "names code that no longer exists")
           self.assertEqual(report.inspects_nothing, [], "this check covered no files")
   ```

   `plan_check_test.py` already carries the equivalent as `TemplateTest`; once `PLAN.md` is the
   project's own, that class is the live check and only its docstring needs updating.

   This is also the moment to decide what the project's testing rule actually is, and write it
   into `AGENTS.md`'s bracketed note. A codebase adopting tests late writes characterization tests
   over existing behaviour where that is reasonably possible, and applies red-green-refactor to
   new work from then on.

9. **Scope the standing rules.** `.agents/rules/` holds one markdown file per rule about how work
   is done here, in plain markdown any agent reads. Go through them with the user and delete or
   edit the ones that do not fit — `tdd-workflow.md` in particular asks to be scoped, and keeping
   a rule that is unachievable on most tasks teaches an agent to ignore the whole directory.
   `python3 .agents/tools/rules.py`, run from the repository root, lists them.

   Do not copy these into an assistant's own persistent-rule store by hand. Render them:
   `.agents/adapters/` holds a script per assistant that generates its format from these files, so
   editing a rule stays a one-file change.

10. **Set up the optional adapters, or delete them.** See
    `.agents/adapters/claude-code/README.md`. Deleting the folder loses nothing that is enforced.

## Once it is running

- `index_check.py --accept` is not a way to make a failure go away. A file it would newly record
  is a file somebody forgot to index.
- A check that reports covering no files is a broken configuration, not a pass. The tools say so
  explicitly rather than exiting zero, because that failure mode is invisible otherwise.
- An entry naming a module that deliberately does not exist is written as prose, not in backticks,
  or listed in `NAMES_WITHOUT_CODE`. The checker reports an excuse whose name the code has since
  grown, because such an excuse hides exactly the rename it was meant to allow.
- When a rule turns out to matter, prefer adding a check that fails the suite over writing another
  paragraph nobody is required to read.
