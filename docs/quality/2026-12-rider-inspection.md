# Rider inspection classification · December 2026

Rider's **Inspect Code** over `BookProof.slnx` reported 33,503 findings in 168 inspection types. Every
reported file exists at `8ee06a5`. This page assigns each type a decision and an issue, so that the next
inspection can report zero. The export lists files and messages without line numbers; Rider or `jb
inspectcode` gives the positions.

| Severity | Reported |
| --- | ---: |
| Warning | 4,460 |
| Suggestion | 1,600 |
| Hint | 27,298 |
| Hidden compiler diagnostics (do not show) | 145 |

## What the number is made of

- **8,523 are second copies.** `BookProof.SingleView` compiles the desktop sources as linked files and Rider
  inspects them once per project. The counts below are sites, counted once per source line.
- **17,011 sites are allocation markers** of the Heap Allocations Viewer plugin, which is a viewer and not a
  set of defects.
- **7,969 sites remain**, 5,019 in `src` and 2,950 in `tests`.

## Decisions

A finding is turned off only where a recorded repository rule, a tested policy or the nature of the tool
contradicts it, and the reason is written beside the setting. Everything else is changed in code and the
inspection stays on.

| Decision | Meaning | Sites |
| --- | --- | ---: |
| fix | The code changes; the inspection stays enabled. | 3,412 |
| pin and fix | A style value is pinned in the shared profile to the repository rule and the remaining sites are fixed. | 3,536 |
| configure | The shared profile stops reporting it, with the reason recorded. | 17,965 |
| review, then configure | Each site is read and improved where that helps; the hint is then turned off because it is a choice, not a defect. | 48 |
| existing issue | Already tracked by an open technical debt issue. | 19 |

## Issues

In working order. The first five make the report trustworthy; the rest change code.

