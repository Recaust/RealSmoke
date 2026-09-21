#!/usr/bin/env python3
"""Everything in these tools that is particular to one project.

This is the only file a new project has to edit. The values below describe
RealSmoke, a C# Vintage Story mod: game-facing code under `RealSmoke/src`, the
JSON assets that wire that code into the game under `RealSmoke/assets`, the
tests under `RealSmoke.Tests`, and the Cake build under `CakeBuild`.

Nothing here is discovered automatically, on purpose. A tool that guesses which
directories hold source is a tool that quietly stops covering a directory the
day someone adds one, and the whole point of the index check is that it notices.
"""

import re

# Flipped to True once the values below describe this project rather than the
# placeholders the scaffold ships with. The checks refuse to run until it is,
# because every one of them would otherwise match no files and report success --
# a green check that inspected nothing is worse than no check at all.
CONFIGURED = True

# Where the agent-facing documents live, relative to the repository root. The
# tools locate INDEX.md, PLAN.md and the baseline inside it.
AGENT_DIRECTORY = ".agents"

# The directories the feature index is responsible for describing. A source file
# outside all of them is nobody's problem; a source file inside one must be named
# in INDEX.md or excused by the baseline.
#
# The asset subdirectories are listed individually rather than as
# `RealSmoke/assets`, because the patches and the entity definition are behaviour
# -- they are what attaches this mod's behaviours to the game's blocks -- while
# `assets/realsmoke/lang` is translation. A new translation should not fail the
# index check; a new patch should.
INDEXED_DIRECTORIES = (
    "RealSmoke/src",
    "RealSmoke.Tests",
    "RealSmoke/assets/realsmoke/entities",
    "RealSmoke/assets/realsmoke/patches",
    "RealSmoke/assets/realsmoke/config",
    "CakeBuild",
)

# The suffixes that make a file "source" for the purpose of that rule. Generated
# and vendored code is already excluded by whatever the project gitignores, since
# the file listing comes from git -- which is what keeps `bin/` and `obj/` out.
SOURCE_SUFFIXES = (".cs", ".json")

# The files scanned for identifiers when checking that a name the index mentions
# still exists somewhere. The JSON assets are in here because a patch names the
# behaviour class it attaches, so an entry in INDEX.md may legitimately point at
# a name that only appears in C# and JSON together. The shaders are in here
# because a GLSL function that mirrors a C# one is a seam no compiler checks, so
# the index naming both is the only thing holding the two copies together.
SYMBOL_SEARCH_SUFFIXES = SOURCE_SUFFIXES + (".sh", ".ps1", ".vsh", ".fsh")

# Only a backticked name ending in one of these is read as a file path, so that
# `WatchedAttributes.SetFloat` in the index stays prose and `EntitySmoke.cs`
# becomes a path to resolve. A reference ending in an extension missing from here
# is silently ignored, so add one whenever the project starts carrying a new kind
# of file worth indexing -- `.vsh` and `.fsh` are here ahead of the shader work
# described in PLAN.md for exactly that reason.
FILE_EXTENSIONS = (
    "cs", "csproj", "sln", "props",
    "json", "md", "sh", "ps1", "png", "vsh", "fsh",
)

# Directories never walked when checking whether a path still exists on disk.
# The file listing itself comes from git, so anything the project gitignores is
# already excluded and does not need repeating here; these are belt and braces
# for the build output, which is the one thing that reappears constantly.
UNSEARCHED_DIRECTORIES = {
    ".git", ".idea", "bin", "obj", "Releases", "__pycache__",
}

# Names the index uses for things that are designed but not built, so there is
# deliberately no code carrying them. Every other unmatched name is a rename the
# index missed. Drop an entry here the moment its feature ships -- the check
# reports an excuse whose name the code has since grown, because such an excuse
# hides exactly the rename it was meant to allow.
NAMES_WITHOUT_CODE = ()

# How a declaration is written in C#: modifiers, then attributes, then a return
# type that may itself be generic, and only then the name. Group 1 has to be the
# last identifier before the parenthesis or brace, never the first word on the
# line. definition_patterns_reference.md, beside this file, explains the shape;
# symbols_test.py is how you tell whether a change to these still works.
MODIFIER = (
    r"(?:public|private|protected|internal|static|virtual|override|sealed"
    r"|abstract|async|partial|readonly|const|extern|unsafe|new)\s+"
)

# A return or field type, which may be qualified, nullable, an array, or a
# generic whose arguments contain spaces -- `System.Func<object, Func<bool>>` is
# the form that a narrower pattern silently drops, and this project's
# configuration layer is made of them.
TYPE = r"[\w\.\?]+(?:<[^()=;{}]*>)?(?:\[\])?\s+"

DEFINITION_PATTERNS = (
    re.compile(rf"^\s*(?:{MODIFIER})*(?:class|struct|record|interface|enum)\s+(\w+)"),
    re.compile(rf"^\s*(?:{MODIFIER})+{TYPE}(\w+)\s*(?:<[^>]*>)?\s*\("),
    re.compile(rf"^\s*(?:{MODIFIER})+(\w+)\s*\("),
    re.compile(rf"^\s*(?:{MODIFIER})+{TYPE}(\w+)\s*(?:=>|\{{)"),
    re.compile(rf"^\s*(?:{MODIFIER})+{TYPE}(\w+)\s*(?:=|;)"),
)

# Deliberately empty. The obvious candidates in a Vintage Story mod are the
# engine's callbacks -- OnGameTick, Initialize, ToBytes -- but in this codebase
# those are the substance rather than the ceremony: OnGameTick *is* the smoke
# simulation. Hiding them would empty out the outline of every file worth
# reading.
IGNORED_DEFINITION_NAMES = frozenset()

# What starts a whole-line comment. Getting this wrong is the quiet failure the
# scaffold warns about: leaving `#` here would make the density check count zero
# comments in every C# file and pass forever.
COMMENT_PREFIXES = ("//",)

# The files the style rules apply to. JSON is excluded because it has no comment
# syntax, so a density limit over it measures nothing.
STYLE_SUFFIXES = (".cs",)
