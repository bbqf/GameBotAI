---

description: "Task list for feature 233: read a 9-character countdown by position, and N as 0, in hh:mm:ss-lenient"
---

# Tasks: Read a 9-character countdown by position, and N as 0, in hh:mm:ss-lenient

**Input**: Design documents from `specs/233-ocr-lenient-nine-char/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/ocr-parser.md, quickstart.md

**Tests**: The spec requires tests (SC-001 to SC-005, constitution Principle II). This is a bug fix: write the tests
for the issue reads first and make sure that they fail before the code change (T003). The compatibility tests pass
before and after.

**Organization**: Tasks are grouped by user story. All text (comments, OpenAPI text, docs) MUST obey STE
(constitution Principle VI).

**Work folder**: The repository root is the git worktree `C:\src\GameBot-463` on the branch
`233-ocr-lenient-nine-char`. All paths below are relative to this root. Use absolute paths under this root in commands.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: The user story of the task (US1 to US4)

---

## Phase 1: Setup

**Purpose**: Make sure that the base is green before the change.

- [ ] T001 Build the solution with `dotnet build "C:\src\GameBot-463\GameBot.sln" -c Debug` and run the existing parser tests with `dotnet test "C:\src\GameBot-463\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ColonTolerantDurationParser|FullyQualifiedName~CooldownDurationParser|FullyQualifiedName~OcrDurationParsers"`. Record the result. A red result is a hard stop.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The failing tests for the issue (bug fix rule), then the parser change that all stories use.

- [ ] T002 In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `ReadsNineCharactersByPosition` with the rows `007227317` 00:22:31 and `700722731` 00:22:31, and a `[Theory]` `ReadsNAsZeroAtADigitPosition` with the row `ON207:41` 00:07:41. Change the class summary line to name issues #442, #444, #447, #454, and #463.
- [ ] T003 Run T002. All three rows MUST fail before T004. Record the result.
- [ ] T004 Change `src/GameBot.Domain/Commands/SelfReschedule/ColonTolerantDurationParser.cs`. Use the "Design notes" of `plan.md` and the "Rule steps" of `contracts/ocr-parser.md`. Do these steps:
  - (a) Move the existing rule logic of `TryParse` into a private static method `TryParseExisting(string compact, out string text, out TimeSpan value)`. The moved logic starts at the letter fix and ends at the last `TryParsePlain` call. Do not change this logic. The out value `text` is the prepared text.
  - (b) In `TryParse`, call `TryParseExisting` first. If it returns true, return true.
  - (c) If not, call the new private static method `TryReadWithNAsZero(string text, out TimeSpan value)`. It applies only when `text.Length == 8`. It reads one window at start 0. It has no separator condition.
  - (d) If that gives no value, call the new private static method `TryReadNineCharacters(string text, out TimeSpan value)`. It applies only when `text.Length == 9`.
  - (e) In `TryReadNineCharacters`, window A starts at 0, and its extra character is `text[8]`. Window B starts at 1, and its extra character is `text[0]`.
  - (f) A window qualifies when all six digit positions pass the digit read. The separators must agree: `text[start + 2] == text[start + 5]`. The extra character must be `0` to `9`. Minutes and seconds must be 59 or less.
  - (g) When exactly one window qualifies, return its value. When two or zero windows qualify, return false.
  - (h) Add a private static helper `TryDigit(char c, out int digit)`. It gives `c - '0'` for `0` to `9` and `0` for the uppercase `N`. It gives false for each other character. Use it only at the six digit positions of a window in the new methods.
  - (i) Add a private static helper `TryReadWindow(string text, int start, out TimeSpan value)` for the two new methods. It uses `TryDigit` and checks that minutes and seconds are 59 or less.
  - (j) Do not change `HasDigitPlaces`, `TryRead`, or `IsDigit`. The existing rules use them.
  - (k) Keep each method under about 50 lines. Do not change `CooldownDurationParser` or `OcrDurationParsers`.
  - (l) Update the XML summary in STE. Name the two new rules. Say that they apply only when no other rule gives a value. Give the examples `007227317` gives 00:22:31 and `ON207:41` gives 00:07:41.

**Checkpoint**: T002 passes.

---

## Phase 3: User Story 1 - Read a 9-character countdown by position (Priority: P1) MVP

**Goal**: A 9-character text gives the value of the one qualified window.

**Independent Test**: `007227317` gives 00:22:31. `012918737)` gives no value. `000000000` gives no value.

- [ ] T005 [US1] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `GivesNoValueForNineCharactersWithNoSingleWindow` with the rows `012918737)` (no window qualifies), `000000000` (both windows qualify), `((00721720)`, `01704735")`, and `01704735a` (the extra character is not a digit), and `032000: 27` (no window qualifies). Each row gives false. Do not remove or change the existing rows of the theory `GivesNoValueForOtherText`.
- [ ] T006 [P] [US1] In `tests/unit/Sequences/OcrOffsetResolverTests.cs`, add `[InlineData("007227317", 0, 22, 31)]` and `[InlineData("ON207:41", 0, 7, 41)]` to the theory `LenientParserReadsMisreadColons` (near line 179; source `OcrOffsetSource.Ocr`). Add a `[Fact]` `LenientParserRefusesAGarbledNineCharacterRead`: `FakeOcr("012918737)")` with `Spec(parser: "hh:mm:ss-lenient")` gives source `OcrOffsetSource.Fallback` and reason `parse-failed`.
- [ ] T007 [P] [US1] In `tests/unit/Sequences/OcrDurationParsersTests.cs`, after `LenientParserRemovesWhiteSpace` (near line 59), add a `[Fact]` `LenientParserReadsNineCharactersByPosition`: `OcrDurationParsers.TryParse("hh:mm:ss-lenient", "007227317", out var value)` gives true and 00:22:31.
- [ ] T008 [US1] Run T005 to T007. All MUST pass after T004.

**Checkpoint**: US1 is complete and testable on its own.

---

## Phase 4: User Story 2 - Read N as 0 at a digit position (Priority: P1)

**Goal**: `ON207:41` gives 00:07:41. `N` is read as `0` only at a digit position of the new rules.

**Independent Test**: `ON207:41` gives 00:07:41. `OORI8AT8)` and `On207:41` give no value. The parser `hh:mm:ss` gives the same result for `ON207:41` as before.

- [ ] T009 [US2] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`: (a) add a `[Theory]` `GivesNoValueForOtherLettersAtADigitPosition` with the rows `OORI8AT8)` and `On207:41` (lowercase `n` is not read as `0`); each row gives false; (b) add a `[Fact]` `ReadsNAtADigitPositionOfANineCharacterWindow`: `0N7227317` gives true and 00:22:31; (c) add a `[Theory]` `ReadsNOnlyAtADigitPositionOfANineCharacterWindow` with the rows `00722731N` (`N` as the extra character) and `00N220317` (`N` at a separator position is not `0`); each row gives false. The rows come from `contracts/ocr-parser.md`.
- [ ] T010 [P] [US2] In `tests/unit/Sequences/CooldownDurationParserTests.cs`, add a `[Fact]` `DoesNotReadNAsZero`: `CooldownDurationParser.TryParse("ON207:41", out var value)` gives true and 03:27:41 (the `hh:mm:ss` rules read `207:41` as 207 minutes and 41 seconds). The parser `hh:mm:ss` does not change, so this test passes before and after T004. This records spec FR-006.
- [ ] T011 [US2] Run T009 and T010. All MUST pass.

**Checkpoint**: US2 is complete.

---

## Phase 5: User Story 3 - Keep all other results (Priority: P1)

**Goal**: Each text that gives a value today gives the same value. `hh:mm:ss` does not change.

**Independent Test**: All existing lenient tests pass with no change in expected values. The table rows with "no change" in `contracts/ocr-parser.md` give their values.

- [ ] T012 [US3] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `KeepsTheValuesOfTheDocExamples` with the rows `(00700726)` 00:00:26, `00721720)` 00:21:20, `01206722)` 01:06:22, `01=06:22` 01:06:22, `901:47:53` 01:47:53, `701: 24:27` 01:24:27, `0156:11` 01:56:11, `mmO300:26` 03:00:26, `03200: 27` 03:00:27, and `2158: 20` 21:58:20. Make sure that all existing theories and facts of the file stay with no change in expected values (spec FR-002).
- [ ] T013 [US3] Run all tests of `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, `tests/unit/Sequences/CooldownDurationParserTests.cs`, `tests/unit/Sequences/OcrDurationParsersTests.cs`, and `tests/unit/Sequences/OcrOffsetResolverTests.cs`. All MUST pass.

