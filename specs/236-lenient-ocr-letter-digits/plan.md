# Implementation Plan: Read O as 0 and I as 1 at a digit position in hh:mm:ss-lenient

**Branch**: `236-lenient-ocr-letter-digits` | **Date**: 2026-12-19 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/236-lenient-ocr-letter-digits/spec.md`

## Summary

Issue #480 asks the parser `hh:mm:ss-lenient` to read `O` and `o` as `0`, and `I`, `l`, and `|` as `1`, at a digit
position of the 8-character rule (FR-049) and of the two 9-character windows (FR-052). The issue says that
`OIE22E26` gives no value today.

The analysis (research R1) shows that the parser of `master` already gives 01:22:26 for `OIE22E26`. The common letter
fix `CooldownDurationParser.NormalizeDigits` runs before all positional rules, since feature 219. All other texts of the
issue table also give the expected result today.

Thus the feature changes no parser rule. It:

1. Adds unit tests that lock the letter-to-digit reads (each of the 5 letters at digit positions of the 8-character
   rule, both 9-character windows, the 6 texts of the issue table, and `hh:mm:ss` on `OIE22E26`).
2. Adds one test with `OIE22E26` in each of the three places (`ocrOffset` resolver, `ocrText` reader,
   `POST /api/ocr/read`), and one contract test of the endpoint.
3. Adds the letter rule to the shared OpenAPI text, to `docs/architecture.md`, and to `CHANGELOG.md`
   (`### Changed`).
4. Puts the analysis finding in the PR description (spec FR-009).

If a new test fails on `master` (not expected, see research R1), the implementation makes the smallest parser change
that makes it pass (spec Clarifications).

## Technical Context

**Language/Version**: C# (`LangVersion` preview) / .NET 9
**Primary Dependencies**: ASP.NET Core minimal APIs, Swashbuckle (schema filters)
**Storage**: Unchanged. No new field.
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`)
**Target Platform**: Windows service
**Project Type**: Web service (no web UI change)
**Performance Goals**: No code change in the parser, thus no change to the run time. The OpenAPI text is a constant.
**Constraints**: `hh:mm:ss`, the common letter fix, the rule order, and the parser name list do not change
(spec FR-004). The raw OCR text does not change (spec FR-008).
**Scale/Scope**: One OpenAPI text constant, about 8 test files, 3 docs files, the version file.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

*NON-NEGOTIABLE*: If `build` or required `test` runs are failing (local or CI), implementation progression is blocked
until failures are fixed or a documented maintainer waiver exists.

*NON-NEGOTIABLE*: All text in this plan and in the artifacts it produces (research, data model, contracts, quickstart,
tasks, code comments, user-facing messages) MUST obey Simplified Technical English (Constitution Principle VI).

*Phone check (Constitution Principle III)*: The feature does not change the web UI. No phone support statement is
necessary.

| Gate | Result |
|---|---|
| I. Code quality | Pass. No production logic changes (only one OpenAPI text constant). New test methods use CamelCase names with no underscore. |
| II. Testing | Pass. The "failing test first" rule for bug fixes does not apply: research R1 shows no defect on `master`. The new tests lock the behavior. If one fails on `master`, it is the failing test that comes before the fix. Unit tests cover the issue table, the 5 letters, both windows, and `hh:mm:ss`. The three places get one new test each. Contract tests check the OpenAPI text. |
| III. UX consistency | Pass. Same parser name and field in all three places. The raw OCR text in answers does not change. |
| IV. Performance | Pass. No hot-path change. |
| V. Living docs | Pass with tasks: `docs/architecture.md` (OCR read endpoint text, top summary line, "Last reviewed" date), `CHANGELOG.md`, `specs/STATUS.md` (new row 236, row 233 to `Implemented (iterated by 236)`), the Status line of this spec (`Implemented`), and the Status line of spec 233 (`Implemented (iterated by 236)`). |
| Workflow: shard balance | Pass with a task: measure the unit and contract shards after the new tests (`scripts/ci/measure-shards.ps1`, `docs/ci-time.md`). |
| Workflow: version bump | Phase 2 (pipeline step 10) bumps `installer/versioning/version.override.json` and adds the version line to the CHANGELOG entry. |
| VI. STE | Pass with a task: all new comments, OpenAPI text, docs, CHANGELOG, and PR text in STE. |

Post-design re-check: Pass. No violation needs a justification.

## Project Structure

### Documentation (this feature)

```text
specs/236-lenient-ocr-letter-digits/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── ocr-parser.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/GameBot.Domain/Commands/SelfReschedule/
└── ColonTolerantDurationParser.cs   # no change expected; summary comment may name the letter fix (see Design notes)

