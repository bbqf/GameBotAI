---

description: "Task list for feature 219: read a countdown whose colons OCR reads as 7"
---

# Tasks: Read a countdown whose colons OCR reads as 7

**Input**: Design documents from `specs/219-ocr-colon-tolerant-countdown/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/ocr-parser.md, quickstart.md

**Tests**: The spec requires tests (SC-001 to SC-003, constitution Principle II). Write each test first and make sure
that it fails before the code change.

**Organization**: Tasks are grouped by user story. All text (comments, messages, OpenAPI text, docs) MUST obey STE
(constitution Principle VI).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1, US2, US3)

---

## Phase 1: Setup

**Purpose**: Make sure that the base is green before the change.

- [X] T001 Build the solution with `dotnet build "C:\src\GameBot\GameBot.sln" -c Debug` and run the existing OCR tests with `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~Ocr|FullyQualifiedName~CooldownDurationParser"`. Record the result. A red result is a hard stop.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The lenient parser and the domain parser registry. All three user stories use them.

- [X] T002 [P] Write unit tests for the colon rule in `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`. Use every row of the test table in `specs/219-ocr-colon-tolerant-countdown/contracts/ocr-parser.md`. For each "value of today" row, assert that the result is equal to `CooldownDurationParser.TryParse` on the same input (same bool and same value). Include `(00722700)` gives 00:22:00 and empty and white-space text give no value.
- [X] T003 [P] Write unit tests for the registry in `tests/unit/Sequences/OcrDurationParsersTests.cs`: `Names` is exactly `hh:mm:ss`, `hh:mm:ss-lenient` in this order; `TryGetName` accepts ` HH:MM:SS-LENIENT ` and gives the canonical lower-case name; `TryGetName` refuses `null`, empty, and `hh:mm`; `TryParse("hh:mm:ss", "00721720)")` gives no value; `TryParse("hh:mm:ss-lenient", "00721720)")` gives 00:21:20; `TryParse` with a name that is not canonical gives no value.
- [X] T004 Make the letter-to-digit corrections shared in `src/GameBot.Domain/Commands/SelfReschedule/CooldownDurationParser.cs`: change `NormalizeDigits` from `private` to `internal`. Do not change its behaviour.
- [X] T005 Create `src/GameBot.Domain/Commands/SelfReschedule/ColonTolerantDurationParser.cs`: a `public static class` with `public static bool TryParse(string? ocrText, out TimeSpan value)`. Implement the steps 1 to 9 of `contracts/ocr-parser.md` exactly. Use `CooldownDurationParser.TryParse` for step 1 and `CooldownDurationParser.NormalizeDigits` for step 3. Check ASCII digits with `c is >= '0' and <= '9'` (not `char.IsDigit`). Add an STE XML summary with the rule and the example `00721720)` gives 00:21:20. No regular expression.
- [X] T006 Create `src/GameBot.Domain/Commands/SelfReschedule/OcrDurationParsers.cs`: a `public static class` with `public const string HhMmSs = "hh:mm:ss"`, `public const string HhMmSsLenient = "hh:mm:ss-lenient"`, `public static IReadOnlyList<string> Names` (the two names in this order), `public static bool TryGetName(string? name, out string canonical)` (trim, compare with `StringComparison.OrdinalIgnoreCase`), and `public static bool TryParse(string canonicalName, string? text, out TimeSpan value)` (`HhMmSs` calls `CooldownDurationParser.TryParse`, `HhMmSsLenient` calls `ColonTolerantDurationParser.TryParse`, other names give `false`). Add STE XML comments.
- [X] T007 Change `src/GameBot.Service/Services/Ocr/OcrTextParsers.cs` to call the domain registry: `HhMmSs` and a new `HhMmSsLenient` refer to the `OcrDurationParsers` constants, `Names` returns `OcrDurationParsers.Names`, `TryGetName` calls `OcrDurationParsers.TryGetName`, and `TryParse` calls `OcrDurationParsers.TryParse` and keeps the output format of today (`{hours:00}:{minutes:00}:{seconds:00}` with hours from `Math.Floor(span.TotalHours)`, and `totalSeconds`). Update the XML comments in STE.
- [X] T008 Run T002 and T003 tests and the existing tests `tests/unit/Ocr/OcrTextParsersTests.cs` and `tests/unit/Sequences/CooldownDurationParserTests.cs`. All MUST pass.

