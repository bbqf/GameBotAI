---

description: "Task list for feature 220: read more damaged countdown forms by position"
---

# Tasks: Read more damaged countdown forms by position

**Input**: Design documents from `specs/220-ocr-positional-countdown/`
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

**Purpose**: The three-part check that the positional rule (US2) needs, and the new rule order of the parser that all stories use.

- [ ] T002 [P] Add tests to `tests/unit/Sequences/CooldownDurationParserTests.cs` for the new internal overload `CooldownDurationParser.TryParse(string?, out TimeSpan, out bool isThreePart)`: `02:39:34` gives true and `isThreePart` true; `06:22` and `01=06:22` give true and `isThreePart` false; `1d` gives true and `isThreePart` false; `abc` gives false and `isThreePart` false. For each case the value MUST be equal to the value of the public `TryParse`. The unit test project can call `internal` members of `GameBot.Domain`: `src/GameBot.Domain/Properties/InternalsVisibleTo.cs` already has `InternalsVisibleTo("GameBot.UnitTests")`.
- [ ] T003 Add the overload in `src/GameBot.Domain/Commands/SelfReschedule/CooldownDurationParser.cs`: `internal static bool TryParse(string? ocrText, out TimeSpan value, out bool isThreePart)`. Move the body of the public `TryParse` into it. Set `isThreePart = match.Groups[3].Success` only on the path that matched the time token; set it to `false` on all other paths (blank text, day token alone, no match). The public method calls the overload and drops `isThreePart`. No behaviour change. Add an STE XML summary.
- [ ] T004 Rewrite `src/GameBot.Domain/Commands/SelfReschedule/ColonTolerantDurationParser.cs` to the rule of `specs/220-ocr-positional-countdown/contracts/ocr-parser.md`, steps 1 to 5: (1) blank text gives false; (2) prepare: `CooldownDurationParser.NormalizeDigits(ocrText.Trim())`, then remove the first character if `!char.IsLetterOrDigit`, then remove the last character if the text is not empty and `!char.IsLetterOrDigit`; (3) positional rule: length 8 and ASCII digits (`c is >= '0' and <= '9'`) at indexes 0, 1, 3, 4, 6, 7; if minutes (indexes 3-4) and seconds (indexes 6-7) are 59 or less, return `new TimeSpan(h, m, s)`; else return `CooldownDurationParser.TryParse(ocrText, out value, out var isThreePart) && isThreePart` (set `value = default` when the result is false); (4) stray-digit rule: length > 8, `text[^9]` is an ASCII digit, the last 8 characters have ASCII digits at indexes 0, 1, 3, 4, 6, 7 and `:` at indexes 2 and 5; read them with the same helper as step 3; return the value if minutes and seconds are 59 or less, else go to step 5; (5) return `CooldownDurationParser.TryParse(ocrText, out value)`. Remove the old colon rule step and the `IsColonSubstitute` method (research R6). No regular expression. Update the STE XML summary: the rule order and the examples `01206722)` gives 01:06:22, `01=06:22` gives 01:06:22, `901:47:53` gives 01:47:53.

**Checkpoint**: The parser has the new rule order. T002 passes.

---

## Phase 3: User Story 1 - Book the real countdown when OCR reads a colon as a digit or adds an additional character (Priority: P1) MVP

**Goal**: The 7 new reads of the issue give their probable value.

**Independent Test**: `ColonTolerantDurationParser.TryParse` on each read of the "New values" table of `contracts/ocr-parser.md` gives the listed value.

- [ ] T005 [P] [US1] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `ReadsTheNewForms` with each row of the "New values (issue #444)" table of `contracts/ocr-parser.md` except `01=06:22` (US2): `00708228)`, `00705228)`, `00706709!`, `901:47:53`, `01206722)`, `01704735"`, `01704750!`, `1901:47:53`, with the listed hours, minutes, and seconds. Add a short STE class summary line that names issue #444.
- [ ] T006 [P] [US1] In `tests/unit/Sequences/OcrOffsetResolverTests.cs`, add cases to the lenient parser theory (use the fakes that the file already has): with `Parser = "hh:mm:ss-lenient"`, `01206722)` gives 01:06:22, `00706709!` gives 00:06:09, and `901:47:53` gives 01:47:53, each with source `Ocr`. Add one case where the value is above `Max` and the fallback is booked with reason `out-of-bounds` (for example `901:47:53` with `Max` 1 hour).
- [ ] T007 [US1] Run T005 and T006. All MUST pass after T004.

**Checkpoint**: US1 is complete and testable on its own.

---

