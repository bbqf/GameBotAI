# Implementation Plan: Read more damaged countdown forms by position

**Branch**: `220-ocr-positional-countdown` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/220-ocr-positional-countdown/spec.md`

## Summary

The parser `hh:mm:ss-lenient` (feature 219) does not read three forms of a damaged countdown: a colon read as a digit
(`01206722)`), an additional character at the end that is not a bracket (`01704735"`), and an additional digit at the start
(`901:47:53`). It also gives a wrong value from a fragment (`01=06:22` gives 00:06:22).

The fix changes only `ColonTolerantDurationParser` (the implementation of `hh:mm:ss-lenient`). The new order is:

1. Prepare the text: trim, apply the letter-to-digit corrections, remove one non-letter, non-digit character at each end.
2. Positional rule: if the prepared text has 8 characters with digits at positions 1, 2, 4, 5, 7, 8, read `HH?MM?SS`.
   If minutes or seconds are above 59, give the `hh:mm:ss` value only when it is a three-part value, else no value.
3. Stray-digit rule: if the prepared text has more than 8 characters, ends in `DD:DD:DD`, and has a digit directly
   before, read the last 8 characters (minutes and seconds 59 or less).
4. Else: the `hh:mm:ss` rules on the original text, as today.

The colon rule of feature 219 is a part of the positional rule, so its separate step is removed. No registry, payload,
endpoint, or resolver change is necessary: all three places call `OcrDurationParsers.TryParse`, which calls the
changed parser. The shared OpenAPI text and the docs get the new rules.

## Technical Context

**Language/Version**: C# 13 / .NET 9
**Primary Dependencies**: ASP.NET Core minimal APIs, Swashbuckle (schema filters)
**Storage**: Unchanged. No new field.
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`)
**Target Platform**: Windows service
**Project Type**: Web service (no web UI change)
**Performance Goals**: The new rules are one pass over not more than the length of the OCR text, with no regular
expression and one short string allocation. The positional rule runs before the regular expression of `hh:mm:ss`, so a
positional read is faster than today. No measurable change to the OCR step time (the OCR engine call is many
milliseconds).
**Constraints**: `hh:mm:ss` and the behaviour with no `parser` field do not change (FR-009). Each value that the
lenient parser gives today stays the same, except the fragment and stray-digit cases that the spec changes on purpose
(FR-007).
**Scale/Scope**: One parser class, one small internal overload in `CooldownDurationParser`, one OpenAPI text, docs,
about 8 files.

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
| I. Code quality | Pass. One pure parser class changes. The three-part check reuses the regular expression of `CooldownDurationParser` through one internal overload, so no rule is copied. |
| II. Testing | Pass. Unit tests cover all reads of the issue, the compatibility reads, the edge cases, and the cases that change on purpose. Existing tests in the three places (`ocrOffset` resolver, `ocrText` reader, `POST /api/ocr/read`) get one new read each. Contract tests check the OpenAPI text. |
| III. UX consistency | Pass. Same parser name and field in all three places. No new name. |
| IV. Performance | Pass. Goals above. |
| V. Living docs | Pass with tasks: `docs/architecture.md` (OCR read endpoint text, Last reviewed date), `CHANGELOG.md`, `specs/STATUS.md`, the Status line of this spec, and the Status line of spec 219 (`Implemented (iterated by 220)`, because this feature changes its rule). |
| Workflow: shard balance | Pass with a task: measure the unit and contract shards after the new tests (T025). |
| VI. STE | Pass with a task: all new comments, OpenAPI text, and docs in STE. |

Post-design re-check: Pass. No violation needs a justification.

## Project Structure

### Documentation (this feature)

```text
specs/220-ocr-positional-countdown/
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
├── CooldownDurationParser.cs        # + internal TryParse overload with out bool isThreePart
└── ColonTolerantDurationParser.cs   # new rule order: prepare, positional, stray-digit rule, hh:mm:ss

