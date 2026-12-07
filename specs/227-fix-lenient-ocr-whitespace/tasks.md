---

description: "Task list for feature 227: remove all white space from the OCR text in hh:mm:ss-lenient"
---

# Tasks: Remove all white space from the OCR text in hh:mm:ss-lenient

**Input**: Design documents from `specs/227-fix-lenient-ocr-whitespace/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/ocr-parser.md, quickstart.md

**Tests**: The spec requires tests (SC-001 to SC-004, constitution Principle II). This is a bug fix: write the tests for
the issue reads first and make sure that they fail before the code change (T003). The compatibility tests pass before
and after.

**Organization**: Tasks are grouped by user story. All text (comments, OpenAPI text, docs) MUST obey STE
(constitution Principle VI).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1 to US4)

---

## Phase 1: Setup

**Purpose**: Make sure that the base is green before the change.

- [ ] T001 Build the solution with `dotnet build "C:\src\GameBot\GameBot.sln" -c Debug` and run the existing parser tests with `dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ColonTolerantDurationParser|FullyQualifiedName~CooldownDurationParser|FullyQualifiedName~OcrDurationParsers"`. Record the result. A red result is a hard stop.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The failing test for the issue (bug fix rule), then the parser change that all stories use.

- [ ] T002 In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `ReadsTheTextWithNoWhiteSpace` with the rows of the "New values (issue #454)" table of `contracts/ocr-parser.md`: `701: 24:27` 01:24:27, `701: 24:48` 01:24:48, `01 : 47 : 53` 01:47:53, `0 1:47:53` 01:47:53, `"701:\t24:27"` 01:24:27, `"701:\n24:27"` 01:24:27, `"701:\u00A024:27"` 01:24:27, `3 01:47:53` 01:47:53 (digits that come together after the removal; spec Edge Cases). Change the class summary line to name issues #442, #444, #447, and #454.
- [ ] T003 Run T002. The rows `701: 24:27`, `701: 24:48`, and the tab, line break, and non-breaking space rows MUST fail before T004. Record the result.
- [ ] T004 Change `src/GameBot.Domain/Commands/SelfReschedule/ColonTolerantDurationParser.cs` to the rule of `contracts/ocr-parser.md`: (a) add a private static helper `RemoveWhiteSpace(string text)` that returns `text` with each character `c` where `char.IsWhiteSpace(c)` is true removed; if the text has no white space, return the same instance (no allocation); (b) in `TryParse`, after the `string.IsNullOrWhiteSpace` check, set `var compact = RemoveWhiteSpace(ocrText);`; (c) replace `CooldownDurationParser.NormalizeDigits(ocrText.Trim())` with `CooldownDurationParser.NormalizeDigits(compact)`; (d) replace `ocrText` with `compact` in the two calls of `TryParsePlain`. Do not change other lines of the rules. Update the STE XML summary: the first step removes all white space (not only at the ends), and add the example `701: 24:27` gives 01:24:27. Do not change `CooldownDurationParser` or `OcrDurationParsers`.

**Checkpoint**: T002 passes.

---

## Phase 3: User Story 1 - Read a countdown when OCR adds a space (Priority: P1) MVP

**Goal**: The issue reads give the value of the text with no white space.

**Independent Test**: `701: 24:27` and `701: 24:48` give 01:24:27 and 01:24:48. `03200: 27` gives 03:00:27. `2158: 20` gives 21:58:20.

