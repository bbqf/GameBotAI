# Implementation Plan: Read 3 or 4 digits before the last colon as hours and minutes

**Branch**: `221-ocr-hhmm-lenient-countdown` | **Date**: 2026-12-05 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/221-ocr-hhmm-lenient-countdown/spec.md`

## Summary

When OCR drops or merges a colon, the hours and the minutes of a countdown come together as 3 or 4 digits (for example
`0156:11`). The parser `hh:mm:ss-lenient` sends such text to the `hh:mm:ss` rules, which read the digits as minutes
(02:36:11). The value is too long, and the booking uses it.

The fix changes only `ColonTolerantDurationParser` (the implementation of `hh:mm:ss-lenient`) and adds one internal
overload to `CooldownDurationParser`. The new rule order is:

1. Prepare the text (feature 220, no change).
2. Positional rule (feature 220). The three-part value of the no-fragment step now also needs a minute field of 59 or
   less (FR-002, FR-006).
3. Stray-digit rule (feature 220, no change).
4. **New** hours and minutes rule: remove all characters before the first digit. If the rest is 3 or 4 digits, one
   separator, and 2 digits, read `H?HMM:SS` (minutes and seconds 59 or less).
5. The `hh:mm:ss` rules on the original text, **with the new minute limit**: a value with a minute field above 59
   gives no value.

No registry, payload, endpoint, or resolver change is necessary: `ocrOffset`, `ocrText`, and `POST /api/ocr/read` all
call `OcrDurationParsers.TryParse`, which calls the changed parser. The shared OpenAPI text, the docs, and the
changelog get the new rules.

## Technical Context

**Language/Version**: C# 13 / .NET 9
**Primary Dependencies**: ASP.NET Core minimal APIs, Swashbuckle (schema filters)
**Storage**: Unchanged. No new field.
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`)
**Target Platform**: Windows service
**Project Type**: Web service (no web UI change)
**Performance Goals**: The new rule is one pass over not more than the length of the OCR text, with no regular
expression and no allocation other than one short substring. No measurable change to the OCR step time (the OCR
engine call is many milliseconds).
**Constraints**: `hh:mm:ss` and the behaviour with no `parser` field do not change (FR-009). Each value that the
lenient parser gives today stays the same, except the cases that the spec changes on purpose (FR-008).
**Scale/Scope**: One parser class, one internal overload in `CooldownDurationParser`, one OpenAPI text, docs, about
10 files.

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
| I. Code quality | Pass. One pure parser class changes. The minute field comes from the regular expression of `CooldownDurationParser` through one internal overload, so no rule is copied. |
| II. Testing | Pass. Unit tests cover all reads of the issue, the minute limit, the compatibility reads, the edge cases, and the cases that change on purpose. The three places (`ocrOffset` resolver, `ocrText` reader, `POST /api/ocr/read`) get one new read each. Contract tests check the OpenAPI text and the endpoint. |
| III. UX consistency | Pass. Same parser name and field in all three places. No new name. |
| IV. Performance | Pass. Goals above. |
| V. Living docs | Pass with tasks: `docs/architecture.md` (OCR read endpoint text), `CHANGELOG.md`, `specs/STATUS.md`, the Status line of this spec, and the Status line of spec 220 (`Implemented (iterated by 221)`, because this feature changes its rule order). |
| Workflow: shard balance | Pass with a task: measure the unit and contract shards after the new tests. |
| Workflow: version bump | Phase 2 (pipeline step 10) bumps `installer/versioning/version.override.json`. |
| VI. STE | Pass with a task: all new comments, OpenAPI text, and docs in STE. |

Post-design re-check: Pass. No violation needs a justification.

## Project Structure

### Documentation (this feature)