| Issue | Finding | Sites | `src` | `tests` | After |
| --- | --- | ---: | ---: | ---: | --- |
| [TD-43](https://github.com/VasoliChatGPTOrg/BookProof/issues/489) | A Rider inspection reports 33,503 findings and no shared profile or gate defines zero |  |  |  |  |
| [TD-44](https://github.com/VasoliChatGPTOrg/BookProof/issues/490) | The Heap Allocations plugin lists 23,236 allocation sites as findings | 17,011 | 9,627 | 7,384 | TD-43 |
| [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | Shared desktop sources are inspected twice through BookProof.SingleView | 162 | 161 | 1 | TD-43 |
| [TD-46](https://github.com/VasoliChatGPTOrg/BookProof/issues/493) | Three inspection defaults contradict recorded repository rules in 2,404 places | 2,404 | 2,180 | 224 | TD-43 |
| [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Test projects are inspected with product rules for precision, localization and performance | 411 | 0 | 411 | TD-43 |
| [TD-48](https://github.com/VasoliChatGPTOrg/BookProof/issues/495) | Twenty-one asynchronous UI handlers run as async void | 21 | 21 | 0 | TD-43, TD-45 |
| [TD-49](https://github.com/VasoliChatGPTOrg/BookProof/issues/496) | Closures read variables that are later modified or disposed in 57 places | 57 | 28 | 29 | TD-43, TD-45 |
| [TD-50](https://github.com/VasoliChatGPTOrg/BookProof/issues/497) | Seventy-six formatting, parsing and comparison calls leave culture implicit | 76 | 28 | 48 | TD-43 |
| [TD-51](https://github.com/VasoliChatGPTOrg/BookProof/issues/498) | Seventy-seven null checks contradict the nullable annotations | 77 | 61 | 16 | TD-43 |
| [TD-52](https://github.com/VasoliChatGPTOrg/BookProof/issues/499) | Options binding and JSON serialization by reflection hide 39 members from analysis | 39 | 39 | 0 | TD-43, TD-45 |
| [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | Eighty-one constructs are flagged as possible defects and need a decision per site | 81 | 66 | 15 | TD-43, TD-45 |
| [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) | Seventy-eight members, parameters, locals and assignments are unused | 78 | 56 | 22 | TD-43, TD-45, TD-52 |
| [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) | 230 members are more visible or more mutable than their use | 230 | 130 | 100 | TD-43, TD-45, TD-52 |
| [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) | Names break the casing rules and locals hide members in 145 places | 145 | 78 | 67 | TD-43, TD-45 |
| [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | Regular expressions, native imports and collection calls skip compile-time generation in 93 places | 93 | 88 | 5 | TD-43 |
| [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) | 584 redundant qualifiers, usings, casts and style deviations await one tool pass | 584 | 454 | 130 | TD-43, TD-45, TD-46 |
| [TD-59](https://github.com/VasoliChatGPTOrg/BookProof/issues/506) | Target-typed object creation is flagged 1,483 times because its style is not pinned | 1,483 | 865 | 618 | TD-43, TD-45 |
| [TD-60](https://github.com/VasoliChatGPTOrg/BookProof/issues/507) | 668 null and type checks are written as chains instead of patterns | 668 | 138 | 530 | TD-43, TD-45 |
| [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) | 306 branches nest or repeat where a guard clause, switch or null propagation is the rule | 306 | 268 | 38 | TD-43, TD-45 |
| [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) | 288 expressions use an older form than the pinned language offers | 288 | 189 | 99 | TD-43, TD-45 |
| [TD-63](https://github.com/VasoliChatGPTOrg/BookProof/issues/510) | Local functions are declared mid-method in 342 places | 342 | 148 | 194 | TD-43, TD-45, TD-58 |
| [TD-64](https://github.com/VasoliChatGPTOrg/BookProof/issues/511) | 198 test files declare no namespace | 198 | 0 | 198 | TD-43, TD-46 |
| [TD-65](https://github.com/VasoliChatGPTOrg/BookProof/issues/512) | Tests throw System.Exception and call synchronous I/O in asynchronous scenarios in 207 places | 207 | 2 | 205 | TD-43, TD-47 |
| [TD-38](https://github.com/VasoliChatGPTOrg/BookProof/issues/484) | Open before this classification | 5 | 5 | 0 | |
| [TD-40](https://github.com/VasoliChatGPTOrg/BookProof/issues/486) | Open before this classification | 4 | 4 | 0 | |
| [TD-42](https://github.com/VasoliChatGPTOrg/BookProof/issues/488) | Open before this classification | 10 | 10 | 0 | |

The compiler rule severities that these issues settle belong to the analyzer policy of
[TD-39](https://github.com/VasoliChatGPTOrg/BookProof/issues/485).

## Choices for the owner

Four decisions are style choices where either answer is consistent. Each issue states a recommendation and the
alternative; decide before the work starts, because the outcomes do not mix.

- **Object creation** ([TD-59](https://github.com/VasoliChatGPTOrg/BookProof/issues/506)): pin target-typed
  `new` where the type is not evident, as the code does 2,267 times, or require the explicit type at the 1,483
  reported sites.
- **Local functions** ([TD-63](https://github.com/VasoliChatGPTOrg/BookProof/issues/510)): move them after the
  method's statements, as the tool asks, or keep them beside their use and turn both hints off.
- **Loops and LINQ** ([TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508)): convert the sites
  that read better and turn the three hints off, or convert all 28.
- **Test namespaces** ([TD-64](https://github.com/VasoliChatGPTOrg/BookProof/issues/511)): add a file-scoped
  namespace to the test files, or declare the test projects as global-namespace projects.
  [#492](https://github.com/VasoliChatGPTOrg/BookProof/issues/492), opened the same day, requires a
  `Vipl.`-prefixed namespace in every first-party project, which decides this for the first option and names
  the namespace to add.

## Method and limits

The export was parsed into one record per finding and each file path was mapped to the repository. A finding
reported for a linked file was merged with the same message in the owning project; a message that appears only
in the single-view reading was kept as a separate group. Every remaining finding was then assigned by
inspection type and, where one type has more than one cause, by project or folder. The sums on this page add
up to the export.

Three things are not established by this page and are settled by the first issue:

- **Positions.** The export has none, so a count is per file and message. Line numbers in the issues come from
  reading the code at `8ee06a5`.
- **Setting names.** Each exclusion is described by what it must do. The exact `.editorconfig` key or shared
  setting is confirmed when the command-line inspection first runs with it, because a key that the tool
  ignores would leave the finding in place.
- **Plugin findings.** The command-line inspection does not load the Heap Allocations Viewer plugin, so its
  absence can only be confirmed in Rider.

## Every inspection type

*Reported* is the number in the export. *Sites* is the number after duplicates are removed, split where one
type goes to more than one issue.

### Suggestion · Common Practices and Code Improvements

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Member can be made private | 200 | 113 | configure | [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | The member is internal for BookProof.App.Tests; the single-view compilation has no such consumer. |
|  |  | 68 | fix | [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) | Narrow to private. |
| Property can be made init-only | 43 | 42 | fix | [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) | Workspace and layout state objects: replace set with init where nothing assigns after construction; keep the serialized shape. |
|  |  | 1 | configure | [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | Context-only finding. |
| Member can be made protected | 3 | 3 | fix | [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) | SingleViewWindow members used only by derived windows. |
| Field can be made readonly | 2 | 1 | fix | [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) |  |
| Auto-property can be made get-only | 16 | 6 | fix | [TD-52](https://github.com/VasoliChatGPTOrg/BookProof/issues/499) | Options are assigned by the configuration binder; make the binding visible to analysis. |
|  |  | 3 | fix | [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) |  |
|  |  | 1 | configure | [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | Context-only finding. |
| Method has async overload | 89 | 87 | fix | [TD-65](https://github.com/VasoliChatGPTOrg/BookProof/issues/512) | Await the asynchronous overload in asynchronous scenarios. |
|  |  | 2 | existing issue | [TD-42](https://github.com/VasoliChatGPTOrg/BookProof/issues/488) | Archive paths, already tracked. |
| Method supports cancellation | 13 | 13 | fix | [TD-65](https://github.com/VasoliChatGPTOrg/BookProof/issues/512) | Forward the token that is already in scope. |
| Replace with single call to Count(..) | 1 | 1 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Simplify LINQ expression (use 'All') | 22 | 20 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Prefer using concrete value over 'default' or 'new()' | 9 | 8 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) | CancellationToken.None states the intent. |
| Use method Any() | 1 | 1 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Change lock field type to 'System.Threading.Lock' | 6 | 3 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) | Three Gate fields in the preference and crash stores. |
| Method has async overload with cancellation support | 4 | 4 | existing issue | [TD-42](https://github.com/VasoliChatGPTOrg/BookProof/issues/488) | The same four archive sites CA1849 names. |
| Dictionary lookup can be simplified with 'GetValueOrDefault' | 1 | 1 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Replace with single call to LastOrDefault(..) | 1 | 1 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |

### Suggestion · Redundancies in Symbol Declarations

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Type member is never used | 32 | 21 | configure | [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | Used by BookProof.App.Tests only. |
|  |  | 8 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) | Delete, or name the reflection or test consumer. |
| Unused parameter | 2 | 2 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) | App.SingleView.cs. |
| Method return value is never used | 2 | 2 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) | Return void or use the result. |

### Suggestion · Potential Code Quality Issues

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Non-accessed field | 1 | 1 | configure | [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | PositionStatusTask is read by BookProof.App.Tests. |
| Avoid using 'async' for methods and functions with the 'void' return type | 2 | 1 | fix | [TD-48](https://github.com/VasoliChatGPTOrg/BookProof/issues/495) | CloseButtonClicked local function. |

### Suggestion · Language Usage Opportunities

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Merge null/pattern checks into complex pattern | 706 | 651 | fix | [TD-60](https://github.com/VasoliChatGPTOrg/BookProof/issues/507) |  |
| Convert into 'await using' statement or declaration | 54 | 50 | fix | [TD-65](https://github.com/VasoliChatGPTOrg/BookProof/issues/512) |  |
|  |  | 4 | existing issue | [TD-42](https://github.com/VasoliChatGPTOrg/BookProof/issues/488) | The archive streams of the same asynchronous paths. |
| Use UTF-8 string literal | 44 | 44 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) | Test fixtures only. |
| Use object or collection initializer when possible | 16 | 11 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Merge nested property patterns | 6 | 6 | fix | [TD-60](https://github.com/VasoliChatGPTOrg/BookProof/issues/507) |  |
| Convert lambda expression into method group | 68 | 40 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Use collection expression syntax | 22 | 16 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Convert into lambda expression | 2 | 1 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Replace with 'field' keyword | 4 | 2 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) | Ordinary property storage only, never a styled property. |
| Replace 'SequenceEqual' with constant pattern | 1 | 1 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Use 'with' expression to copy record | 2 | 2 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |

### Suggestion · Redundancies in Code

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Resource is overridden with identical value | 209 | 107 | configure | [TD-46](https://github.com/VasoliChatGPTOrg/BookProof/issues/493) | tests/ci/test_localization.py requires both catalogs to hold the same entries; names, formats and templates read the same in both languages. |
| Redundant [AttributeUsage] attribute property assignment | 2 | 1 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Redundant type declaration body | 5 | 3 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Subpattern that always matches is redundant | 1 | 1 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |

### Suggestion · Syntax Style

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Join or separate 'var' in deconstruction declarations | 8 | 6 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |

### Warning · Potential Code Quality Issues

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Auto-property accessor is never used | 69 | 19 | configure | [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | Task properties awaited by BookProof.App.Tests. |
|  |  | 18 | fix | [TD-52](https://github.com/VasoliChatGPTOrg/BookProof/issues/499) | init accessors are called by the configuration binder through reflection. |
|  |  | 11 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) | Remove the accessor or name its consumer. |
| Non-accessed positional property | 30 | 15 | fix | [TD-52](https://github.com/VasoliChatGPTOrg/BookProof/issues/499) | Report records are read by the JSON serializer through reflection. |
|  |  | 13 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) | Drop the component or use it. |
| Local variable hides member | 32 | 32 | fix | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) | Caused by the lower-case suite members window, project, root, failed. |
| Equality comparison of floating point numbers | 210 | 192 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Tests compare values that were assigned, not computed; a tolerance would hide a changed size. |
|  |  | 9 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | Nine layout comparisons: name the tolerance or state the exact-value invariant. |
| Collection is never updated | 3 | 3 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) |  |
| Return value of pure method is not used | 5 | 5 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | A check whose result is dropped asserts nothing. |
| Element is localizable | 33 | 33 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Runner output is developer text in English by repository rule; only the two product catalogs are localizable. |
| Access to disposed captured variable | 17 | 16 | fix | [TD-49](https://github.com/VasoliChatGPTOrg/BookProof/issues/496) |  |
| Variable in local function hides variable from outer scope | 21 | 14 | fix | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) |  |
| Collection content is never queried | 1 | 1 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) |  |
| Parameter hides member | 15 | 15 | fix | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) |  |
| 'with' expression modifies all accessible instance members | 4 | 3 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) |  |
| Possible multiple enumeration | 14 | 12 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) |  |
| Access to modified captured variable | 49 | 36 | fix | [TD-49](https://github.com/VasoliChatGPTOrg/BookProof/issues/496) |  |
| Local function hides method | 12 | 8 | fix | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) |  |
|  |  | 3 | configure | [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | Hides a member of the single-view Window stand-in only. |
| Disposal of a variable already captured by the 'using' statement | 4 | 3 | fix | [TD-49](https://github.com/VasoliChatGPTOrg/BookProof/issues/496) |  |
| Path error | 2 | 2 | configure | [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | The linked App.axaml is resolved against the single-view project folder. |
| Possible unintended reference comparison | 2 | 1 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | DockWorkspace. |
| Avoid using 'async' lambda when delegate type returns 'void' | 40 | 20 | fix | [TD-48](https://github.com/VasoliChatGPTOrg/BookProof/issues/495) |  |
| Co-variant array conversion | 15 | 12 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) |  |
| Do not use object initializer for 'using' variable | 4 | 2 | fix | [TD-49](https://github.com/VasoliChatGPTOrg/BookProof/issues/496) |  |
| Invalid XML documentation comment | 21 | 14 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | Document every parameter or none. |
| Member initialized value ignored | 2 | 1 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) |  |
| Member hides static member from outer class | 12 | 11 | fix | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) |  |
| Suspicious use of variable with discard-like name | 2 | 1 | fix | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) |  |

### Warning · Common Practices and Code Improvements

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Type with suspicious equality is used in a record | 6 | 6 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | Collections inside records compare by reference. |
| Invocation is culture-sensitive | 6 | 6 | fix | [TD-50](https://github.com/VasoliChatGPTOrg/BookProof/issues/497) |  |
| Usage of default struct equality | 1 | 1 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) |  |
| Access to a static member of a type via a derived type | 12 | 6 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| String ordering is culture-sensitive | 5 | 4 | fix | [TD-50](https://github.com/VasoliChatGPTOrg/BookProof/issues/497) |  |

### Warning · Constraints Violations

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Namespace does not correspond to file location | 456 | 258 | configure | [TD-46](https://github.com/VasoliChatGPTOrg/BookProof/issues/493) | docs/ARCHITECTURE-REVIEW.md records one BookProof.Core namespace across responsibility folders. |
|  |  | 198 | fix | [TD-64](https://github.com/VasoliChatGPTOrg/BookProof/issues/511) | Test suites declare no namespace. |
| Inconsistent Naming | 76 | 60 | fix | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) | One abbreviation (OS, as in the framework) is configured; the rest are renamed. |

### Warning · Syntax Style

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Use preferred braces style | 2,815 | 2,039 | pin and fix | [TD-46](https://github.com/VasoliChatGPTOrg/BookProof/issues/493) | 2,031 "redundant braces" contradict the brace rule the style command enforces; 8 "missing braces" are fixed. |

### Warning · Redundancies in Code

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Redundant explicit type in array creation | 5 | 5 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Redundant using directive | 109 | 76 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Redundant name qualifier | 117 | 75 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Redundant argument with default value | 26 | 19 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Expression is always 'true' or 'false' according to nullable reference types' annotations | 45 | 33 | fix | [TD-51](https://github.com/VasoliChatGPTOrg/BookProof/issues/498) |  |
| Redundant cast | 26 | 20 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Redundant control flow jump statement | 1 | 1 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Conditional access qualifier expression is not null according to nullable reference types' annotations | 34 | 28 | fix | [TD-51](https://github.com/VasoliChatGPTOrg/BookProof/issues/498) |  |
| Redundant boolean comparison | 2 | 2 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Assignment is not used | 16 | 9 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) |  |
| Redundant type arguments of method | 12 | 8 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Redundant type check in a pattern | 1 | 1 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Conditional access qualifier expression is known to be null or not null | 1 | 1 | fix | [TD-51](https://github.com/VasoliChatGPTOrg/BookProof/issues/498) |  |
| Redundant nullable warning suppression expression | 11 | 11 | fix | [TD-51](https://github.com/VasoliChatGPTOrg/BookProof/issues/498) |  |
| Redundant anonymous type property explicit name | 4 | 3 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| '??' condition is never null according to nullable reference types' annotations | 8 | 4 | fix | [TD-51](https://github.com/VasoliChatGPTOrg/BookProof/issues/498) |  |
| Private field can be converted into local variable | 2 | 1 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) |  |
| Redundant explicit tuple component name | 9 | 9 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |

### Warning · Redundancies in Symbol Declarations

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Unused local variable | 9 | 7 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) |  |
| Unused parameter | 17 | 15 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) |  |
| Type member is never used | 5 | 3 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) |  |
| Redundant 'partial' modifier on type declaration | 2 | 1 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | PdfTextReader becomes a real partial when its imports are generated. |
| Parameter is only used for precondition check | 2 | 2 | fix | [TD-54](https://github.com/VasoliChatGPTOrg/BookProof/issues/501) |  |

### Hint · Common Practices and Code Improvements

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Member can be made static (shared) | 34 | 27 | fix | [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) |  |
| Put local function after 'return' or 'continue' | 344 | 271 | fix | [TD-63](https://github.com/VasoliChatGPTOrg/BookProof/issues/510) |  |
| Convert local variable or field into constant | 78 | 78 | fix | [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) | Mostly literal fixtures in tests. |
| Add explicit 'return' or 'continue' before local functions | 120 | 71 | fix | [TD-63](https://github.com/VasoliChatGPTOrg/BookProof/issues/510) |  |
| Cast expression can be replaced with lambda return type | 8 | 5 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Cast expression can be replaced with explicit variable type | 1 | 1 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |

### Hint · Language Usage Opportunities

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Replace auto-property with computed property | 8 | 4 | fix | [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) | FilePatterns: constant compositions become constants. |
| Use collection expression syntax | 139 | 99 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Replace ternary expression with 'switch' expression | 17 | 13 | fix | [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) |  |
| Convert 'if' statement into 'switch' | 106 | 72 | fix | [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) |  |
| Inline temporary variable | 15 | 11 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Invert 'if' statement to reduce nesting | 209 | 135 | fix | [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) | The repository rule is guard clauses and shallow nesting. |
| Loop can be converted into LINQ-expression | 22 | 18 | review, then configure | [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) | Equivalent forms: a loop or a query is chosen per routine, and Core keeps loops on its diff, index and layout paths. Convert the sites that read better, then turn the hint off. |
| Merge null/pattern/value checks into 'or'/'and' patterns | 6 | 5 | fix | [TD-60](https://github.com/VasoliChatGPTOrg/BookProof/issues/507) |  |
| Part of foreach loop can be converted into LINQ-expression but another 'GetEnumerator' method will be used | 4 | 3 | configure | [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) | The hint itself warns that the conversion changes which enumerator runs. |
| 'if-return' statement can be rewritten as 'return' statement | 44 | 38 | fix | [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) |  |
| Convert property into auto-property (when possible) | 7 | 4 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Replace if statement with null-propagating code | 34 | 18 | fix | [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) |  |
| Convert property into auto-property with private setter | 2 | 1 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Use deconstruction | 7 | 5 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Use alias | 4 | 2 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) | The NativeEditor alias that separates AvaloniaEdit from the Core editor. |
| Convert 'as' expression type check and the following null check into negated pattern matching | 4 | 2 | fix | [TD-60](https://github.com/VasoliChatGPTOrg/BookProof/issues/507) |  |
| Merge sequential checks into single conditional access check | 4 | 3 | fix | [TD-60](https://github.com/VasoliChatGPTOrg/BookProof/issues/507) |  |
| Use raw string | 8 | 8 | fix | [TD-62](https://github.com/VasoliChatGPTOrg/BookProof/issues/509) |  |
| Foreach loop can be converted into LINQ-expression but another 'GetEnumerator' method will be used | 7 | 7 | configure | [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) | The hint itself warns that the conversion changes which enumerator runs. |
| Merge negated null/pattern checks into complex pattern | 1 | 1 | fix | [TD-60](https://github.com/VasoliChatGPTOrg/BookProof/issues/507) |  |

### Hint · [Heap Allocations Plugin] Allocation hints

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Object allocation (evident) | 5,544 | 3,823 | configure | [TD-44](https://github.com/VasoliChatGPTOrg/BookProof/issues/490) | A viewer, not a finding: it marks every allocation site. Review the five boxing sites in src once, then show none of them in the shared profile. |
| Object allocation | 7,905 | 6,287 | configure | [TD-44](https://github.com/VasoliChatGPTOrg/BookProof/issues/490) | A viewer, not a finding: it marks every allocation site. Review the five boxing sites in src once, then show none of them in the shared profile. |
| Delegate allocation | 5,943 | 4,214 | configure | [TD-44](https://github.com/VasoliChatGPTOrg/BookProof/issues/490) | A viewer, not a finding: it marks every allocation site. Review the five boxing sites in src once, then show none of them in the shared profile. |
| Closure allocation | 2,128 | 1,571 | configure | [TD-44](https://github.com/VasoliChatGPTOrg/BookProof/issues/490) | A viewer, not a finding: it marks every allocation site. Review the five boxing sites in src once, then show none of them in the shared profile. |
| Object allocation (possible) | 1,697 | 1,100 | configure | [TD-44](https://github.com/VasoliChatGPTOrg/BookProof/issues/490) | A viewer, not a finding: it marks every allocation site. Review the five boxing sites in src once, then show none of them in the shared profile. |
| Boxing allocation | 17 | 15 | configure | [TD-44](https://github.com/VasoliChatGPTOrg/BookProof/issues/490) | A viewer, not a finding: it marks every allocation site. Review the five boxing sites in src once, then show none of them in the shared profile. |
| Boxing allocation (possible) | 2 | 1 | configure | [TD-44](https://github.com/VasoliChatGPTOrg/BookProof/issues/490) | A viewer, not a finding: it marks every allocation site. Review the five boxing sites in src once, then show none of them in the shared profile. |

### Hint · Syntax Style

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Use preferred style of 'new' expression when created type is not evident | 1,840 | 1,483 | pin and fix | [TD-59](https://github.com/VasoliChatGPTOrg/BookProof/issues/506) | Pin the style the code already uses 2,267 times, then convert whatever the pinned value reports. |
| Use preferred 'var' style | 20 | 14 | pin and fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) | Pin the var preference in .editorconfig and fix the fourteen deviations. |
| Arrange null checking pattern | 2 | 2 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Remove redundant parentheses | 67 | 46 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Use explicit or implicit modifier definition for type members | 7 | 7 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Add/remove qualifier for static members | 515 | 263 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Use preferred style for trailing comma before new line in multiline lists | 2 | 1 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |

### Hint · Roslyn Analyzers

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Use char overload | 5 | 5 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
| Do not use Enumerable methods on indexable collections | 46 | 22 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | CA1826. |
|  |  | 14 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
| Avoid constant arrays as arguments | 156 | 156 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
| Cache and reuse 'JsonSerializerOptions' instances | 2 | 1 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
|  |  | 1 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | CA1869. |
| Avoid using 'Enumerable.Any()' extension method | 4 | 3 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
|  |  | 1 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | CA1860. |
| Use Length/Count property instead of Count() when available | 3 | 2 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
|  |  | 1 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | CA1829. |
| Convert to 'GeneratedRegexAttribute'. | 24 | 23 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | SYSLIB1045. |
|  |  | 1 | configure | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | The generator project targets netstandard2.0, where the attribute does not exist. |
| Use char literal for a single character lookup | 1 | 1 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
| Do not use Count() or LongCount() when Any() can be used | 1 | 1 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
| Use 'Regex.Count' | 2 | 2 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
| Use the 'StringComparison' method overloads to perform case-insensitive string comparisons | 4 | 3 | fix | [TD-50](https://github.com/VasoliChatGPTOrg/BookProof/issues/497) | CA1862 in PageLabels. |
|  |  | 1 | configure | [TD-47](https://github.com/VasoliChatGPTOrg/BookProof/issues/494) | Performance analyzers are off in test projects: a test runs once and keeps its expected values beside the assertion. |
| Mark members as static | 6 | 4 | fix | [TD-55](https://github.com/VasoliChatGPTOrg/BookProof/issues/502) | CA1822. |
| Use concrete types when possible for improved performance | 50 | 30 | review, then configure | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | CA1859 trades a declared read-only or Control contract for devirtualization. Apply it to private helpers where no contract is lost, then turn it off. |
|  |  | 1 | configure | [TD-45](https://github.com/VasoliChatGPTOrg/BookProof/issues/491) | Context-only finding. |
| Prefer the 'IDictionary.TryGetValue(TKey, out TValue)' method | 2 | 1 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | CA1854. |
| Use 'LibraryImportAttribute' instead of 'DllImportAttribute' to generate P/Invoke marshalling code at compile time | 18 | 9 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | SYSLIB1054: nine PDFium imports. |
| CancellationToken parameters must come last | 8 | 7 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | CA1068: seven signatures. |
| Use ArgumentOutOfRangeException throw helper | 2 | 1 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | CA1512. |

### Hint · Redundancies in Code

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Redundant boolean comparison | 9 | 6 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Redundant empty argument list on object creation expression | 2 | 2 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Redundant 'object.ToString()' call for value types | 3 | 2 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |
| Remove redundant pattern-matching parentheses | 7 | 5 | fix | [TD-58](https://github.com/VasoliChatGPTOrg/BookProof/issues/505) |  |

### Hint · Potential Code Quality Issues

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Tail recursive call can be replaced with loop | 10 | 6 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | C# guarantees no tail call; depth follows the input. |
| Duplicated sequential 'if' branches | 3 | 2 | fix | [TD-61](https://github.com/VasoliChatGPTOrg/BookProof/issues/508) |  |
| Some values of the enum are not processed inside 'switch' statement and are handled via default section | 3 | 2 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | List the members so the compiler reports a new one. |
| Some values of the enum are not processed inside 'switch' expression and are handled via exception in default arm | 3 | 3 | fix | [TD-53](https://github.com/VasoliChatGPTOrg/BookProof/issues/500) | List the members so the compiler reports a new one. |

### Hint · Unknown group

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Unknown issue | 2 | 1 | fix | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | SYSLIB1044: the BookSvg paint pattern falls back to a runtime regex because of a case-insensitive backreference. |

### Do not show · Roslyn Analyzers

| Inspection | Reported | Sites | Decision | Issue | Reason or note |
| --- | ---: | ---: | --- | --- | --- |
| Do not raise reserved exception types | 58 | 57 | fix | [TD-65](https://github.com/VasoliChatGPTOrg/BookProof/issues/512) | CA2201: 56 test sites throw System.Exception, one in CrashReporting. |
| Specify IFormatProvider | 27 | 27 | fix | [TD-50](https://github.com/VasoliChatGPTOrg/BookProof/issues/497) | CA1305. |
| Specify StringComparison for correctness | 32 | 32 | fix | [TD-50](https://github.com/VasoliChatGPTOrg/BookProof/issues/497) | CA1310. |
| Use ordinal string comparison | 4 | 4 | fix | [TD-50](https://github.com/VasoliChatGPTOrg/BookProof/issues/497) | CA1309. |
| Identifier contains type name | 3 | 2 | configure | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) | CA1720: Object is the HTML element name and Float the docking verb; the rule is for parameters such as int32. |
| Use 'CompositeFormat' | 2 | 1 | configure | [TD-57](https://github.com/VasoliChatGPTOrg/BookProof/issues/504) | CA1863: the template comes from the catalog and changes with the interface language; a parsed copy per culture adds state to a user-triggered call. |
| Specify CultureInfo | 8 | 4 | existing issue | [TD-40](https://github.com/VasoliChatGPTOrg/BookProof/issues/486) | CA1304: the same four catalog reads. |
| Types that own disposable fields should be disposable | 9 | 5 | existing issue | [TD-38](https://github.com/VasoliChatGPTOrg/BookProof/issues/484) | CA1001: four more App types and ReviewAnalysis in Core. |
| Identifiers should have correct suffix | 1 | 1 | configure | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) | CA1710: ResourceMap is the established domain name; the rule would name it after its interface. |
| Identifiers should not have incorrect suffix | 1 | 1 | configure | [TD-56](https://github.com/VasoliChatGPTOrg/BookProof/issues/503) | CA1711: ElementAttribute is a markup attribute, as XAttribute is in the framework. |
