# Tasks: Read O as 0 and I as 1 at a digit position in hh:mm:ss-lenient

**Input**: Design documents from `specs/236-lenient-ocr-letter-digits/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/ocr-parser.md, quickstart.md

**Tests**: Required. The spec (FR-006) asks for tests of each case. The parser of `master` already gives the expected
results (research R1), so the new parser tests are expected to pass with no parser change. If a new parser test
fails, do T004 (the fallback path); if all pass, skip T004.

**Paths**: all paths are relative to the root of the checkout. `<root>` in a command is the absolute path of the
checkout (for a git worktree, the worktree path). Use absolute paths in PowerShell commands (CLAUDE.md).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an incomplete task)
- **[Story]**: the user story of the task (US1 to US5)

---

## Phase 1: Setup

- [ ] T001 Build the solution with `dotnet build "<root>\GameBot.sln" -c Debug` and run the existing parser tests with `dotnet test "<root>\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ColonTolerantDurationParser|FullyQualifiedName~CooldownDurationParser|FullyQualifiedName~OcrDurationParsers"`. Record the result. A red result is a hard stop.

---

## Phase 2: Foundational (Blocking Prerequisites)

- [ ] T002 In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `ReadsLetterDigitsAtADigitPosition` (spec US1; `contracts/ocr-parser.md`, "Test table") with these rows (text, hours, minutes, seconds): `OIE22E26` 1, 22, 26; `o1:22:26` 1, 22, 26; `0l:22:26` 1, 22, 26; `|0E22E26` 10, 22, 26; `01E2OE26` 1, 20, 26; `01E22EI6` 1, 22, 16; `01O22O26` 1, 22, 26. Each row gives true and the value. Change the class summary line to name issues #442, #444, #447, #454, #463, and #480.
- [ ] T003 Run T002 with `dotnet test "<root>\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ColonTolerantDurationParserTests"`. Record the result. Expected: all rows pass with no parser change (research R1). If all pass, mark T004 as skipped ("not necessary: research R1 confirmed") and continue with Phase 3.
- [ ] T004 Fallback path, only if a row of T002 failed in T003: change `src/GameBot.Domain/Commands/SelfReschedule/ColonTolerantDurationParser.cs` with the smallest change that makes the failing row pass. Read `O`/`o` as `0` and `I`/`l`/`|` as `1` only at a digit position; do not read other letters as digits (spec FR-002); do not change `CooldownDurationParser.NormalizeDigits` or the rule order (spec FR-004). Run all tests of `tests/unit/Sequences/ColonTolerantDurationParserTests.cs` again; all MUST pass. Then in T020 use `### Fixed`, not `### Changed` (spec Clarifications).

**Checkpoint**: T002 passes.

---

## Phase 3: User Story 1 - Read O and I as digits in the 8-character rule (Priority: P1) MVP

**Goal**: `OIE22E26` gives 01:22:26 with the lenient parser.

**Independent Test**: the `OIE22E26` row of T002, and T005.

- [ ] T005 [P] [US1] In `tests/unit/Sequences/OcrDurationParsersTests.cs`, add a `[Fact]` `LenientParserReadsLetterDigits`: `OcrDurationParsers.TryParse("hh:mm:ss-lenient", "OIE22E26", out var value)` gives true and 01:22:26. Put it after the existing lenient facts (for example after `LenientParserReadsNineCharactersByPosition`).

---

## Phase 4: User Story 2 - Read O and I as digits in the 9-character windows (Priority: P1)

**Goal**: both FR-052 windows read `O` and `I` at a digit position.

**Independent Test**: T006.

- [ ] T006 [US2] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `ReadsLetterDigitsInANineCharacterWindow` with the rows `OO7227317` 0, 22, 31 (first window) and `7OO72273I` 0, 22, 31 (last window). Each row gives true and the value. Run it; it MUST pass (if it fails, do T004 for it).

---

## Phase 5: User Story 3 - Do not read other letters as digits (Priority: P1)

**Goal**: `D`, `n`, `Q`, `E`, `S` at a digit position stay letters.

**Independent Test**: T007.

- [ ] T007 [US3] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add a `[Theory]` `GivesNoValueForTheGarbledToDoReads` with the rows `OIE2DE22`, `(Onm22m49`, `OIEQNES6`, and `OIE2nEISo`. Each row gives false. Do not change the existing theories.
- [ ] T008 [P] [US3] In `tests/unit/Sequences/CooldownDurationParserTests.cs`, after `DoesNotReadNAsZero`, add a `[Fact]` `DoesNotReadTheLenientLetterForm`: `CooldownDurationParser.TryParse("OIE22E26", out _)` gives false (the parser `hh:mm:ss` needs real colons; spec FR-004, Edge Cases). Add a one-line comment in STE: "Feature 236: only the lenient parser reads the form HH?MM?SS."

---

## Phase 6: User Story 4 - Keep all other results (Priority: P1)