**Checkpoint**: The lenient parser exists and the default parser has no change.

---

## Phase 3: User Story 1 - Book the real countdown from a read with misread colons (Priority: P1) MVP

**Goal**: `ocrOffset` accepts `parser`, and the resolver uses it.

**Independent Test**: The resolver with a fake OCR result `00721720)` and `parser: "hh:mm:ss-lenient"` books 00:21:20. With no `parser`, it books the fallback with reason `parse-failed`.

### Tests for User Story 1

- [X] T009 [P] [US1] Write unit tests in `tests/unit/Sequences/SelfRescheduleOcrOffsetParserTests.cs` for the payload parse of `ocrOffset.parser` (use `SelfReschedulePayload.TryParse` with a `JsonElement` payload and with a dictionary payload, as the existing tests in `tests/unit/Sequences/OcrOffsetValidationTests.cs` do): no `parser` gives `Parser == null`; `"hh:mm:ss"` gives `"hh:mm:ss"`; `" HH:MM:SS-Lenient "` gives `"hh:mm:ss-lenient"`; JSON `null` and `""` give `null`; `"hh:mm"` gives the error `ocrOffset.parser 'hh:mm' is not known. Supported parsers: hh:mm:ss, hh:mm:ss-lenient.`; a JSON number `5` gives the error `ocrOffset.parser '5' is not known. Supported parsers: hh:mm:ss, hh:mm:ss-lenient.`
- [X] T010 [P] [US1] Add tests to `tests/unit/Sequences/OcrOffsetResolverTests.cs` (use the fakes that the file already has): with `Parser = "hh:mm:ss-lenient"`, the reads `00721720)`, `(00722700)`, `01705705)`, `00745719)` give 00:21:20, 00:22:00, 01:05:05, 00:45:19 with source `Ocr`; `02:39:34` gives 02:39:34; `00121720` gives the fallback with reason `parse-failed`; a lenient value above `Max` gives the fallback with reason `out-of-bounds`. With `Parser = null`, `00721720)` gives the fallback with reason `parse-failed`.
- [X] T011 [P] [US1] Add contract tests to `tests/contract/Sequences/SelfRescheduleActionContractTests.cs`: a sequence save with `ocrOffset.parser: "hh:mm:ss-lenient"` is accepted, and a GET of the sequence gives back the `parser` field (FR-011); a save with `ocrOffset.parser: "bogus"` is refused (400) and the error text contains `ocrOffset.parser 'bogus' is not known`; a save with no `parser` has the same answer as today.

### Implementation for User Story 1

- [X] T012 [US1] Add `public string? Parser { get; init; }` to `src/GameBot.Domain/Commands/SelfReschedule/SelfRescheduleOcrOffset.cs` with the STE summary "The canonical parser name. Null means hh:mm:ss.".
- [X] T013 [US1] In `src/GameBot.Domain/Commands/SelfReschedule/SelfReschedulePayload.cs` `TryReadOcrOffset`, read the optional `parser` field after `max` with the existing `reader.TryGetString("parser", out var parserRaw)`. Do not add a new reader method: `TryGetString` gives the text of a number (`5`), and that text gets the unknown-name error. Missing, JSON `null`, or empty or white-space string gives `null`. A string that `OcrDurationParsers.TryGetName` refuses gives `ocrOffset.parser '<value>' is not known. Supported parsers: hh:mm:ss, hh:mm:ss-lenient.` (build the list with `string.Join(", ", OcrDurationParsers.Names)`). Set `Parser` to the canonical name.
- [X] T014 [US1] In `src/GameBot.Service/Services/SequenceExecution/OcrOffsetResolver.cs`, replace `CooldownDurationParser.TryParse(text, out var parsed)` with `OcrDurationParsers.TryParse(spec.Parser ?? OcrDurationParsers.HhMmSs, text, out var parsed)`. Do not change the fallback reasons or the bounds check. Update the class comment in STE.
- [X] T015 [US1] Check the save path: make sure that the sequence save endpoint (`src/GameBot.Service/Endpoints/SequencesEndpoints.cs`) and `src/GameBot.Domain/Services/SequenceStepValidationService.cs` show the `TryReadOcrOffset` error for the new field in the same way as for `ocrOffset.fallback`. Change nothing if they already do. Make sure that the stored payload keeps the raw `ocrOffset` object with `parser` (`src/GameBot.Domain/Commands/FileSequenceRepository.cs`). Make sure that a stored sequence with an unknown `ocrOffset.parser` goes through the same run-time path as any other invalid `ocrOffset` field today (spec Edge Cases). Add no new run-time path.
- [X] T016 [US1] Run T009, T010, T011 and the existing tests `tests/unit/Sequences/OcrOffsetValidationTests.cs`, `tests/unit/Sequences/SelfReschedulePayloadTests.cs`, and `tests/contract/Sequences/SelfRescheduleActionContractTests.cs`. All MUST pass.

