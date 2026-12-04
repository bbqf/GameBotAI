# Implementation Plan: Read a countdown whose colons OCR reads as 7

**Branch**: `219-ocr-colon-tolerant-countdown` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/219-ocr-colon-tolerant-countdown/spec.md`

## Summary

OCR reads white countdown digits on a green progress-bar fill with the colons as `7` (for example `00721720)`).
The `hh:mm:ss` parser needs a real colon, so the read fails and `ocrOffset` books the 1-hour fallback.

The fix adds a second parser name, `hh:mm:ss-lenient`. It first applies the `hh:mm:ss` rules. If they give no value,
it applies a colon rule: remove white space, apply the letter-to-digit corrections, remove one opening bracket at the
start and one closing bracket at the end, then accept exactly 8 characters `HH?MM?SS` where `?` is `7` or a non-digit,
with minutes and seconds 59 or less.

The parser registry moves to the domain project (`OcrDurationParsers`), so that the domain payload parser of
`reschedule-self` can check the new `ocrOffset.parser` field. The service registry `OcrTextParsers` keeps its API and
calls the domain registry. `OcrOffsetResolver` uses the parser of the spec. The `ocrText` condition and
`POST /api/ocr/read` get the new name from the registry with no other change. One shared OpenAPI text describes the
parser in all three places.

## Technical Context

**Language/Version**: C# 13 / .NET 9
**Primary Dependencies**: ASP.NET Core minimal APIs, Swashbuckle (schema filters)
**Storage**: Unchanged. The `ocrOffset` object is kept as raw payload JSON in the sequence file, so the new `parser`
field is kept with no repository change (FR-011).
**Testing**: xUnit + FluentAssertions (`tests/unit`, `tests/contract`)
**Target Platform**: Windows service
**Project Type**: Web service (no web UI change)
**Performance Goals**: The colon rule runs only when the `hh:mm:ss` rules fail. It is one pass over not more than
10 characters, with no regular expression and no allocation other than one short string. No measurable change to the
OCR step time (the OCR engine call is many milliseconds).
**Constraints**: With no `parser` or `hh:mm:ss`, the behaviour of `ocrOffset`, `ocrText`, and `POST /api/ocr/read`
does not change (FR-009). The domain project must not reference the service project.
**Scale/Scope**: One new parser, one new optional field, three OpenAPI descriptions, about 10 files.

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
| I. Code quality | Pass. One parser registry in the domain project; the service registry calls it, so no code is copied. The colon rule is a small pure method. Method names use CamelCase. |
| II. Testing | Pass. Unit tests cover the colon rule with all reads from the issue, the edge cases, and the default parser. Unit tests cover the `ocrOffset.parser` field (parse, unknown name, missing field) and the resolver. Contract tests cover `POST /api/ocr/read`, the `ocrText` condition save, and the OpenAPI text. |
| III. UX consistency | Pass. The same field name `parser` and the same values in all three places. An unknown name gives an error that lists the supported names, as today. |
| IV. Performance | Pass. Goals above. No hot-path change for the default parser. |
| V. Living docs | Pass with tasks: `docs/architecture.md` (OCR read endpoint, `ocrText` condition, `reschedule-self` `ocrOffset`, Last reviewed date), `CHANGELOG.md`, `specs/STATUS.md`, and the Status line of this spec. |
| VI. STE | Pass with a task: all new comments, error messages, OpenAPI text, and docs in STE. |

Post-design re-check: Pass. No violation needs a justification.

## Project Structure

### Documentation (this feature)

```text
specs/219-ocr-colon-tolerant-countdown/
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
├── CooldownDurationParser.cs        # unchanged (hh:mm:ss rules)
├── ColonTolerantDurationParser.cs   # NEW: hh:mm:ss rules, then the colon rule
├── OcrDurationParsers.cs            # NEW: parser names registry + TryParse to TimeSpan
├── SelfRescheduleOcrOffset.cs       # + Parser (canonical name, null = hh:mm:ss)
└── SelfReschedulePayload.cs         # TryReadOcrOffset reads and checks "parser"