**Checkpoint**: US3 is complete.

---

## Phase 6: User Story 4 - The same behaviour in all three places (Priority: P2)

**Goal**: The new rules apply in `POST /api/ocr/read` and in the `ocrText` condition, the raw text does not change, and the OpenAPI text describes the new rules.

**Independent Test**: `POST /api/ocr/read` with a fake OCR result `007227317` gives `parsed.value` `00:22:31` and `text` `007227317`. An `ocrText` condition with a fake read `ON207:41` parses `00:07:41`.

- [ ] T014 [P] [US4] In `tests/unit/Ocr/OcrReadServiceTests.cs`, after `LenientParseRemovesWhiteSpace` (near line 286), add a `[Fact]` `LenientParseReadsNineCharactersByPosition`: `Service(OneSession(), new FakeFrames(), new FakeOcr("007227317")).Read(Req(parser: "hh:mm:ss-lenient"))` gives `Parsed.Value` `00:22:31`, `Parsed.TotalSeconds` 1351, and the raw text property of the response is `007227317` (spec FR-008). Add a `[Fact]` `LenientParseReadsNAsZero` with `FakeOcr("ON207:41")`: `Parsed.Value` `00:07:41`, `Parsed.TotalSeconds` 461, and the raw text `ON207:41`. Use the same helpers and property names as `LenientParseRemovesWhiteSpace`.
- [ ] T015 [P] [US4] In `tests/unit/Services/Ocr/OcrTextConditionReaderTests.cs`, after `TheLenientParserRemovesWhiteSpace` (near line 170), add a `[Fact]` `TheLenientParserReadsNAsZero`: `ReadAsync(Condition(parser: "hh:mm:ss-lenient"), new FakeFrames(), new FakeOcr("ON207:41"))` gives `FailureReason` null and `Parsed` `00:07:41`. Add a `[Fact]` `TheLenientParserReadsNineCharactersByPosition` with `FakeOcr("007227317")`: `FailureReason` null and `Parsed` `00:22:31`. Use the same assertions as `TheLenientParserRemovesWhiteSpace`. With T006 and T014, both texts are tested in all three places (spec SC-005).
- [ ] T016 [P] [US4] In `tests/contract/Ocr/OcrReadContractTests.cs`, after `LenientParserRemovesWhiteSpace` (near line 152), add a contract test `LenientParserReadsNineCharactersByPosition` with `host.Ocr.Text = "007227317"` and `parser = "hh:mm:ss-lenient"`: status 200, `text` `007227317`, `parsed.value` `00:22:31`, and `parsed.totalSeconds` 1351.
- [ ] T017 [P] [US4] In `tests/contract/Ocr/OcrReadOpenApiTests.cs` (near line 39) and `tests/contract/Sequences/OcrTextConditionOpenApiTests.cs` (near line 66), extend `ParserFieldNamesTheLenientParser`, and in `tests/contract/Sequences/PrimitiveActionTypesOpenApiTests.cs` (near line 175) extend the `reschedule-self` check: the `parser` description also contains `007227317` and `ON207:41`. The tests MUST fail before T018.
- [ ] T018 [US4] Change `src/GameBot.Service/Swagger/OcrParserDescriptions.cs`: in `ParserField`, after the sentence "Other text uses the hh:mm:ss rules, but a minute field above 59 gives no value.", add the two sentences of the "OpenAPI" item of the plan "Design notes": "When no rule gives a value, an N at a digit position of HH?MM?SS is read as 0 (ON207:41 gives 00:07:41)." and "Then 9 characters give the value of the one window of 8 characters with two equal separators and a digit as the extra character (007227317 gives 00:22:31)." Keep all other text, so the strings that the existing contract tests check stay.
- [ ] T019 [US4] Run T014 to T017 and the full contract tests of `tests/contract/Ocr` and `tests/contract/Sequences`. All MUST pass.