**Checkpoint**: User Story 1 works and the default `ocrOffset` has no change.

---

## Phase 4: User Story 2 - Use the same parser in an `ocrText` condition (Priority: P2)

**Goal**: The `ocrText` condition accepts and uses `hh:mm:ss-lenient`.

**Independent Test**: The condition reader with a fake read `00721720)` and the lenient parser gives the value `00:21:20`. With `hh:mm:ss`, it gives `parse-failed` as today.

- [X] T017 [P] [US2] Add tests to `tests/unit/Services/Ocr/OcrTextConditionReaderTests.cs` (use the `ReaderOverride` fake of the file): parser `hh:mm:ss-lenient` and read `00721720)` give the value `00:21:20` and no failure reason; parser `hh:mm:ss` and the same read give failure reason `parse-failed` (as today).
- [X] T018 [P] [US2] Add a test to `tests/unit/Sequences/OcrTextConditionEvaluatorTests.cs`: a condition with parser `hh:mm:ss-lenient` and `expected: "00:21:20"` is true for the raw OCR text `00721720)`. The fake MUST give the raw text, so that the lenient parser runs. If the evaluator tests can only fake the parsed value, put this test in `tests/unit/Services/Ocr/OcrTextConditionReaderTests.cs` together with the evaluator, or skip it and record why (T017 then covers the parser).
- [X] T019 [P] [US2] Add contract tests to `tests/contract/Sequences/OcrTextConditionContractTests.cs`: a sequence save with an `ocrText` condition with `parser: "HH:MM:SS-LENIENT"` is accepted and stored as `hh:mm:ss-lenient`; a save with `parser: "bogus"` is refused and the error lists `hh:mm:ss, hh:mm:ss-lenient`.
- [X] T020 [US2] Make sure that `src/GameBot.Service/Services/Ocr/OcrTextConditionReader.cs` and the save check in `src/GameBot.Service/Endpoints/SequencesEndpoints.cs` (lines near `OcrTextParsers.TryGetName`) need no code change after T007. Update only comments that say "Today only hh:mm:ss", for example in `src/GameBot.Domain/Commands/SequenceStepCondition.cs` (the `Parser` summary), in STE.
- [X] T021 [US2] Run T017, T018, T019 and the existing `ocrText` tests. All MUST pass.

---

## Phase 5: User Story 3 - Test the lenient parser on a stored capture (Priority: P2)

**Goal**: `POST /api/ocr/read` accepts and uses `hh:mm:ss-lenient`.

**Independent Test**: A request with a fake OCR result `01705705)` and the lenient parser gives `parsed.value` `01:05:05` and `parsed.totalSeconds` 3905.