## Phase 4: User Story 2 - Never book a value from a fragment of the countdown (Priority: P1)

**Goal**: An 8-character read in the positional form never gives a two-part fragment value.

**Independent Test**: `01=06:22` gives 01:06:22. `01=06:75` gives no value.

- [ ] T008 [P] [US2] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Fact]` `ReadsTheHoursBeforeAFragment`: `01=06:22` gives 01:06:22 (and is not 00:06:22). Add a `[Theory]` `ChangesTheFragmentValueOnPurpose` with the rows of the "Changed on purpose" table: `00121720` gives 00:21:20, `00:21720` gives 00:21:20, `01%30:57` gives 01:30:57, `01311:20` gives 01:11:20. Remove `00121720`, `00:21720`, `01%30:57`, and `01311:20` from the existing theories `GivesTheValueOfTheDefaultParserWhenItHasOne` and `GivesNoValueForOtherText`.
- [ ] T009 [P] [US2] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add to `GivesNoValueForOtherText`: `01=06:75`, `01704735")`, and `01704735a`. Keep `00799700`, `((00721720)`, `0072172`, empty, white space, and `null`.
- [ ] T010 [P] [US2] In `tests/unit/Sequences/OcrDurationParsersTests.cs`, add a test: `OcrDurationParsers.TryParse("hh:mm:ss-lenient", "01=06:22", out var value)` gives true and 01:06:22; `OcrDurationParsers.TryParse("hh:mm:ss", "01=06:22", out var plain)` gives true and 00:06:22 (the default parser does not change, FR-009).
- [ ] T011 [US2] Run T008 to T010. All MUST pass after T004.

**Checkpoint**: US2 is complete.

---

## Phase 5: User Story 3 - Keep every value that the lenient parser gives today (Priority: P1)

**Goal**: No value of today changes, except the cases of US2.

**Independent Test**: The "Same value as today" rows of `contracts/ocr-parser.md` give the same result as `CooldownDurationParser.TryParse` or the listed value.

- [ ] T012 [P] [US3] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add to the theory `ReadsTheValue` the live-check reads `00705748)` 00:05:48, `01705704)` 01:05:04, `01705702)` 01:05:02, `01704759)` 01:04:59, `01704732)` 01:04:32, `01704729)` 01:04:29, `01704744)` 01:04:44, `01704747` 01:04:47. Keep the existing rows of feature 219 (`00721720)`, `(00722700)`, `01705705)`, `00745719)`, `02:39:34`, `  00721720)  `, `O0721720)`, `00a21b20`).
- [ ] T013 [P] [US3] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add to the theory `GivesTheValueOfTheDefaultParserWhenItHasOne`: `05:30`, `1d 02:00:00`, `x01:47:53`, `00:75:00`, `901:47:75`. Keep `0130:35`, `02:39:34`, `1d 23:29:10`, `00799700`, `((00721720)`, `0072172`, empty, and white space.
- [ ] T014 [US3] Run all tests of `tests/unit/Sequences/ColonTolerantDurationParserTests.cs` and `tests/unit/Sequences/CooldownDurationParserTests.cs`. All MUST pass.

**Checkpoint**: US3 is complete.

---

## Phase 6: User Story 4 - See the new behaviour in the test endpoint and in conditions (Priority: P2)

**Goal**: The new rules apply in `POST /api/ocr/read` and in the `ocrText` condition, and the OpenAPI text describes them.

**Independent Test**: `POST /api/ocr/read` with a fake OCR result `01206722)` gives `parsed.value` `01:06:22`. An `ocrText` condition with a fake read `01=06:22` and `expected: "01:06:22"` is true.