src/GameBot.Service/
├── Services/Ocr/OcrTextParsers.cs                        # calls OcrDurationParsers; Names gets the new name
├── Services/SequenceExecution/OcrOffsetResolver.cs       # parses with spec.Parser
├── Swagger/OcrParserDescriptions.cs                      # NEW: one shared parser text
├── Swagger/OcrReadSchemaFilter.cs                        # parser text from the shared constant
├── Swagger/OcrTextConditionSchemaFilter.cs               # parser text from the shared constant
└── Swagger/PrimitiveActionSchemaFilter.cs                # reschedule-self text: ocrOffset.parser

tests/unit/
├── Sequences/ColonTolerantDurationParserTests.cs         # NEW
├── Sequences/OcrDurationParsersTests.cs                  # NEW
├── Sequences/SelfRescheduleOcrOffsetParserTests.cs       # NEW: payload parse of ocrOffset.parser
├── Sequences/OcrOffsetResolverTests.cs                   # + lenient and default cases
├── Sequences/OcrTextConditionEvaluatorTests.cs           # + lenient condition is true
├── Ocr/OcrTextParsersTests.cs                            # + lenient cases
├── Ocr/OcrReadServiceTests.cs                            # + lenient read, failure reason
└── Services/Ocr/OcrTextConditionReaderTests.cs           # + lenient case

tests/contract/
├── Ocr/OcrReadContractTests.cs                           # + lenient request
├── Ocr/OcrReadOpenApiTests.cs                            # + parser text names hh:mm:ss-lenient
├── Sequences/OcrTextConditionContractTests.cs            # + save with lenient parser
├── Sequences/OcrTextConditionOpenApiTests.cs             # + parser text names hh:mm:ss-lenient
├── Sequences/PrimitiveActionTypesOpenApiTests.cs         # + reschedule-self text names ocrOffset.parser
└── Sequences/SelfRescheduleActionContractTests.cs        # + ocrOffset.parser save, unknown name refused, round trip
```

**Structure Decision**: Existing single-solution layout. The parser rules live in the domain project next to
`CooldownDurationParser`, because the domain payload parser checks `ocrOffset.parser`. The service project keeps the
OCR endpoint, the condition reader, the resolver, and the OpenAPI filters.

## Design notes

- **Colon rule** (FR-003): see [contracts/ocr-parser.md](contracts/ocr-parser.md) for the exact steps and the test
  table. The rule uses the same letter-to-digit corrections as `CooldownDurationParser` (`O`, `o` to `0`; `l`, `I`,
  `|` to `1`). To share them, change `CooldownDurationParser.NormalizeDigits` from `private` to `internal`. The new
  parser is in the same assembly, so it can call the method.
- **Registry** (FR-001): `OcrDurationParsers.Names` = `hh:mm:ss`, `hh:mm:ss-lenient`. `TryGetName` compares without
  case and trims. `TryParse(canonical, text, out TimeSpan)` picks the parser. `OcrTextParsers.TryParse` keeps its
  output format (`hh:mm:ss` text with hours that can be more than 24, and total seconds).
- **`ocrOffset.parser`** (FR-004, FR-005): `TryReadOcrOffset` reads the optional string `parser`. Empty or missing
  gives `null`. An unknown name gives the parse error
  `ocrOffset.parser '<value>' is not known. Supported parsers: hh:mm:ss, hh:mm:ss-lenient.`
  The save endpoint shows this error as for the other `ocrOffset` field errors. Read the field with the existing
  `NestedReader.TryGetString`. It gives the text of a value that is not a string (for example `5`), so that value
  also gets the unknown-name error. No new reader method is necessary.
- **Resolver** (FR-006): `OcrOffsetResolver` calls `OcrDurationParsers.TryParse(spec.Parser ?? HhMmSs, text, ...)`.
  The fallback reasons and the bounds check do not change.
- **`ocrText`** (FR-007): no code change other than the registry. The save check in `SequencesEndpoints` and the
  run-time reader use `OcrTextParsers`, so they accept the new name.
- **`POST /api/ocr/read`** (FR-008): no code change other than the registry. `parseFailureReason` is
  `text did not parse as hh:mm:ss-lenient` for a failed lenient read.
- **OpenAPI** (FR-010): `OcrParserDescriptions.ParserField` is one constant that lists the two names and describes the
  colon rule. The three filters use it. The `reschedule-self` text in `PrimitiveActionSchemaFilter` adds
  "parser (string, optional)" with the same text.

## Complexity Tracking

No violations.