- [ ] T005 [US1] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, remove `03200: 27` and `2158: 20` from the theory `GivesNoValueForOtherText` (they change on purpose, spec Edge Cases). Add the rows `03200: 27` 03:00:27 and `2158: 20` 21:58:20 to the theory `ReadsTheTextWithNoWhiteSpace` of T002.
- [ ] T006 [P] [US1] In `tests/unit/Sequences/OcrOffsetResolverTests.cs`: (a) add `[InlineData("701: 24:27", 1, 24, 27)]` and `[InlineData("701: 24:48", 1, 24, 48)]` to the theory `LenientParserReadsMisreadColons` (near line 175; source `OcrOffsetSource.Ocr`); (b) rename the `[Fact]` `LenientParserRefusesFiveMinuteDigits` (near line 193) to `LenientParserRefusesSixDigitsBeforeTheColon` and change its read from `03200: 27` to `032000: 27`; the expected source `OcrOffsetSource.Fallback` and reason `parse-failed` stay (research R3); (c) add a `[Fact]` `LenientWhiteSpaceValueAboveMaxFallsBack`: `FakeOcr("701: 24:27")` with `Spec(max: TimeSpan.FromHours(1), parser: "hh:mm:ss-lenient")` gives source `OcrOffsetSource.Fallback` and reason `out-of-bounds` (spec US1 scenario 5).
- [ ] T007 [P] [US1] In `tests/unit/Sequences/OcrDurationParsersTests.cs`, in `LenientParserReadsTheHoursAndMinutesForm` (near line 54), change the `03200: 27` line: `OcrDurationParsers.TryParse("hh:mm:ss-lenient", "03200: 27", out var spaced)` gives true and `spaced` is 03:00:27. Add a `[Fact]` `LenientParserRemovesWhiteSpace`: `hh:mm:ss-lenient` with `701: 24:27` gives true and 01:24:27.
- [ ] T008 [US1] Run T005 to T007. All MUST pass after T004.

**Checkpoint**: US1 is complete and testable on its own.

---

## Phase 4: User Story 2 - The same result with or without white space (Priority: P1)

**Goal**: For each text, the lenient result is the same as for the compact text (spec FR-004).

**Independent Test**: The theory of T009 passes for all rows.