**Goal**: each value of today stays.

**Independent Test**: T009, T010.

- [ ] T009 [US4] In `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, add the row `[InlineData("(00700513)", 0, 0, 13)]` to the existing theory `KeepsTheValuesOfTheDocExamples`. Do not change other rows.
- [ ] T010 [US4] Run all tests of `tests/unit/Sequences/ColonTolerantDurationParserTests.cs`, `tests/unit/Sequences/CooldownDurationParserTests.cs`, and `tests/unit/Sequences/OcrDurationParsersTests.cs`. All MUST pass with no change in existing expected values.

---

## Phase 7: User Story 5 - The same behavior in all three places (Priority: P2)

**Goal**: `ocrOffset`, `ocrText`, and `POST /api/ocr/read` give 01:22:26 for `OIE22E26`.

**Independent Test**: T011 to T014.

- [ ] T011 [P] [US5] In `tests/unit/Sequences/OcrOffsetResolverTests.cs`, add `[InlineData("OIE22E26", 1, 22, 26)]` to the theory `LenientParserReadsMisreadColons` (after the row `ON207:41`). The theory checks source `OcrOffsetSource.Ocr` and the offset.
- [ ] T012 [P] [US5] In `tests/unit/Services/Ocr/OcrTextConditionReaderTests.cs`, after `TheLenientParserReadsNineCharactersByPosition`, add a `[Fact]` `TheLenientParserReadsLetterDigits`: `ReadAsync(Condition(parser: "hh:mm:ss-lenient"), new FakeFrames(), new FakeOcr("OIE22E26"))` gives `FailureReason` null and `Parsed` `01:22:26`.
- [ ] T013 [P] [US5] In `tests/unit/Ocr/OcrReadServiceTests.cs`, after `LenientParseReadsNAsZero`, add a `[Fact]` `LenientParseReadsLetterDigits`: `Service(OneSession(), new FakeFrames(), new FakeOcr("OIE22E26")).Read(Req(parser: "hh:mm:ss-lenient"))` gives `Response.Text` `OIE22E26` (raw text kept, spec FR-008), `Parsed.Value` `01:22:26`, and `Parsed.TotalSeconds` 4946.
- [ ] T014 [P] [US5] In `tests/contract/Ocr/OcrReadContractTests.cs`, after `LenientParserReadsNineCharactersByPosition`, add a contract test `LenientParserReadsLetterDigits` in the same form: `host.Ocr.Text = "OIE22E26"`, `parser = "hh:mm:ss-lenient"`; status 200, `text` `OIE22E26`, `parsed.value` `01:22:26`, `parsed.totalSeconds` 4946 (spec US5 scenario 1; constitution II, contract test of the endpoint).
- [ ] T015 [P] [US5] In `tests/contract/Ocr/OcrReadOpenApiTests.cs` (test `ParserFieldNamesTheLenientParser`, near line 40), `tests/contract/Sequences/OcrTextConditionOpenApiTests.cs` (near line 67), and `tests/contract/Sequences/PrimitiveActionTypesOpenApiTests.cs` (the `reschedule-self` `ocrOffset.parser` check, near line 176), add `.And.Contain("OIE22E26")` to the existing `parser` description check. These checks MUST fail before T016.
- [ ] T016 [US5] Change `src/GameBot.Service/Swagger/OcrParserDescriptions.cs`: in `ParserField`, after the sentence `"hh:mm:ss-lenient first removes all white space. "`, add the sentence `"It reads O and o as 0, and I, l and | as 1 (OIE22E26 gives 01:22:26). "`. Keep all other text, so the strings that the existing contract tests check stay (`any character`, `901:47:53`, `0156:11`, `above 59`, `removes all white space`, `701: 24:27`, `007227317`, `ON207:41`).
- [ ] T017 [US5] Change the `<summary>` comment of `src/GameBot.Domain/Commands/SelfReschedule/ColonTolerantDurationParser.cs`: replace "applies the letter-to-digit corrections" with "applies the letter fix (`O` and `o` to 0; `I`, `l`, and `|` to 1, also at each digit position of the positional rules, so <c>OIE22E26</c> gives 01:22:26)". Comment only, in STE. No logic change (unless T004 ran).
- [ ] T018 [US5] Run T011 to T015 and the full contract tests of `tests/contract/Ocr` and `tests/contract/Sequences` (`dotnet test "<root>\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~GameBot.ContractTests.Ocr|FullyQualifiedName~GameBot.ContractTests.Sequences"`; check the namespace in the files and change the filter if it differs). All MUST pass.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [ ] T019 [P] Update `docs/architecture.md`: in the `POST /api/ocr/read` text (near line 850), after "The lenient parser first removes all white space (`701: 24:27` gives 01:24:27; feature 227, issue 454).", add in STE: "It reads `O` and `o` as `0`, and `I`, `l`, and `|` as `1`, also at each digit position of the rules below (`OIE22E26` gives 01:22:26; feature 236, issue 480)." Search the file for other text on `hh:mm:ss-lenient` and change any text that is now wrong. Refresh the `_Last reviewed:` line at the top of the file (constitution Principle V): set the date to the implementation date (format `YYYY-MM-DD`) and put "feature 236, issue 480: the lenient parser reads `O` and `o` as `0`, and `I`, `l`, and `|` as `1`, at each digit position (no rule change; now documented and tested), see the `POST /api/ocr/read` text. Earlier: " before the current feature 235 note.
- [ ] T020 [P] Add a `CHANGELOG.md` entry under `## [Unreleased]` in `### Changed` (make this section after `### Fixed` and `### Added` of `[Unreleased]` if it is not there; use `### Fixed` if T004 ran), in STE, in the format of the existing entries: "OCR: the parser `hh:mm:ss-lenient` reads `O` and `o` as `0`, and `I`, `l`, and `|` as `1`, at each digit position of the 8-character rule and of the 9-character windows (`OIE22E26` gives 01:22:26). The parser did this before; the rule is now in the API description and the docs, and tests lock it. Other letters, for example `D`, `n`, `Q`, `E`, and `S`, stay letters, so `OIE2DE22` and `(Onm22m49` stay unread (feature 236, issue 480)." The version line ("The patch version is now X.Y.Z.") is added in pipeline step 10.
- [ ] T021 [P] Add a row `| 236 | Read O as 0 and I as 1 at a digit position in hh:mm:ss-lenient | Implemented |` to `specs/STATUS.md` after the last row. Set the **Status** line of `specs/236-lenient-ocr-letter-digits/spec.md` to `Implemented`. Feature 236 iterates the parser of feature 233 (constitution Principle V): set the **Status** line of `specs/233-ocr-lenient-nine-char/spec.md` to `Implemented (iterated by 236)`, and the status of row 233 in `specs/STATUS.md` to `Implemented (iterated by 236)`.
- [ ] T022 Check STE (constitution Principle VI) in all new and changed text: code comments, OpenAPI text, docs, CHANGELOG.
- [ ] T023 Check the shard balance rule (constitution, Workflow; `docs/ci-time.md`, "Shard balance rule"): build the solution in Release, then run `& "<root>\scripts\ci\measure-shards.ps1" -Project unit` and `& "<root>\scripts\ci\measure-shards.ps1" -Project contract`. If a script exits with status 1, split the shard that it names in the same change, as `docs/ci-time.md` describes.
- [ ] T024 Build the solution with `dotnet build "<root>\GameBot.sln" -c Debug` (no new warnings; CI treats analyzer warnings as errors) and run the full test projects `tests/unit/GameBot.UnitTests.csproj` and `tests/contract/GameBot.ContractTests.csproj`. All MUST pass.
- [ ] T025 Write the PR description (pipeline step 12) with the analysis finding (spec FR-009): the text `OIE22E26` gives 01:22:26 on `master` before this change, because the letter fix runs before the positional rules; if a farm read still gives no value with this build, the operator sends the code points of the raw `text` and the `parser` of the request (`quickstart.md`, "Manual check on a device"). Keep the text in a file in the session scratchpad for `gh pr create --body-file`.