```text
specs/221-ocr-hhmm-lenient-countdown/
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
├── CooldownDurationParser.cs        # + internal TryParse overload with out long minuteField
└── ColonTolerantDurationParser.cs   # + hours and minutes rule, + minute limit on the hh:mm:ss values

src/GameBot.Service/
└── Swagger/OcrParserDescriptions.cs # ParserField text: the new rule, the minute limit, examples

tests/unit/
├── Sequences/ColonTolerantDurationParserTests.cs   # issue reads, minute limit, compatibility, changed cases
├── Sequences/CooldownDurationParserTests.cs        # + minuteField overload
├── Sequences/OcrDurationParsersTests.cs            # + lenient 0156:11 vs hh:mm:ss 0156:11
├── Sequences/OcrOffsetResolverTests.cs             # + 0156:11 and mmO300:26 book the value
├── Services/Ocr/OcrTextConditionReaderTests.cs     # + mmO300:26 compares 03:00:26
└── Ocr/OcrReadServiceTests.cs                      # + 0156:11 gives parsed 01:56:11

tests/contract/
├── Ocr/OcrReadOpenApiTests.cs                      # + parser text names the new rule
├── Sequences/OcrTextConditionOpenApiTests.cs       # + same check
├── Sequences/PrimitiveActionTypesOpenApiTests.cs   # + same check (reschedule-self ocrOffset.parser)
└── Ocr/OcrReadContractTests.cs                     # + 0156:11 gives parsed.totalSeconds 6971
```

**Structure Decision**: Existing single-solution layout. Only the domain parser and one OpenAPI text change.

## Design notes

- **Rule steps and test table**: see [contracts/ocr-parser.md](contracts/ocr-parser.md).
- **Minute field overload**: add
  `internal static bool TryParse(string? ocrText, out TimeSpan value, out bool isThreePart, out long minuteField)` to
  `CooldownDurationParser`. The existing 3-out internal overload calls it and drops `minuteField`. `minuteField` is
  the parsed `minutes` number of the time token (group 1 for a two-part match, group 2 for a three-part match). It is
  0 for a day token alone and for no value. No behaviour change for the public method or the 3-out overload.
- **Minute limit** (FR-006): a private helper `TryParsePlain(string ocrText, bool needThreePart, out TimeSpan value)` in
  `ColonTolerantDurationParser` calls the 4-out overload. It returns true only when the overload returns true,
  `minuteField` is 59 or less, and (when `needThreePart`) `isThreePart` is true. Else it sets `value = default` and
  returns false. The positional step uses it with `needThreePart: true`; the last step uses it with
  `needThreePart: false`.
- **Hours and minutes rule** (FR-003, FR-004): on the prepared text, find the index of the first ASCII digit. If there
  is none, skip the rule. Take the rest `r`. The rule fits when `r.Length` is 6 or 7, `r[^3]` is a separator
  (`!char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)`), and all other characters of `r` are ASCII digits. Minutes
  = `r[^5..^3]`, seconds = `r[^2..]`, hours = `r[..^5]` (1 or 2 digits). If minutes and seconds are each 59 or less,
  return `new TimeSpan(hours, minutes, seconds)`. Else continue to the last step (which then gives no value, because
  the minute field of the `hh:mm:ss` read is 3 or 4 digits, or the seconds fail the same way as today).
- **Order**: the new rule runs after the stray-digit rule and before the last step. A text that the positional rule
  reads, or that its no-fragment step stops, never gets to the new rule. A prepared text of 8 or more characters can
  have 6 or 7 characters after the start removal (for example `mmO300:26`). Such text gets to the new rule only when
  the positional and stray-digit rules gave no value, so the values of features 219 and 220 do not change.
- **Places** (FR-007): no code change in `OcrDurationParsers`, `OcrTextParsers`, `OcrOffsetResolver`, the `ocrText`
  reader, or `OcrReadService`. They call `ColonTolerantDurationParser` through the registry.
- **OpenAPI** (FR-010): `OcrParserDescriptions.ParserField` adds the new rule and the minute limit in short STE form
  with the example `0156:11` gives 01:56:11. The contract tests check for `0156:11` and `above 59`.
- **Existing tests that change on purpose**: in `ColonTolerantDurationParserTests`, remove `0130:35` and `00:75:00`
  from `GivesTheValueOfTheDefaultParserWhenItHasOne`. Add a `[Fact]` `ReadsTheHoursAndMinutesOnPurpose` for
  `0130:35` (01:30:35), and add `00:75:00` to the no-value theory `GivesNoValueForOtherText` (tasks T008, T009).
- **Fallback reason**: a read such as `03200: 27` now gives no value, so `ocrOffset` books the fallback with the
  reason `parse-failed`, not `out-of-bounds` as today. The booked offset (the fallback) is the same.

## Complexity Tracking

No violations.
