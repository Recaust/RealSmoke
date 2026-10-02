"""Tests for the symbol lookup, against this project's C# patterns.

Every assertion here names a declaration form `project_conventions.DEFINITION_PATTERNS`
must recognize. They are what tells you a change to that pattern set still works
before you trust the tool's output, so keep them all when you touch it. Three of
them cover the forms a narrower C# pattern set drops silently: a constructor, a
field whose generic type argument list contains a space, and an expression-bodied
property.
"""

import unittest

import symbols


MODULE = '''\
using System;
using System.Collections.Generic;

namespace RealSmoke;

public class Grid
{
    public const int CellStride = 64;

    private readonly Dictionary<long, List<Entity>> cells = new();

    public System.Func<object, Func<bool>> IsOccupiedFactory { get; set; }

    public static Func<Grid> Build = () => new Grid();

    public Grid()
    {
        Console.WriteLine("built");
    }

    private static long CellKey(int x, int y)
    {
        return x * CellStride + y;
    }

    public long Insert(Entity entity)
    {
        return CellKey(entity.X, entity.Y);
    }

    public List<Entity> QueryCircle(int x, int y, float radius)
    {
        return new List<Entity>();
    }

    public int Count => cells.Count;
}
'''

PATH = "RealSmoke/src/Gas/Grid.cs"

CLASS_LINE = 6
CONSTANT_LINE = 8
FIELD_LINE = 10
PROPERTY_LINE = 12
ASSIGNED_LAMBDA_LINE = 14
CONSTRUCTOR_LINE = 16
HELPER_LINE = 21
HELPER_USE_LINE = 28
INSERT_LINE = 26
METHOD_LINE = 31
EXPRESSION_PROPERTY_LINE = 36


def definitions():
    return symbols.definitions_in(MODULE, PATH)


def named(name):
    return [definition for definition in definitions() if definition.name == name]


def lines_named(name):
    return [definition.line for definition in named(name)]


class DefinitionsInTest(unittest.TestCase):
    def test_finds_a_public_method(self):
        self.assertEqual(lines_named("Insert"), [INSERT_LINE])

    def test_finds_a_file_local_helper(self):
        self.assertEqual(lines_named("CellKey"), [HELPER_LINE])

    def test_finds_a_method_returning_a_generic(self):
        self.assertEqual(lines_named("QueryCircle"), [METHOD_LINE])

    def test_finds_a_class(self):
        self.assertIn(CLASS_LINE, lines_named("Grid"))

    def test_finds_a_constructor(self):
        self.assertIn(CONSTRUCTOR_LINE, lines_named("Grid"))

    def test_finds_a_function_assigned_to_a_name(self):
        self.assertEqual(lines_named("Build"), [ASSIGNED_LAMBDA_LINE])

    def test_finds_a_file_level_constant(self):
        self.assertEqual(lines_named("CellStride"), [CONSTANT_LINE])

    def test_finds_a_field_whose_generic_type_contains_a_space(self):
        self.assertEqual(lines_named("cells"), [FIELD_LINE])

    def test_finds_a_property_whose_generic_type_contains_a_space(self):
        self.assertEqual(lines_named("IsOccupiedFactory"), [PROPERTY_LINE])

    def test_finds_an_expression_bodied_property(self):
        self.assertEqual(lines_named("Count"), [EXPRESSION_PROPERTY_LINE])

    def test_ignores_a_call_that_merely_mentions_a_name(self):
        self.assertEqual(named("WriteLine"), [])

    def test_ignores_a_using_directive(self):
        self.assertEqual(named("System"), [])

    def test_carries_the_file_each_definition_came_from(self):
        self.assertEqual({definition.file for definition in definitions()}, {PATH})


class ResolvesTest(unittest.TestCase):
    """A caller writes `Grid.Insert`; the file writes `public long Insert(`."""

    def test_matches_a_type_qualified_name_against_the_defining_file(self):
        self.assertTrue(symbols.resolves("Grid.Insert", named("Insert")[0]))

    def test_rejects_the_same_member_defined_by_a_different_file(self):
        self.assertFalse(symbols.resolves("Pool.Insert", named("Insert")[0]))

    def test_matches_a_bare_member_name_whatever_the_type(self):
        self.assertTrue(symbols.resolves("Insert", named("Insert")[0]))

    def test_matches_a_method_by_its_bare_name(self):
        self.assertTrue(symbols.resolves("QueryCircle", named("QueryCircle")[0]))

    def test_rejects_an_unrelated_name(self):
        self.assertFalse(symbols.resolves("QuerySwept", named("Insert")[0]))


class ReferenceLinesTest(unittest.TestCase):
    def test_reports_the_line_that_declares_the_symbol(self):
        found = symbols.reference_lines("Insert", MODULE, PATH)
        self.assertEqual([reference.line for reference in found], [INSERT_LINE])

    def test_does_not_report_a_name_that_only_appears_inside_a_longer_one(self):
        self.assertEqual(symbols.reference_lines("Key", MODULE, PATH), [])

    def test_reports_every_line_a_helper_is_used_on(self):
        found = symbols.reference_lines("CellKey", MODULE, PATH)
        self.assertEqual([reference.line for reference in found], [HELPER_LINE, HELPER_USE_LINE])


class OutlineTest(unittest.TestCase):
    def test_lists_the_declarations_a_file_makes_in_order(self):
        listed = [definition.name for definition in symbols.outline(MODULE, PATH)]
        self.assertEqual(listed, [
            "Grid", "CellStride", "cells", "IsOccupiedFactory", "Build", "Grid",
            "CellKey", "Insert", "QueryCircle", "Count",
        ])

    def test_leaves_out_the_entry_points_a_framework_calls_by_name(self):
        listed = symbols.outline(MODULE, PATH, ignored=frozenset({"Insert"}))
        self.assertNotIn("Insert", [definition.name for definition in listed])


if __name__ == "__main__":
    unittest.main()