- [ ] T009 [US2] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `GivesTheResultOfTheTextWithNoWhiteSpace`. For each row, compute the compact text in the test with `string.Concat(text.Where(c => !char.IsWhiteSpace(c)))` (add `using System.Linq;` to the file if the build needs it) and assert that `ColonTolerantDurationParser.TryParse(text, ...)` and `ColonTolerantDurationParser.TryParse(compact, ...)` give the same flag and the same value. Rows: `701: 24:27`, `701: 24:48`, `2158: 20`, `03200: 27`, `032000: 27`, `1d 02:00:00`, `1d 23:29:10`, `d 130:35`, `0156:11 x`, `1d 130:35`, `in 1d 02:00:00`, `  00721720)  `, `01 : 47 : 53`, `"701:\t24:27"`, `"\t \n"`.
- [ ] T010 [US2] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Fact]` `ReadsNoDayPartAfterALetter`: `in 1d 02:00:00` gives true and 02:00:00 (research R5, a change on purpose). Add `"\t \n"` to the theory `GivesNoValueForOtherText`.
- [ ] T011 [US2] Run T009 and T010. All MUST pass.

**Checkpoint**: US2 is complete.

---

## Phase 5: User Story 3 - Keep the other results (Priority: P1)

**Goal**: Texts with no white space give the same results as before. `hh:mm:ss` does not change.

**Independent Test**: All existing lenient tests (other than the rows that T005 changes on purpose) pass with no change. `hh:mm:ss` gives the same value for `701: 24:27` and 35:58:20 for `2158: 20`.

- [ ] T012 [P] [US3] In `tests/unit/Sequences/CooldownDurationParserTests.cs`, add a `[Fact]` `KeepsTheValueOfTextWithWhiteSpace`: the public `CooldownDurationParser.TryParse("2158: 20", out var value)` gives true and 35:58:20; `CooldownDurationParser.TryParse("701: 24:27", out var other)` gives true, and `other` is the value of `CooldownDurationParser.TryParse("701:24:27", ...)` (the regular expression accepts white space around a colon). This records spec FR-006.
- [ ] T013 [US3] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, make sure that the theories `ReadsTheValue`, `ReadsTheNewForms`, `ReadsTheHoursBeforeAFragment`, `ChangesTheFragmentValueOnPurpose`, `GivesTheValueOfTheDefaultParserWhenItHasOne`, `ReadsTheHoursAndMinutesForm`, and the facts `ReadsEightCharactersByPositionBeforeTheNewRule`, `ReadsTheHoursAndMinutesOnPurpose`, `RemovesOneBracketAtEachEnd` stay with no change in expected values (spec FR-005).
- [ ] T014 [US3] Run all tests of `tests/unit/Sequences/ColonTolerantDurationParserTests.cs` and `tests/unit/Sequences/CooldownDurationParserTests.cs`. All MUST pass.

**Checkpoint**: US3 is complete.

---

## Phase 6: User Story 4 - The same behaviour in conditions and in the test endpoint (Priority: P2)

**Goal**: The white space removal applies in `POST /api/ocr/read` and in the `ocrText` condition, the raw text does not change, and the OpenAPI text describes the new step.

**Independent Test**: `POST /api/ocr/read` with a fake OCR result `701: 24:27` gives `parsed.value` `01:24:27` and `text` `701: 24:27`. An `ocrText` condition with a fake read `701: 24:27` parses `01:24:27`.

- [ ] T015 [P] [US4] In `tests/unit/Ocr/OcrReadServiceTests.cs`, after `LenientParseReadsTheHoursAndMinutesForm` (near line 278), add a `[Fact]` `LenientParseRemovesWhiteSpace`: `Service(OneSession(), new FakeFrames(), new FakeOcr("701: 24:27")).Read(Req(parser: "hh:mm:ss-lenient"))` gives `Parsed.Value` `01:24:27`, `Parsed.TotalSeconds` 5067, and the raw text property of the response is `701: 24:27` (spec FR-008).
- [ ] T016 [P] [US4] In `tests/unit/Services/Ocr/OcrTextConditionReaderTests.cs`, after `TheLenientParserReadsTheHoursAndMinutesForm` (near line 162), add a `[Fact]` `TheLenientParserRemovesWhiteSpace`: `ReadAsync(Condition(parser: "hh:mm:ss-lenient"), new FakeFrames(), new FakeOcr("701: 24:27"))` gives `FailureReason` null and `Parsed` `01:24:27`.
- [ ] T017 [P] [US4] In `tests/contract/Ocr/OcrReadContractTests.cs`, after `LenientParserReadsTheHoursAndMinutesForm` (near line 139), add a contract test `LenientParserRemovesWhiteSpace` with `host.Ocr.Text = "701: 24:27"` and `parser = "hh:mm:ss-lenient"`: status 200, `parsed.value` `01:24:27`, `parsed.totalSeconds` 5067, and `text` `701: 24:27`.
- [ ] T018 [P] [US4] In `tests/contract/Ocr/OcrReadOpenApiTests.cs` (line 38) and `tests/contract/Sequences/OcrTextConditionOpenApiTests.cs` (line 65), extend `ParserFieldNamesTheLenientParser`, and in `tests/contract/Sequences/PrimitiveActionTypesOpenApiTests.cs` (line 174) extend the `reschedule-self` check: the `parser` description also contains `removes all white space` and `701: 24:27`. The tests MUST fail before T019.
- [ ] T019 [US4] Change `src/GameBot.Service/Swagger/OcrParserDescriptions.cs`: rewrite `ParserField` with the text of the section "OpenAPI text" of `contracts/ocr-parser.md`.
- [ ] T020 [US4] Run T015 to T018 and the full contract tests of `tests/contract/Ocr` and `tests/contract/Sequences`. All MUST pass.

**Checkpoint**: All user stories are complete.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [ ] T021 [P] Update `docs/architecture.md`: in the `POST /api/ocr/read` text (near line 810, "The lenient parser removes one character that is not a letter or a digit at each end"), add in STE before that sentence: "The lenient parser first removes all white space (`701: 24:27` gives 01:24:27; feature 227, issue 454)." Search the file for other text on `hh:mm:ss-lenient` and change any text that the new step makes wrong. Refresh the `_Last reviewed:` line at the top of the file (constitution Principle V): set the date to the implementation date in the `YYYY-MM-DD` format of the existing line and put "feature 227, issue 454: the lenient parser first removes all white space from the OCR text, see the `POST /api/ocr/read` text" before the current feature 226 note.
- [ ] T022 [P] Add a `CHANGELOG.md` entry for feature 227 (issue #454) in STE, in the format of the existing entries: the lenient parser `hh:mm:ss-lenient` first removes all white space from the OCR text (`701: 24:27` gives 01:24:27, not the fallback). Name the changes on purpose: `2158: 20` gives 21:58:20 and `03200: 27` gives 03:00:27. The parser `hh:mm:ss` and the raw OCR text do not change.
- [ ] T023 [P] Add a row `| 227 | Remove all white space from the OCR text in hh:mm:ss-lenient | Implemented |` to `specs/STATUS.md` after row 226, and set the **Status** line of `specs/227-fix-lenient-ocr-whitespace/spec.md` to `Implemented`. Feature 227 changes results of feature 221 (constitution Principle V): set the **Status** line of `specs/221-ocr-hhmm-lenient-countdown/spec.md` to `Implemented (iterated by 227)` and change the status of row 221 in `specs/STATUS.md` to `Implemented (iterated by 227)`.
- [ ] T024 Check STE (constitution Principle VI) in all new and changed text: code comments, OpenAPI text, docs, CHANGELOG.
- [ ] T025 Check the shard balance rule (constitution, Workflow; `docs/ci-time.md`, "Shard balance rule"): build the solution in Release, then run `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project unit` and `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project contract`. If a script exits with status 1, split the shard that it names in the same change, as `docs/ci-time.md` describes.
- [ ] T026 Build the solution with `dotnet build "C:\src\GameBot\GameBot.sln" -c Debug` (no new warnings; the build treats analyzer warnings as errors in CI) and run the full test projects `tests/unit/GameBot.UnitTests.csproj` and `tests/contract/GameBot.ContractTests.csproj`. All MUST pass.

---

## Dependencies & Execution Order

- Phase 1 (T001) before all.
- Phase 2: T002 before T003 before T004 (test first, bug fix rule).
- US1, US2, US3: depend on T004 only. T002, T005, T009, T010, and T013 change the same file
  `ColonTolerantDurationParserTests.cs`, so do them one after the other (the [P] marks are in relation to tasks in
  other files).
- US4: depends on T004. T019 after T018 (test first).
- Phase 7 after all stories. T025 before T026. T026 last.

## Success criteria map

- SC-001: T002, T006. SC-002: T009. SC-003: T013, T014, T026 (with the changes on purpose of T005, T006, T007).
  SC-004: T002 (`701: 24:27`, `701: 24:48`) together with T005 (`2158: 20`, `03200: 27`).

## Parallel Example

```text
After T004:
  T006 (OcrOffsetResolverTests.cs)        |  T007 (OcrDurationParsersTests.cs)
  T012 (CooldownDurationParserTests.cs)   |  T015 (OcrReadServiceTests.cs)
  T016 (OcrTextConditionReaderTests.cs)   |  T017 (OcrReadContractTests.cs)
  T018 (OpenApi tests)                    |  T021, T022, T023 (docs)
```

## Implementation Strategy

- **MVP**: Phase 1, Phase 2, Phase 3 (US1). Then US2 and US3 (both P1, mostly tests of the same change). Then US4
  (OpenAPI text and the three places) and Polish.
- One commit for the implementation after T026 (the pipeline commits it).