src/GameBot.Service/
└── Swagger/OcrParserDescriptions.cs # ParserField: + letter rule sentence with the example OIE22E26

tests/unit/
├── Sequences/ColonTolerantDurationParserTests.cs   # + issue table, 5 letters, both windows
├── Sequences/CooldownDurationParserTests.cs        # + hh:mm:ss gives no value for OIE22E26
├── Sequences/OcrDurationParsersTests.cs            # + OIE22E26 with the lenient name
├── Sequences/OcrOffsetResolverTests.cs             # + OIE22E26 books 01:22:26
├── Services/Ocr/OcrTextConditionReaderTests.cs     # + OIE22E26 compares 01:22:26
└── Ocr/OcrReadServiceTests.cs                      # + OIE22E26 gives parsed 01:22:26, raw text kept

tests/contract/
├── Ocr/OcrReadOpenApiTests.cs                      # + parser text names OIE22E26
├── Ocr/OcrReadContractTests.cs                     # + OIE22E26 gives parsed 01:22:26 through the endpoint
├── Sequences/OcrTextConditionOpenApiTests.cs       # + same check
└── Sequences/PrimitiveActionTypesOpenApiTests.cs   # + same check (reschedule-self ocrOffset.parser)

docs/architecture.md, CHANGELOG.md, specs/STATUS.md, specs/233-ocr-lenient-nine-char/spec.md
```

**Structure Decision**: Existing single-solution layout. Only one OpenAPI text constant changes in production code.

## Design notes

- **Rule steps and test table**: see [contracts/ocr-parser.md](contracts/ocr-parser.md).
- **No parser change** (research R1): `ColonTolerantDurationParser.TryParseExisting` calls
  `CooldownDurationParser.NormalizeDigits(compact)` first. The positional rule, the `N` rule, and the 9-character
  rule all read this prepared text. Thus `O`, `o`, `I`, `l`, and `|` are digits at every position of these rules.
- **Parser class comment**: the `<summary>` of `ColonTolerantDurationParser` already says "applies the letter-to-digit
  corrections". Change it to name the letters ("the letter fix: `O` and `o` to 0, `I`, `l`, and `|` to 1") and add the
  example `OIE22E26` gives 01:22:26. This is a comment change only.
- **OpenAPI** (spec FR-007): in `OcrParserDescriptions.ParserField`, after the sentence "hh:mm:ss-lenient first removes
  all white space.", add: "It reads O and o as 0, and I, l and | as 1 (OIE22E26 gives 01:22:26)." Keep all other
  sentences, because the existing contract tests check them (`007227317`, `ON207:41`, and others). The three OpenAPI
  contract tests add `.And.Contain("OIE22E26")`.
- **Places** (spec FR-005): no code change in `OcrDurationParsers`, `OcrTextParsers`, `OcrOffsetResolver`,
  `OcrTextConditionReader`, or `OcrReadService`. Each gets one new test with the fake OCR text `OIE22E26`.
- **Contract test of the endpoint** (constitution II): `tests/contract/Ocr/OcrReadContractTests.cs` gets the test
  `LenientParserReadsLetterDigits` (`OIE22E26` gives `parsed.value` `01:22:26` and `parsed.totalSeconds` 4946 through
  the HTTP endpoint), in the form of the existing test `LenientParserReadsNineCharactersByPosition`.
- **`hh:mm:ss`** (spec FR-004): a new test in `CooldownDurationParserTests` shows that `OIE22E26` gives no value (it
  needs real colons). This guards against a future change that moves a lenient rule into `hh:mm:ss`.
- **Fallback path** (spec Clarifications): if a new parser test fails, add the smallest change in
  `ColonTolerantDurationParser`, keep all existing tests green, and move the CHANGELOG entry to `### Fixed`.
- **Existing tests**: no existing expected value changes.

## Complexity Tracking

No violations.