**Checkpoint**: All user stories are complete.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [ ] T020 [P] Update `docs/architecture.md`: in the `POST /api/ocr/read` text (near line 842, after "Other text uses the `hh:mm:ss` rules, but a value with a minute field above 59 gives no value (feature 221, issue 447; feature 220, issue 444)."), add in STE: "When no rule gives a value, an `N` at a digit position of HH?MM?SS is read as `0` (`ON207:41` gives 00:07:41). Then 9 characters give the value of the one window of 8 characters with two equal separators and a digit as the extra character (`007227317` gives 00:22:31; `012918737)` gives no value; feature 233, issue 463)." Search the file for other text on `hh:mm:ss-lenient` and change any text that the new rules make wrong. Refresh the `_Last reviewed:` line at the top of the file (constitution Principle V): set the date to the implementation date in the `YYYY-MM-DD` format of the existing line, and put "feature 233, issue 463: the lenient parser reads a 9-character countdown by position and an `N` at a digit position as `0`, see the `POST /api/ocr/read` text. Earlier: " before the current feature 231 note.
- [ ] T021 [P] Add a `CHANGELOG.md` entry under `## [Unreleased]` for feature 233 (issue #463) in STE, in the format of the existing entries: the lenient parser `hh:mm:ss-lenient` reads a 9-character countdown by position (`007227317` gives 00:22:31, not the fallback) and an `N` at a digit position as `0` (`ON207:41` gives 00:07:41). The rules apply only when no other rule gives a value, so each value of today stays the same. Garbled reads such as `012918737)` and `OORI8AT8)` stay unread. The parser `hh:mm:ss` and the raw OCR text do not change.
- [ ] T022 [P] Add a row `| 233 | Read a 9-character countdown by position, and N as 0, in hh:mm:ss-lenient | Implemented |` to `specs/STATUS.md` after the last row (row 231 or a later row), and set the **Status** line of `specs/233-ocr-lenient-nine-char/spec.md` to `Implemented`. Feature 233 extends the parser of feature 227 (constitution Principle V): set the **Status** line of `specs/227-fix-lenient-ocr-whitespace/spec.md` to `Implemented (iterated by 233)` and change the status of row 227 in `specs/STATUS.md` to `Implemented (iterated by 233)`.
- [ ] T023 Check STE (constitution Principle VI) in all new and changed text: code comments, OpenAPI text, docs, CHANGELOG.
- [ ] T024 Check the shard balance rule (constitution, Workflow; `docs/ci-time.md`, "Shard balance rule"): build the solution in Release, then run `& "C:\src\GameBot-463\scripts\ci\measure-shards.ps1" -Project unit` and `& "C:\src\GameBot-463\scripts\ci\measure-shards.ps1" -Project contract`. If a script exits with status 1, split the shard that it names in the same change, as `docs/ci-time.md` describes.
- [ ] T025 Build the solution with `dotnet build "C:\src\GameBot-463\GameBot.sln" -c Debug` (no new warnings; the build treats analyzer warnings as errors in CI) and run the full test projects `tests/unit/GameBot.UnitTests.csproj` and `tests/contract/GameBot.ContractTests.csproj`. All MUST pass.

---

## Dependencies & Execution Order

- Phase 1 (T001) before all.
- Phase 2: T002 before T003 before T004 (test first, bug fix rule).
- US1, US2, US3: depend on T004 only. T002, T005, T009, and T012 change the same file
  `ColonTolerantDurationParserTests.cs`, so do them one after the other (the [P] marks are in relation to tasks in
  other files). T010 records the `hh:mm:ss` result; it does not depend on T004.
- US4: depends on T004. T018 after T017 (test first).
- Phase 7 after all stories. T024 before T025. T025 last.

## Success criteria map

- SC-001: T002, T006. SC-002: T005, T009. SC-003: T012, T013, T025. SC-004: T002 (`007227317`, `ON207:41`) together
  with T005 and T009 (`012918737)`, `OORI8AT8)`). SC-005: T006, T014, T015, T016.

## Parallel Example

```text
After T004:
  T006 (OcrOffsetResolverTests.cs)        |  T007 (OcrDurationParsersTests.cs)
  T010 (CooldownDurationParserTests.cs)   |  T014 (OcrReadServiceTests.cs)
  T015 (OcrTextConditionReaderTests.cs)   |  T016 (OcrReadContractTests.cs)
  T017 (OpenApi tests)                    |  T020, T021, T022 (docs)
```

## Implementation Strategy

- **MVP**: Phase 1, Phase 2, Phase 3 (US1). Then US2 and US3 (both P1, mostly tests of the same change). Then US4
  (OpenAPI text and the three places) and Polish.
- One commit for the implementation after T025 (the pipeline commits it).