- [ ] T015 [P] [US4] In `tests/unit/Ocr/OcrReadServiceTests.cs`, add a test with the lenient parser and a fake OCR result `01206722)`: `parsed.value` is `01:06:22` and `parsed.totalSeconds` is 3982. Use the fakes that the file already has.
- [ ] T016 [P] [US4] In `tests/unit/Services/Ocr/OcrTextConditionReaderTests.cs`, add a test with `Condition(parser: "hh:mm:ss-lenient")`, a fake OCR result `01=06:22`, and `expected: "01:06:22"`: the condition is true. Use the helpers that the file already has.
- [ ] T017 [P] [US4] In `tests/contract/Ocr/OcrReadContractTests.cs`, add a contract test with `parser: "hh:mm:ss-lenient"` and a fake OCR result `01206722)`: status 200, `parsed.value` `01:06:22`, `parsed.totalSeconds` 3982. Use the same fake OCR setup as the existing lenient test in the file.
- [ ] T018 [P] [US4] In `tests/contract/Ocr/OcrReadOpenApiTests.cs` and `tests/contract/Sequences/OcrTextConditionOpenApiTests.cs`, extend `ParserFieldNamesTheLenientParser`, and in `tests/contract/Sequences/PrimitiveActionTypesOpenApiTests.cs` extend the `reschedule-self` test that checks `hh:mm:ss-lenient` (near line 172): the `parser` description also contains `any character` and `901:47:53`. (`HH?MM?SS` is already in the text of today, so do not use it as the new check: the test must fail before T019.)
- [ ] T019 [US4] Change `src/GameBot.Service/Swagger/OcrParserDescriptions.cs`: rewrite `ParserField` in STE per the section "OpenAPI text" of `contracts/ocr-parser.md`. Suggested text: "A parser name: hh:mm:ss or hh:mm:ss-lenient. The name is not case-sensitive. hh:mm:ss-lenient removes one character that is not a letter or a digit at each end. Then 8 characters in the form HH?MM?SS, where ? is any character, give HH:MM:SS. A digit before HH:MM:SS is ignored. Minutes and seconds must be 59 or less. Other text uses the hh:mm:ss rules. For example, 01206722) gives 01:06:22 and 901:47:53 gives 01:47:53."
- [ ] T020 [US4] Run T015 to T018 and the full contract tests `tests/contract/Ocr` and `tests/contract/Sequences`. All MUST pass.

**Checkpoint**: All user stories are complete.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [ ] T021 [P] Update `docs/architecture.md`: in the `POST /api/ocr/read` text (the lines that start "The lenient parser first uses the `hh:mm:ss` rules"), describe the new rule order in STE with the examples `01206722)` gives 01:06:22 and `901:47:53` gives 01:47:53, and say that `01=06:22` gives 01:06:22. Check the other lines that name `hh:mm:ss-lenient` (search the file) and change any text that describes the old colon rule. Update the "Last reviewed" date to 2026-12-04 if the file has one.
- [ ] T022 [P] Add a `CHANGELOG.md` entry for feature 220 (issue #444) in STE under the unreleased or newest section, in the format of the existing entries: the lenient parser reads a countdown where OCR reads a colon as a digit, where one character that is not a letter or a digit is at an end, and where one more digit is before the hours; it gives 01:06:22 for `01=06:22`, not 00:06:22.
- [ ] T023 [P] Add a row for `220-ocr-positional-countdown` to `specs/STATUS.md` in the format of the existing rows, and set the **Status** line of `specs/220-ocr-positional-countdown/spec.md` to `Implemented`. Feature 220 changes the rule of feature 219 (constitution Principle V): set the **Status** line of `specs/219-ocr-colon-tolerant-countdown/spec.md` to `Implemented (iterated by 220)` and change the status of row 219 in `specs/STATUS.md` to `Implemented (iterated by 220)`.
- [ ] T024 Check STE (constitution Principle VI) in all new and changed text: code comments, OpenAPI text, docs, CHANGELOG.
- [ ] T025 Check the shard balance rule (constitution, Workflow; `docs/ci-time.md`, "Shard balance rule"): build the solution in Release, then run `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project unit` and `& "C:\src\GameBot\scripts\ci\measure-shards.ps1" -Project contract`. If a script exits with status 1, split the shard that it names in the same change, as `docs/ci-time.md` describes.
- [ ] T026 Build the solution with `dotnet build "C:\src\GameBot\GameBot.sln" -c Debug` (no new warnings; the build treats analyzer warnings as errors in CI) and run the full test projects `tests/unit/GameBot.UnitTests.csproj` and `tests/contract/GameBot.ContractTests.csproj`. All MUST pass.

---

## Dependencies & Execution Order

- Phase 1 (T001) before all.
- Phase 2: T002 before T003 (test first). T003 before T004 (T004 calls the overload).
- US1 (Phase 3), US2 (Phase 4), US3 (Phase 5): depend on T004 only. They change the same test file
  `ColonTolerantDurationParserTests.cs`, so do T005, T008, T009, T012, T013 one after the other (the [P] marks are
  in relation to tasks in other files).
- US4 (Phase 6): depends on T004. T019 is independent of the other US4 tasks except T018 (test first).
- Phase 7 after all stories. T025 before T026. T026 last.

## Success criteria map

- SC-001: T005. SC-002: T008. SC-003: T012, T013. SC-004: T009, T013. SC-005: T010, T026.
- SC-006 (10 of 10 live reads): T005 (`01206722)`, `01704735"`, `01704750!`) together with T012 (the 7 reads that
  parse today).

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