---

## Dependencies & Execution Order

- Phase 1 (T001) before all.
- Phase 2: T002 before T003. T004 only if T003 has a failing row.
- US1 to US4 (T005 to T010): after T003/T004. T002, T006, T007, and T009 change the same file, so do them one after the
  other. T005 and T008 are in other files.
- US5: after T003/T004. T016 after T015 (test first). T017 is independent.
- Phase 8 after all stories. T023 before T024. T024 before T025.

## Coverage

- FR-001: T002, T005, T006. FR-002 and FR-003: T007. FR-004: T008, T009, T010. FR-005: T011 to T014. FR-006: T002, T006, T007,
  T009, T011 to T014. FR-007: T015, T016, T019, T020. FR-008: T013, T014. FR-009: T025.
- SC-001: T002. SC-002: T007, T009. SC-003: T010, T018, T024. SC-004: T011 to T014. SC-005: T016, T019.

## Parallel Example

```text
After T003:
  T005 (OcrDurationParsersTests.cs)       |  T008 (CooldownDurationParserTests.cs)
  T011 (OcrOffsetResolverTests.cs)        |  T012 (OcrTextConditionReaderTests.cs)
  T013 (OcrReadServiceTests.cs)           |  T014 (OcrReadContractTests.cs)
  T015 (OpenApi tests)
  T019, T020, T021 (docs)
```

## Implementation Strategy

- **MVP**: Phase 1, Phase 2, Phase 3 (US1).
- Then US2 to US4 (tests of the same behavior), then US5 (three places and the OpenAPI text), then Phase 8.
- One commit for the implementation after T024 (T025 is the PR text) (the pipeline commits it).
