# The importer's object test checks the objects it imports

## Why

`LegacyImporterTests.ImportAsync_WritesObjectData` has failed on every clean checkout, so each job has had to explain
that one red test is expected. Nothing is wrong with the importer. The test looks for an extra description on the
waterskin, and the fixture never had one. On a checkout with an old, empty `obj` folder in its build output the test
passed instead, because an import without objects made it return before checking anything. Now the suite is green when
the import works, and a red test means that something broke (#113).

## Shape

- The waterskin in `Fixtures/Legacy/0/objects/0.obj` has an extra description, in legacy's format:

  ```
  E
  waterskin~
  The leather is worn thin.
  ~
  ```

- The test expects exactly the ten objects of the fixture, where it used to return early if there were none.

## Choices

- **Fix the fixture, and keep the expectation.** Dropping it would also make the test pass, but then this test would no
  longer check that extra descriptions are imported.
- **Ten objects, and not just "some".** An import that reads only one of the two fixture files fails at once.
- **The importer is unchanged.** It still prefers an `obj` folder to `objects`, even an empty one. The test now says so
  by failing, and doesn't hide it.

## Scenarios

1. A clean checkout: the ten objects are imported, and every check in the test runs and passes.
2. An empty `obj` folder is left in the build output: the test fails with "Expected: 10, Actual: 0".

Both were tried by hand; the second by creating the folder in the test output.

## Not this time

The occasional failure in #99, and which folder the importer prefers.
