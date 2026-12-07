# Implementation Plan: Remove all white space from the OCR text in hh:mm:ss-lenient

**Branch**: `227-fix-lenient-ocr-whitespace` | **Date**: 2026-12-07 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/227-fix-lenient-ocr-whitespace/spec.md`

## Summary

OCR sometimes puts a space in a countdown (for example `701: 24:27`). The parser `hh:mm:ss-lenient` removes white
space only at the two ends. Thus the lenient rules do not fit, and the booking uses the fallback.

The fix changes only `ColonTolerantDurationParser` (the implementation of `hh:mm:ss-lenient`). As its first step, the
parser removes all white space characters from the OCR text. All the next steps use this compact text, also the last
step that uses the `hh:mm:ss` rules. The rule order of features 219, 220, and 221 does not change.

No registry, payload, endpoint, or resolver change is necessary: `ocrOffset`, `ocrText`, and `POST /api/ocr/read` all
call `OcrDurationParsers.TryParse`, which calls the changed parser. The raw OCR text in the answers does not change.
The shared OpenAPI text, the docs, and the changelog get the new step.

## Technical Context

**Language/Version**: C# (`LangVersion` preview) / .NET 9
**Primary Dependencies**: ASP.NET Core minimal APIs, Swashbuckle (schema filters)
**Storage**: Unchanged. No new field.
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`)
**Target Platform**: Windows service
**Project Type**: Web service (no web UI change)
**Performance Goals**: The new step is one pass over the OCR text and one string allocation of not more than the text
length. No measurable change to the OCR step time (the OCR engine call is many milliseconds).
**Constraints**: `hh:mm:ss` and the behaviour with no `parser` field do not change (spec FR-006). Each text with no
white space gives the same result as today (spec FR-005). The raw OCR text does not change (spec FR-008).
**Scale/Scope**: One parser class, one OpenAPI text, docs, about 10 files.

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
| I. Code quality | Pass. One pure parser class changes. One small private helper removes the white space. |
| II. Testing | Pass. A failing test for the issue reads comes first (bug fix rule). Unit tests cover the issue reads, the equality with the compact text, all white space kinds, and the cases that change on purpose. The three places (`ocrOffset` resolver, `ocrText` reader, `POST /api/ocr/read`) get one new read each. A contract test checks the OpenAPI text. |
| III. UX consistency | Pass. Same parser name and field in all three places. No new name. The raw OCR text in answers does not change. |
| IV. Performance | Pass. Goals above. |
| V. Living docs | Pass with tasks: `docs/architecture.md` (OCR read endpoint text, top summary line, "Last reviewed" date), `CHANGELOG.md`, `specs/STATUS.md` (new row 227, row 221 to `Implemented (iterated by 227)`), the Status line of this spec, and the Status line of spec 221 (`Implemented (iterated by 227)`, because this feature changes its `2158: 20` and `03200: 27` results). |
| Workflow: shard balance | Pass with a task: measure the unit and contract shards after the new tests. |
| Workflow: version bump | Phase 2 (pipeline step 10) bumps `installer/versioning/version.override.json`. |
| VI. STE | Pass with a task: all new comments, OpenAPI text, and docs in STE. |

Post-design re-check: Pass. No violation needs a justification.

## Project Structure

### Documentation (this feature)

