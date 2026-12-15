# Implementation Plan: Read a 9-character countdown by position, and N as 0, in hh:mm:ss-lenient

**Branch**: `233-ocr-lenient-nine-char` | **Date**: 2026-12-15 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/233-ocr-lenient-nine-char/spec.md`

## Summary

OCR sometimes reads the closing bracket of the countdown as a digit (`007227317`), or reads `0` as `N` (`ON207:41`).
The parser `hh:mm:ss-lenient` gives no value for these texts, and the booking uses the 1 h fallback.

The fix changes only `ColonTolerantDurationParser` (the implementation of `hh:mm:ss-lenient`). Two new rules apply
only after all existing lenient rules give no value:

1. The 8-character positional rule again, but with an uppercase `N` at a digit position read as `0`.
2. A 9-character rule. Each of the two windows of 8 characters (the first 8 and the last 8) qualifies only when its
   digit positions hold digits (or `N`), its two separators are the same character, the extra character outside the
   window is a digit, and minutes and seconds are 59 or less. Exactly one qualified window gives the value.

No registry, payload, endpoint, or resolver change is necessary: `ocrOffset`, `ocrText`, and `POST /api/ocr/read` all
call `OcrDurationParsers.TryParse`, which calls the changed parser. The raw OCR text in the answers does not change.
The shared OpenAPI text, the docs, and the changelog get the new rules.

## Technical Context

**Language/Version**: C# (`LangVersion` preview) / .NET 9
**Primary Dependencies**: ASP.NET Core minimal APIs, Swashbuckle (schema filters)
**Storage**: Unchanged. No new field.
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`)
**Target Platform**: Windows service
**Project Type**: Web service (no web UI change)
**Performance Goals**: The new rules run only when the existing rules give no value. They examine not more than 3
windows of 8 characters, with no allocation. No measurable change to the OCR step time (the OCR engine call takes many
milliseconds).
**Constraints**: `hh:mm:ss` and the behaviour with no `parser` field do not change (spec FR-006). Each text that gives
a value today gives the same value (spec FR-002). The raw OCR text does not change (spec FR-008).
**Scale/Scope**: One parser class, one OpenAPI text, docs, about 14 files.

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
| I. Code quality | Pass. One pure parser class changes. Two small private helpers (the `N`-tolerant positional read and the 9-character rule). No method name has an underscore. |
| II. Testing | Pass. Failing tests for the issue reads come first (bug fix rule). Unit tests cover the issue reads, the texts that must stay unread, the texts that must keep their value, and the parser `hh:mm:ss`. The three places (`ocrOffset` resolver, `ocrText` reader, `POST /api/ocr/read`) get one new read each. Contract tests check the OpenAPI text. |
| III. UX consistency | Pass. Same parser name and field in all three places. No new name. The raw OCR text in answers does not change. |
| IV. Performance | Pass. Goals above. The parser is not a hot path. |
| V. Living docs | Pass with tasks: `docs/architecture.md` (OCR read endpoint text, top summary line, "Last reviewed" date), `CHANGELOG.md`, `specs/STATUS.md` (new row 233, row 227 to `Implemented (iterated by 233)`), the Status line of this spec, and the Status line of spec 227. |
| Workflow: shard balance | Pass with a task: measure the unit and contract shards after the new tests. |
| Workflow: version bump | Phase 2 (pipeline step 10) bumps `installer/versioning/version.override.json`. |
| VI. STE | Pass with a task: all new comments, OpenAPI text, and docs in STE. |

Post-design re-check: Pass. No violation needs a justification.

## Project Structure

### Documentation (this feature)