src/GameBot.Service/
└── Swagger/OcrParserDescriptions.cs # ParserField text: the new rules and examples

tests/unit/
├── Sequences/ColonTolerantDurationParserTests.cs   # issue reads, compatibility, edge cases, changed cases
├── Sequences/CooldownDurationParserTests.cs        # + isThreePart overload
├── Sequences/OcrDurationParsersTests.cs            # + lenient 01=06:22
├── Sequences/OcrOffsetResolverTests.cs             # + 01206722) and 901:47:53 book the value
├── Services/Ocr/OcrTextConditionReaderTests.cs     # + 01=06:22 compares 01:06:22
└── Ocr/OcrReadServiceTests.cs                      # + 01206722) gives parsed 01:06:22

tests/contract/
├── Ocr/OcrReadOpenApiTests.cs                      # + parser text names the positional rule
├── Sequences/OcrTextConditionOpenApiTests.cs       # + same check
├── Sequences/PrimitiveActionTypesOpenApiTests.cs   # + same check (reschedule-self ocrOffset.parser)
└── Ocr/OcrReadContractTests.cs                     # + 01206722) gives parsed.totalSeconds 3982
```

**Structure Decision**: Existing single-solution layout. Only the domain parser and one OpenAPI text change.

## Design notes

- **Rule steps and test table**: see [contracts/ocr-parser.md](contracts/ocr-parser.md).
- **Prepare** (FR-002): `CooldownDurationParser.NormalizeDigits(text.Trim())`, then remove `text[0]` if
  `!char.IsLetterOrDigit` and remove `text[^1]` if `!char.IsLetterOrDigit` (check the length after the first removal).
  Use the ASCII test for digits (`c is >= '0' and <= '9'`) in the form checks, as feature 219 does.
- **Positional rule** (FR-003, FR-004): `IsPositionalForm(text)` = length 8 and ASCII digits at indexes 0, 1, 3, 4, 6,
  7. Minutes = indexes 3-4, seconds = 6-7. If both are 59 or less, return `new TimeSpan(h, m, s)`. Else call
  `CooldownDurationParser.TryParse(original, out value, out isThreePart)` and return true only when it succeeds and
  `isThreePart` is true. Else return false.
- **Stray-digit rule** (FR-005): length > 8, `text[^9]` is an ASCII digit, and the last 8 characters are
  `DD:DD:DD` (ASCII digits and real `:`). Read them with the same helper as the positional rule. If the range check
  fails, continue to the `hh:mm:ss` rules (FR-006).
- **`hh:mm:ss` rules** (FR-006): `CooldownDurationParser.TryParse(original, out value)`, as today.
- **Three-part overload**: add `internal static bool TryParse(string? ocrText, out TimeSpan value, out bool isThreePart)`
  to `CooldownDurationParser`. The public method calls it. `isThreePart` is `match.Groups[3].Success` (false for a
  two-part match, a day token alone, or no value). No behaviour change for the public method.
- **Places** (FR-008): no code change in `OcrDurationParsers`, `OcrTextParsers`, `OcrOffsetResolver`, the `ocrText`
  reader, or `OcrReadService`. They call `ColonTolerantDurationParser` through the registry.
- **OpenAPI** (FR-010): `OcrParserDescriptions.ParserField` describes the new rules in short form with the examples
  `01206722)` gives 01:06:22 and `901:47:53` gives 01:47:53. The existing contract tests (OCR read, `ocrText`, and
  `reschedule-self`) check that the text names `hh:mm:ss-lenient`; add a check for `any character` and `901:47:53`
  (`HH?MM?SS` is already in the text of today).
- **Existing tests that change on purpose**: in `ColonTolerantDurationParserTests`, move `00121720`, `00:21720`,
  `01%30:57`, and `01311:20` out of the "same value as the default parser" and "no value" lists into a list of reads
  that the positional rule reads (00:21:20, 00:21:20, 01:30:57, 01:11:20).

## Complexity Tracking

No violations.