- [X] T022 [P] [US3] Add tests to `tests/unit/Ocr/OcrReadServiceTests.cs`: parser `hh:mm:ss-lenient` and the fake text `01705705)` give `Parser` `hh:mm:ss-lenient`, `Parsed.Value` `01:05:05`, `Parsed.TotalSeconds` 3905; the text `01311:20` gives the same answer as with `hh:mm:ss`; the text `00121720` gives `ParseFailureReason` `text did not parse as hh:mm:ss-lenient`.
- [X] T023 [P] [US3] Add a contract test to `tests/contract/Ocr/OcrReadContractTests.cs` (use `OcrReadTestHost`): `parser: "hh:mm:ss-lenient"` with the fake read `00745719)` gives status 200 and `parsed.value` `00:45:19`; `parser: "bogus"` gives 400 `unknown_parser` with a message that lists `hh:mm:ss, hh:mm:ss-lenient`.
- [X] T024 [US3] Make sure that `src/GameBot.Service/Services/Ocr/OcrReadService.cs` needs no code change after T007. Run T022, T023 and the existing OCR read tests. All MUST pass.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [X] T025 Create `src/GameBot.Service/Swagger/OcrParserDescriptions.cs` with one `internal const string ParserField` in STE. It names `hh:mm:ss` and `hh:mm:ss-lenient`, says that the name is not case-sensitive, and gives the colon rule in short form: "hh:mm:ss-lenient first uses the hh:mm:ss rules. If they give no value, it removes one bracket at each end. Then 8 characters in the form HH?MM?SS, where ? is 7 or a non-digit, give HH:MM:SS. Minutes and seconds must be 59 or less. For example, 00721720) gives 00:21:20. Other text gives no value." (Split sentences to obey STE.)
- [X] T026 Use `OcrParserDescriptions.ParserField` for the `parser` field text of the request in `src/GameBot.Service/Swagger/OcrReadSchemaFilter.cs` and in `src/GameBot.Service/Swagger/OcrTextConditionSchemaFilter.cs`. Keep the `ocrText` sentences about the stored lower-case name and the sequence endpoint check.
- [X] T027 In `src/GameBot.Service/Swagger/PrimitiveActionSchemaFilter.cs` (the `ActionTypes.RescheduleSelf` text), add after the `min and max` sentence: "parser (string, optional, default hh:mm:ss): " + `OcrParserDescriptions.ParserField`. Use a non-const concatenation if the dictionary needs it.
- [X] T028 Add OpenAPI tests: in `tests/contract/Ocr/OcrReadOpenApiTests.cs`, the `parser` field of `OcrReadRequest` contains `hh:mm:ss-lenient`; in `tests/contract/Sequences/OcrTextConditionOpenApiTests.cs`, the `parser` field of `OcrTextConditionContract` contains `hh:mm:ss-lenient`; in `tests/contract/Sequences/PrimitiveActionTypesOpenApiTests.cs`, the `reschedule-self` description contains `parser` and `hh:mm:ss-lenient`. Search `tests/` for asserts on the old `parser` texts and update them.
- [X] T029 [P] Update `docs/architecture.md`: the `POST /api/ocr/read` text (near line 784), the `ocrText` condition text (near line 1099), and the `reschedule-self` `ocrOffset` text: name the new parser `hh:mm:ss-lenient` and the `ocrOffset.parser` field. Refresh the "Last reviewed" date to 2026-12-04. Write in STE.
- [X] T030 [P] Add an entry under `## [Unreleased]` / `### Added` in `CHANGELOG.md`: "The `hh:mm:ss-lenient` OCR parser reads a countdown whose colons OCR reads as `7` (for example `00721720)` gives 00:21:20). Use it with the new `parser` field of `ocrOffset`, with the `ocrText` condition, and with `POST /api/ocr/read` (#442)." Write in STE.
- [X] T031 [P] Add the row `| 219 | Read a countdown whose colons OCR reads as 7 (hh:mm:ss-lenient parser) | Implemented |` to `specs/STATUS.md` after the row of 218, and set `**Status**: Implemented` in `specs/219-ocr-colon-tolerant-countdown/spec.md`.
- [X] T032 Run the full build with `dotnet build "C:\src\GameBot\GameBot.sln" -c Release` (warnings as errors, as in CI) and the full unit and contract test projects. All MUST pass. Fix each failure, also in old code.
- [X] T033 Check the shard balance rule if new test files change a CI shard (`scripts/ci/measure-shards.ps1`, `docs/ci-time.md`). Split a shard that is more than 20% above the average of its project.

---

## Dependencies & Execution Order

- Phase 1 (T001) before all other tasks.
- Phase 2 (T002-T008) blocks all user stories. T002 and T003 can run in parallel. T004 before T005. T005 before T006. T006 before T007.
- US1 (T009-T016), US2 (T017-T021), and US3 (T022-T024) depend only on Phase 2. They can run in any order. US1 is the MVP.
- Phase 6: T025 before T026, T027, T028. T029, T030, T031 can run in parallel. T032 and T033 are last.

## Parallel Examples

- Phase 2: T002 and T003 together.
- US1: T009, T010, T011 together (different files), then T012 to T015.
- US2: T017, T018, T019 together.
- US3: T022 and T023 together.
- Phase 6: T029, T030, T031 together.

## Implementation Strategy

1. MVP: Phase 1, Phase 2, Phase 3 (US1). This fixes the lost training time of the issue.
2. Then US2 and US3, which need only tests and comment changes after Phase 2.
3. Then Phase 6: OpenAPI text, docs, changelog, status, full build and tests.