```text
specs/233-ocr-lenient-nine-char/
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
└── ColonTolerantDurationParser.cs   # + new rules after the existing rules: N as 0, 9-character rule

src/GameBot.Service/
└── Swagger/OcrParserDescriptions.cs # ParserField text: the 2 new rules, examples 007227317 and ON207:41

tests/unit/
├── Sequences/ColonTolerantDurationParserTests.cs   # issue reads, texts that stay unread, N rules
├── Sequences/CooldownDurationParserTests.cs        # + hh:mm:ss keeps its result for ON207:41
├── Sequences/OcrDurationParsersTests.cs            # + 007227317 with the lenient name
├── Sequences/OcrOffsetResolverTests.cs             # + 007227317 books 00:22:31
├── Services/Ocr/OcrTextConditionReaderTests.cs     # + ON207:41 and 007227317 compare 00:07:41 and 00:22:31
└── Ocr/OcrReadServiceTests.cs                      # + 007227317 and ON207:41 give parsed values, raw text kept

tests/contract/
├── Ocr/OcrReadOpenApiTests.cs                      # + parser text names 007227317 and ON207:41
├── Sequences/OcrTextConditionOpenApiTests.cs       # + same check
├── Sequences/PrimitiveActionTypesOpenApiTests.cs   # + same check (reschedule-self ocrOffset.parser)
└── Ocr/OcrReadContractTests.cs                     # + 007227317 gives parsed.totalSeconds 1351

docs/architecture.md, CHANGELOG.md, specs/STATUS.md, specs/227-fix-lenient-ocr-whitespace/spec.md
```

**Structure Decision**: Existing single-solution layout. Only the domain parser and one OpenAPI text change.

## Design notes

- **Rule steps and test table**: see [contracts/ocr-parser.md](contracts/ocr-parser.md).
- **Order** (spec FR-002): move the body of the existing `TryParse` (after the white space removal) into a private
  method `TryParseExisting(string compact, out string text, out TimeSpan value)` with no change in its logic. It gives the
  prepared text as the out value `text`. `TryParse`
  calls it first. Only when it gives no value, `TryParse` calls `TryReadWithNAsZero(text, out value)` (8 characters)
  and then `TryReadNineCharacters(text, out value)` (9 characters). `text` is the prepared text (white space removed,
  letter fix done, one end character removed at each end). The early `return TryParsePlain(compact, needThreePart:
  true, ...)` of the existing positional branch stays inside `TryParseExisting`; its `false` now goes on to the new
  rules.
- **Why this keeps each value of today** (spec FR-002, User Story 3): the new rules run only when `TryParseExisting`
  returns false. Thus a text that gives a value today gives the same value.
- **Digit read** (spec FR-003): a private helper `TryDigit(char c, out int digit)` gives `c - '0'` for `0` to `9`, and
  `0` for the uppercase `N`. Other characters give false. The new rules use it only at the six digit positions of a
  window (`start`, `start + 1`, `start + 3`, `start + 4`, `start + 6`, `start + 7`). Separators are compared as raw
  characters (`text[start + 2] == text[start + 5]`), so an `N` at a separator position stays a separator.
- **8-character rule with `N`** (spec FR-003): `TryReadWithNAsZero` applies when `text.Length == 8`. It reads the
  window at `start = 0` with `TryDigit`. Minutes and seconds must be 59 or less. It has no same-separator condition
  (the FR-049 rule does not change). A text with no `N` that reaches this rule already failed the FR-049 rule, so this
  rule also fails for it.
- **9-character rule** (spec FR-004): `TryReadNineCharacters` applies when `text.Length == 9`. Window A is
  `start = 0` with the extra character `text[8]`. Window B is `start = 1` with the extra character `text[0]`. A window
  qualifies when all six digit positions pass `TryDigit`, `text[start + 2] == text[start + 5]`, the extra character is
  `0` to `9` (not `N`), and minutes and seconds are 59 or less. If exactly one window qualifies, its value is the
  result. If both or none qualify, there is no value.
- **Places** (spec FR-007): no code change in `OcrDurationParsers`, `OcrTextParsers`, `OcrOffsetResolver`, the
  `ocrText` reader, or `OcrReadService`. They call `ColonTolerantDurationParser` through the registry.
- **Raw text** (spec FR-008): the parser does not change its input string.
- **`hh:mm:ss`** (spec FR-006): `CooldownDurationParser` and `NormalizeDigits` do not change.
- **OpenAPI** (spec FR-009): `OcrParserDescriptions.ParserField` adds two sentences after the existing rules: "When no
  rule gives a value, an N at a digit position of HH?MM?SS is read as 0 (ON207:41 gives 00:07:41)." and "Then 9
  characters give the value of the one window of 8 characters with two equal separators and a digit as the extra
  character (007227317 gives 00:22:31)." The contract tests check for `007227317` and `ON207:41`. Keep all strings
  that the existing contract tests check.
- **Existing tests**: no existing expected value changes (research R2 lists the checked texts).

## Complexity Tracking

No violations.
