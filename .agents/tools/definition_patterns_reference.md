# Writing `DEFINITION_PATTERNS` for your language

`symbols.py` finds declarations with a list of regular expressions, each matched against the
start of a line, each capturing the declared name in **group 1**. The sets below are starting
points, not drop-in answers: copy the one for your language into
[project_conventions.py](project_conventions.py), then rewrite `symbols_test.py`'s `MODULE`
fixture in that language and run the suite. Every assertion in that file names a declaration form
the patterns must find, and a green run is how you know the set works before you trust the tool.

Two things decide whether a set behaves:

- **Order matters.** The first pattern that matches a line wins, so put the most specific first.
  A type declaration must come before a method pattern that would also match it.
- **Patterns should under-match rather than over-match.** A missed declaration shows up as one
  absent line in an outline. A pattern that matches every assignment turns every outline into
  noise and makes the tool not worth running.

Verify with `python3 .agents/tools/symbols.py --outline <a real file>`, run from the repository
root, against a file you know well. Compare what it lists to what the file declares.

## C# and other languages that put the name last

This is the hard case: modifiers, attributes, a return type and generics all precede the name, so
group 1 has to be the last identifier before the parenthesis or brace rather than the first one on
the line.

```python
MODIFIER = r"(?:public|private|protected|internal|static|virtual|override|sealed|abstract|async|partial|readonly|const|extern|unsafe|new)\s+"
TYPE = r"[\w\.\?]+(?:<[^()=;{}]*>)?(?:\[\])?\s+"

DEFINITION_PATTERNS = (
    re.compile(rf"^\s*(?:{MODIFIER})*(?:class|struct|record|interface|enum)\s+(\w+)"),
    re.compile(rf"^\s*(?:{MODIFIER})+{TYPE}(\w+)\s*(?:<[^>]*>)?\s*\("),
    re.compile(rf"^\s*(?:{MODIFIER})+(\w+)\s*\("),
    re.compile(rf"^\s*(?:{MODIFIER})+{TYPE}(\w+)\s*(?:=>|\{{)"),
    re.compile(rf"^\s*(?:{MODIFIER})+{TYPE}(\w+)\s*(?:=|;)"),
)
```

In order: type declarations; methods; constructors; properties, including expression-bodied
ones; then fields and constants.

Two details decide whether this set is worth running, and both were found by measuring it against
a real C# project rather than by reading it:

- **A constructor has no return type**, so the method pattern cannot match one — `public Grid()`
  has nothing between the modifier and the name. It needs the separate third pattern, placed
  after the method pattern so that a method still matches as a method rather than having its
  return type read as a constructor name.
- **`TYPE` must let a generic argument list contain spaces.** Writing it as a single character
  class, `[\w<>,\[\]\?\.]+`, silently drops every member typed
  `Dictionary<string, ICompiledConfig>` or `System.Func<object, Func<bool>>`, because the space
  after the comma ends the match. A codebase with a generic-heavy layer loses that whole layer
  from its outlines and never says so.

Note that an attribute on its own line (`[HarmonyPatch]`) is not a declaration and is correctly
skipped — only an attribute written inline before the modifiers needs the extra
`(?:\[.*\]\s*)?` prefix. Expression-bodied accessors (`protected set => ...`) are also skipped,
which is deliberate: they are part of the property above them, not declarations of their own.

Java and Kotlin follow the same shape; drop the keywords their grammars do not have.

## TypeScript and JavaScript

```python
DEFINITION_PATTERNS = (
    re.compile(r"^\s*(?:export\s+)?(?:abstract\s+)?(?:class|interface|type|enum)\s+(\w+)"),
    re.compile(r"^\s*(?:export\s+)?(?:async\s+)?function\s*\*?\s*(\w+)\s*[<(]"),
    re.compile(r"^\s*(?:export\s+)?(?:const|let|var)\s+(\w+)\s*(?::[^=]+)?=\s*(?:async\s*)?(?:function|\([^)]*\)\s*(?::[^=]+)?=>|<)"),
    re.compile(r"^\s*(?:export\s+)?(?:const|let|var)\s+([A-Z][A-Z0-9_]+)\s*(?::|=)"),
    re.compile(r"^\s{2,}(?:public\s+|private\s+|protected\s+)?(?:static\s+)?(?:async\s+)?(\w+)\s*\([^)]*\)\s*[:{]"),
)
```

The last one picks up class methods by their indentation, which is the only thing distinguishing
them from a call. It will occasionally match an indented call that spans lines; that is the
under-match/over-match tradeoff, and dropping it is reasonable if the noise annoys you.

## Go

```python
DEFINITION_PATTERNS = (
    re.compile(r"^func\s+\([^)]*\)\s*(\w+)\s*\("),
    re.compile(r"^func\s+(\w+)\s*[<(\[]"),
    re.compile(r"^type\s+(\w+)\s"),
    re.compile(r"^(?:const|var)\s+(\w+)\s"),
)
```

The method form must precede the plain function form, or the receiver swallows the name.

## Ruby

```python
DEFINITION_PATTERNS = (
    re.compile(r"^\s*(?:class|module)\s+([\w:]+)"),
    re.compile(r"^\s*def\s+(?:self\.)?([\w?!=]+)"),
    re.compile(r"^\s*([A-Z][A-Z0-9_]+)\s*="),
)
```

## Rust

```python
DEFINITION_PATTERNS = (
    re.compile(r"^\s*(?:pub(?:\([^)]*\))?\s+)?(?:async\s+)?(?:unsafe\s+)?fn\s+(\w+)"),
    re.compile(r"^\s*(?:pub(?:\([^)]*\))?\s+)?(?:struct|enum|trait|type|union)\s+(\w+)"),
    re.compile(r"^\s*(?:pub(?:\([^)]*\))?\s+)?(?:const|static)\s+(?:mut\s+)?(\w+)"),
    re.compile(r"^\s*impl(?:<[^>]*>)?\s+(?:\w+\s+for\s+)?(\w+)"),
)
```

## Lua

```python
DEFINITION_PATTERNS = (
    re.compile(r"^\s*local\s+function\s+([\w.:]+)\s*\("),
    re.compile(r"^\s*function\s+([\w.:]+)\s*\("),
    re.compile(r"^\s*(?:local\s+)?([\w.]+)\s*=\s*function\s*\("),
    re.compile(r"^local\s+([A-Z][A-Z0-9_]+)\s*="),
)
```

## Qualified lookups

`symbols.py` resolves `grid.insert` by comparing `grid` to the defining file's stem and `insert`
to the declaration's name. That works where a module is referred to by its filename. In a language
where the qualifier is a namespace or class name unrelated to the filename, qualified lookups will
miss; bare-name lookups (`symbols.py insert`) still work, and are what you will use.

If the codebase habitually names the file after the type it declares — as C# does — qualified
lookups work as well as they do anywhere.
