---

description: "Task list for feature 221: read 3 or 4 digits before the last colon as hours and minutes"
---

# Tasks: Read 3 or 4 digits before the last colon as hours and minutes

**Input**: Design documents from `specs/221-ocr-hhmm-lenient-countdown/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/ocr-parser.md, quickstart.md

**Tests**: The spec requires tests (SC-001 to SC-005, constitution Principle II). Write each test first and make sure
that it fails before the code change (except the compatibility tests, which pass before and after).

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

**Purpose**: The minute field that the minute limit (US2) needs, and the new rule order of the parser that all stories use.

- [ ] T002 [P] Add tests to `tests/unit/Sequences/CooldownDurationParserTests.cs` for the new internal overload `CooldownDurationParser.TryParse(string?, out TimeSpan, out bool isThreePart, out long minuteField)`: `02:39:34` gives true, `isThreePart` true, `minuteField` 39; `0156:11` gives true, `isThreePart` false, `minuteField` 156; `00:75:00` gives true, `isThreePart` true, `minuteField` 75; `1d 130:35` gives true, `minuteField` 130; `1d` gives true, `isThreePart` false, `minuteField` 0; `abc` gives false, `minuteField` 0. For each case the value MUST be equal to the value of the public `TryParse`. Keep the existing tests of the 3-out overload (near line 139) with no change. The unit test project can call `internal` members of `GameBot.Domain` (`InternalsVisibleTo("GameBot.UnitTests")`).
- [ ] T003 Add the overload in `src/GameBot.Domain/Commands/SelfReschedule/CooldownDurationParser.cs`: `internal static bool TryParse(string? ocrText, out TimeSpan value, out bool isThreePart, out long minuteField)`. Move the body of the 3-out overload into it. Set `minuteField` to the parsed `minutes` number on the path that matched the time token (it is already computed there); set it to 0 on all other paths (blank text, day token alone, no match, parse failure). The 3-out overload calls the new overload and drops `minuteField`. No behaviour change for the public method and the 3-out overload. Add an STE XML summary.
- [ ] T004 Change `src/GameBot.Domain/Commands/SelfReschedule/ColonTolerantDurationParser.cs` to the rule of `specs/221-ocr-hhmm-lenient-countdown/contracts/ocr-parser.md`, steps 1 to 6: (a) add a private helper `TryParsePlain(string ocrText, bool needThreePart, out TimeSpan value)` that calls the 4-out overload and returns true only when it returns true, `minuteField <= 59`, and (if `needThreePart`) `isThreePart` is true; else it sets `value = default` and returns false; (b) in the positional step (3.3), replace the current call `CooldownDurationParser.TryParse(ocrText, out var threePart, out var isThreePart) && isThreePart` with `TryParsePlain(ocrText, needThreePart: true, out value)`; (c) after the stray-digit step, add the hours and minutes rule (step 5): find the index of the first ASCII digit in the prepared text (`IsDigit`); if found, take the rest `r`; the rule fits when `r.Length` is 6 or 7, `r[^3]` is a separator (`!char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)`), and all other characters of `r` are ASCII digits; minutes = `Pair(r[^5], r[^4])`, seconds = `Pair(r[^2], r[^1])`, hours = `r[0] - '0'` when `r.Length` is 6, else `Pair(r[0], r[1])`; if minutes and seconds are each 59 or less, return `new TimeSpan(hours, minutes, seconds)`; (d) replace the last `return CooldownDurationParser.TryParse(ocrText, out value);` with `return TryParsePlain(ocrText, needThreePart: false, out value);`. No regular expression. Update the STE XML summary: the new rule, the minute limit, and the example `0156:11` gives 01:56:11.

**Checkpoint**: The parser has the new rule order. T002 passes.

---

## Phase 3: User Story 1 - Book the real countdown when the hours and minutes come together (Priority: P1) MVP

**Goal**: The reads of the issue give their probable value.

**Independent Test**: `ColonTolerantDurationParser.TryParse` on each row of the "New values (issue #447)" table of `contracts/ocr-parser.md` gives the listed value.

- [ ] T005 [P] [US1] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `ReadsTheHoursAndMinutesForm` with each row of the "New values (issue #447)" table of `contracts/ocr-parser.md`: `mmO300:26` 03:00:26, `0156:11` 01:56:11, `300:26` 03:00:26, `0300:26` 03:00:26, `(0156:11` 01:56:11, `ml56:11` 01:56:11, `0156.11` 01:56:11, `d 130:35` 01:30:35, `2158:20` 21:58:20. Change the class summary line to name issues #442, #444, and #447.
- [ ] T006 [P] [US1] In `tests/unit/Sequences/OcrOffsetResolverTests.cs`, add `[InlineData]` rows to the theory `LenientParserReadsMisreadColons` (near line 175, `Spec(parser: "hh:mm:ss-lenient")`, `FakeOcr`): `0156:11` gives 01:56:11 and `mmO300:26` gives 03:00:26, each with source `OcrOffsetSource.Ocr`. Add a `[Fact]` `LenientParserRefusesFiveMinuteDigits`: `FakeOcr("03200: 27")` with the lenient parser gives source `OcrOffsetSource.Fallback` and reason `parse-failed` (today the reason is `out-of-bounds`; see spec FR-008). Add a `[Fact]` `LenientHoursAndMinutesValueAboveMaxFallsBack`: `FakeOcr("0156:11")` with `Spec(max: TimeSpan.FromHours(1), parser: "hh:mm:ss-lenient")` gives source `OcrOffsetSource.Fallback` and reason `out-of-bounds` (spec US1 scenario 5).
- [ ] T007 [US1] Run T005 and T006. All MUST pass after T004.

**Checkpoint**: US1 is complete and testable on its own.

---

## Phase 4: User Story 2 - Never give a value with a minute field above 59 (Priority: P1)

**Goal**: The lenient parser gives no value from a read with a minute field above 59.

**Independent Test**: The rows of the "No value" and the no-value rows of the "Changed on purpose" tables of `contracts/ocr-parser.md` give no value.

- [ ] T008 [P] [US2] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add to the theory `GivesNoValueForOtherText`: `03200: 27`, `2158: 20`, `03200:27`, `0175:11`, `0156:75`, `0156711`, `0156a11`, `75:00`, `00:75:00`, `0156:11 x`, `1d 130:35`. Keep the existing rows.
- [ ] T009 [P] [US2] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, remove `0130:35` and `00:75:00` from the theory `GivesTheValueOfTheDefaultParserWhenItHasOne` (FR-008). Add a `[Fact]` `ReadsTheHoursAndMinutesOnPurpose`: `0130:35` gives 01:30:35 (today 02:10:35). `00:75:00` is in T008.
- [ ] T010 [P] [US2] In `tests/unit/Sequences/OcrDurationParsersTests.cs`, add a test: `OcrDurationParsers.TryParse("hh:mm:ss-lenient", "0156:11", out var value)` gives true and 01:56:11; `OcrDurationParsers.TryParse("hh:mm:ss", "0156:11", out var plain)` gives true and 02:36:11; `OcrDurationParsers.TryParse("hh:mm:ss-lenient", "03200: 27", out _)` gives false.
- [ ] T011 [US2] Run T008 to T010. All MUST pass after T004.

**Checkpoint**: US2 is complete.

---

## Phase 5: User Story 3 - Keep the `hh:mm:ss` parser and the other lenient values (Priority: P1)

**Goal**: `hh:mm:ss` does not change. The lenient values of features 219 and 220 do not change.

**Independent Test**: The "Same value as today" and "The parser `hh:mm:ss`" tables of `contracts/ocr-parser.md` give the listed values.

- [ ] T012 [P] [US3] In `tests/unit/Sequences/CooldownDurationParserTests.cs`, add a `[Theory]` `KeepsThePlainMinutesReading`: the public `CooldownDurationParser.TryParse` gives `0156:11` 02:36:11, `75:00` 01:15:00, `00:75:00` 01:15:00, `03200: 27` 53:20:27 (FR-009).
- [ ] T013 [P] [US3] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, make sure that the theories `ReadsTheValue`, `ReadsTheNewForms`, `ReadsTheHoursBeforeAFragment`, and `ChangesTheFragmentValueOnPurpose` stay with no change in expected values. Keep `02:39:34`, `05:30`, `1d 02:00:00`, `1d 23:29:10`, `x01:47:53`, `901:47:75`, `00799700`, `((00721720)`, `0072172`, empty, and white space in `GivesTheValueOfTheDefaultParserWhenItHasOne`.
- [ ] T014 [US3] Run all tests of `tests/unit/Sequences/ColonTolerantDurationParserTests.cs` and `tests/unit/Sequences/CooldownDurationParserTests.cs`. All MUST pass.

**Checkpoint**: US3 is complete.

---

## Phase 6: User Story 4 - See the new behaviour in the test endpoint and in conditions (Priority: P2)

**Goal**: The new rules apply in `POST /api/ocr/read` and in the `ocrText` condition, and the OpenAPI text describes them.

**Independent Test**: `POST /api/ocr/read` with a fake OCR result `0156:11` gives `parsed.value` `01:56:11`. An `ocrText` condition with a fake read `mmO300:26` and `expected: "03:00:26"` is true.

- [ ] T015 [P] [US4] In `tests/unit/Ocr/OcrReadServiceTests.cs`, add a test with the lenient parser and a fake OCR result `0156:11`: `parsed.value` is `01:56:11` and `parsed.totalSeconds` is 6971. Use the fakes that the file already has.
- [ ] T016 [P] [US4] In `tests/unit/Services/Ocr/OcrTextConditionReaderTests.cs`, add a test with `Condition(parser: "hh:mm:ss-lenient")`, a fake OCR result `mmO300:26`, and `expected: "03:00:26"`: the condition is true. Use the helpers that the file already has.
- [ ] T017 [P] [US4] In `tests/contract/Ocr/OcrReadContractTests.cs`, add a contract test with `parser: "hh:mm:ss-lenient"` and a fake OCR result `0156:11`: status 200, `parsed.value` `01:56:11`, `parsed.totalSeconds` 6971. Use the same fake OCR setup as the existing lenient test in the file.
- [ ] T018 [P] [US4] In `tests/contract/Ocr/OcrReadOpenApiTests.cs` and `tests/contract/Sequences/OcrTextConditionOpenApiTests.cs`, extend `ParserFieldNamesTheLenientParser`, and in `tests/contract/Sequences/PrimitiveActionTypesOpenApiTests.cs` extend the `reschedule-self` test that checks `hh:mm:ss-lenient`: the `parser` description also contains `0156:11` and `above 59`. The test must fail before T019.
- [ ] T019 [US4] Change `src/GameBot.Service/Swagger/OcrParserDescriptions.cs`: rewrite `ParserField` in STE with the text of the section "OpenAPI text" of `contracts/ocr-parser.md`.
- [ ] T020 [US4] Run T015 to T018 and the full contract tests `tests/contract/Ocr` and `tests/contract/Sequences`. All MUST pass.

**Checkpoint**: All user stories are complete.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [ ] T021 [P] Update `docs/architecture.md`: in the `POST /api/ocr/read` text (the lines that start "The lenient parser removes one character", near line 787), add the new rule in STE (3 or 4 digits, one separator, and 2 digits give `H?HMM:SS`; letters and marks before the first digit are ignored for this form; `0156:11` gives 01:56:11) and the minute limit (a minute field above 59 gives no value), and name feature 221, issue 447. Check the other lines that name `hh:mm:ss-lenient` (search the file) and change any text that the new rule makes wrong. Refresh the `_Last reviewed:` line at the top of the file (constitution Principle V): set the date to 2026-12-05 and put "feature 221, issue 447: the lenient parser reads 3 or 4 digits before the last colon as hours and minutes and gives no value for a minute field above 59, see the `POST /api/ocr/read` text" before the current feature 220 note.
- [ ] T022 [P] Add a `CHANGELOG.md` entry for feature 221 (issue #447) in STE, in the format of the existing entries: the lenient parser reads 3 or 4 digits before the last colon as hours and minutes (`0156:11` gives 01:56:11, `mmO300:26` gives 03:00:26), and it never gives a value with a minute field above 59 (`03200: 27` and `2158: 20` stay unread, so the booking uses its fallback). The parser `hh:mm:ss` does not change.
- [ ] T023 [P] Add a row `| 221 | Read 3 or 4 digits before the last colon as hours and minutes (hh:mm:ss-lenient parser) | Implemented |` to `specs/STATUS.md` after row 220, and set the **Status** line of `specs/221-ocr-hhmm-lenient-countdown/spec.md` to `Implemented`. Feature 221 changes the rule of feature 220 (constitution Principle V): set the **Status** line of `specs/220-ocr-positional-countdown/spec.md` to `Implemented (iterated by 221)` and change the status of row 220 in `specs/STATUS.md` to `Implemented (iterated by 221)`.
- [ ] T024 Check STE (constitution Principle VI) in all new and changed text: code comments, OpenAPI text, docs, CHANGELOG.
- [ ] T025 Check the shard balance rule (constitution, Workflow; `docs/ci-time.md`, "Shard balance rule"): build the solution in Release, then run `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project unit` and `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project contract`. If a script exits with status 1, split the shard that it names in the same change, as `docs/ci-time.md` describes.
- [ ] T026 Build the solution with `dotnet build "C:\src\GameBot\GameBot.sln" -c Debug` (no new warnings; the build treats analyzer warnings as errors in CI) and run the full test projects `tests/unit/GameBot.UnitTests.csproj` and `tests/contract/GameBot.ContractTests.csproj`. All MUST pass.

---

## Dependencies & Execution Order

- Phase 1 (T001) before all.
- Phase 2: T002 before T003 (test first). T003 before T004 (T004 calls the overload).
- US1 (Phase 3), US2 (Phase 4), US3 (Phase 5): depend on T004 only. T005, T008, T009, and T013 change the same test
  file `ColonTolerantDurationParserTests.cs`, so do them one after the other (the [P] marks are in relation to tasks
  in other files). T012 and T002 change the same file `CooldownDurationParserTests.cs`: do T012 after T002.
- US4 (Phase 6): depends on T004. T019 is independent of the other US4 tasks except T018 (test first).
- Phase 7 after all stories. T025 before T026. T026 last.

## Success criteria map

- SC-001: T005. SC-002: T008, T010. SC-003: T012, T026. SC-004: T009, T013, T014. SC-005: T005 (`mmO300:26`,
  `0156:11`) together with T008 (`03200: 27`, `2158: 20`).

## Parallel Example

```text
After T004:
  T005 (ColonTolerantDurationParserTests.cs)   |  T006 (OcrOffsetResolverTests.cs)
  T010 (OcrDurationParsersTests.cs)            |  T015 (OcrReadServiceTests.cs)
  T016 (OcrTextConditionReaderTests.cs)        |  T017 (OcrReadContractTests.cs)
  T018 (OpenApi tests)                         |  T021, T022, T023 (docs)
```

## Implementation Strategy

- **MVP**: Phase 1, Phase 2, Phase 3 (US1). Then US2 and US3 (both P1, mostly tests of the same change). Then US4
  (OpenAPI text and the three places) and Polish.
- One commit for the implementation after T026 (the pipeline commits it).