```text
specs/227-fix-lenient-ocr-whitespace/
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
└── ColonTolerantDurationParser.cs   # + first step: remove all white space; last step uses the compact text

src/GameBot.Service/
└── Swagger/OcrParserDescriptions.cs # ParserField text: the new first step, example 701: 24:27

tests/unit/
├── Sequences/ColonTolerantDurationParserTests.cs   # issue reads, compact-text equality, changed cases
├── Sequences/CooldownDurationParserTests.cs        # + hh:mm:ss keeps its value for text with white space
├── Sequences/OcrDurationParsersTests.cs            # 03200: 27 now 03:00:27 (changed on purpose)
├── Sequences/OcrOffsetResolverTests.cs             # 701: 24:48 books the value; 03200: 27 test changes
├── Services/Ocr/OcrTextConditionReaderTests.cs     # + 701: 24:27 compares 01:24:27
└── Ocr/OcrReadServiceTests.cs                      # + 701: 24:27 gives parsed 01:24:27, raw text kept

tests/contract/
├── Ocr/OcrReadOpenApiTests.cs                      # + parser text names the white space removal
├── Sequences/OcrTextConditionOpenApiTests.cs       # + same check
├── Sequences/PrimitiveActionTypesOpenApiTests.cs   # + same check (reschedule-self ocrOffset.parser)
└── Ocr/OcrReadContractTests.cs                     # + 701: 24:27 gives parsed.totalSeconds 5067
```

**Structure Decision**: Existing single-solution layout. Only the domain parser and one OpenAPI text change.

## Design notes

- **Rule steps and test table**: see [contracts/ocr-parser.md](contracts/ocr-parser.md).
- **New first step** (spec FR-002): a private static helper `RemoveWhiteSpace(string text)` in
  `ColonTolerantDurationParser` returns the text with each character `c` where `char.IsWhiteSpace(c)` is true removed.
  If the text has no white space, it returns the same instance (no allocation). `TryParse` calls it after the
  null/white-space check. The name `compact` holds the result.
- **Next steps** (spec FR-003): the existing preparation (`NormalizeDigits`, then removal of one character that is not
  a letter or a digit at each end) runs on `compact`, not on `ocrText.Trim()`. The two calls of `TryParsePlain` get
  `compact`, not `ocrText`. No other line of the rules changes.
- **Why this keeps the results for text with no white space** (spec FR-005): for such text, `compact` is the original
  text. The old code used `ocrText.Trim()`, which is the same text when there is no white space. The old last step used
  `ocrText`, which is also the same text. Thus all steps get the same input as today.
- **Why the result is the same as for the compact text** (spec FR-004): `RemoveWhiteSpace(RemoveWhiteSpace(t))` is
  `RemoveWhiteSpace(t)`, and all steps use only the compact text. Thus `TryParse(t)` and
  `TryParse(RemoveWhiteSpace(t))` give the same result.
- **Places** (spec FR-007): no code change in `OcrDurationParsers`, `OcrTextParsers`, `OcrOffsetResolver`, the
  `ocrText` reader, or `OcrReadService`. They call `ColonTolerantDurationParser` through the registry.
- **Raw text** (spec FR-008): the parser does not change its input string. `POST /api/ocr/read`, the trace, and the
  booking message use the raw OCR text, as today.
- **`hh:mm:ss`** (spec FR-006): `CooldownDurationParser` does not change. Its regular expression already accepts white
  space around a colon; this feature does not touch it.
- **OpenAPI** (spec FR-009): `OcrParserDescriptions.ParserField` adds, as the first lenient sentence, "hh:mm:ss-lenient
  first removes all white space." and the example `701: 24:27 gives 01:24:27`. The contract tests check for
  `removes all white space`.
- **Existing tests that change on purpose**: in `ColonTolerantDurationParserTests`, remove `03200: 27` and `2158: 20`
  from `GivesNoValueForOtherText`; add them to a new theory `ReadsTheTextWithNoWhiteSpace` (03:00:27 and 21:58:20).
  In `OcrDurationParsersTests.LenientParserReadsTheHoursAndMinutesForm`, the `03200: 27` line expects 03:00:27. In
  `OcrOffsetResolverTests`, rename `LenientParserRefusesFiveMinuteDigits` to `LenientParserRefusesSixDigitsBeforeTheColon`
  and change its read to `032000: 27`. The compact text `032000:27` fits no lenient rule, and the `hh:mm:ss` rules find
  32000 minutes, so the result stays `parse-failed` (see research R3).
- **Fallback reason**: `701: 24:27` now gives a value. If the value is inside the bounds, `ocrOffset` books it with the
  source `Ocr`. Today it booked the fallback.

## Complexity Tracking

No violations.
