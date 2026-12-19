# Feature Specification: Read O as 0 and I as 1 at a digit position in hh:mm:ss-lenient

**Feature Branch**: `236-lenient-ocr-letter-digits`
**Created**: 2026-12-19
**Status**: Implemented
**Input**: GitHub issue #480, "FR-053: hh:mm:ss-lenient: read O as 0 and I as 1 in a digit position". Closes #480. Follow-up to FR-052 (feature 233-ocr-lenient-nine-char, #463) and FR-049 (feature 220-ocr-positional-countdown, #444). Related features: 219-ocr-colon-tolerant-countdown (#442), 221-ocr-hhmm-lenient-countdown (#447), 227-fix-lenient-ocr-whitespace (#454).

## Background

The parse format `hh:mm:ss-lenient` reads a countdown from damaged OCR text. The reads of this feature come from a countdown of the same type as in #442, #444, and #463: white digits on a progress bar with a gold or green fill below them. This time the bar is in the Daily To-Do panel of the game.

The issue gives these reads (farm 1, `emulator-5558`, 2026-12-19 15:06 UTC, `POST /api/ocr/read`):

| Raw text | Screen | `hh:mm:ss-lenient` today (issue) | Expected after this feature |
|----------|--------|-----------------------------------|-----------------------------|
| `OIE22E26` (confidence 1.00) | Rider, about 01:22:3x | no value | 01:22:26 |
| `OIE2DE22` (1.00) | Rider, about 01:22:2x | no value | no value (`D` stays a letter) |
| `(Onm22m49` (0.89) | Rider, about 01:22:4x | no value | no value (`n` stays a letter) |
| `(00700513)` (0.52) | Vehicle, 00:00:1x | 00:00:13 | 00:00:13 (no change) |
| `OIEQNES6` | Shooter | no value | no value |
| `OIE2nEISo` | Shooter | no value | no value |

### Finding of the analysis (2026-12-19)

A run of the lenient parser of the current `master` on the exact text `OIE22E26` gives **01:22:26**, not "no value". The other five texts give the expected results of the table. The cause: the common letter fix of both parsers (`O` and `o` to `0`; `I`, `l`, and `|` to `1`) runs **before** the positional rules. This is so since feature 219. Thus the 8-character rule of FR-049 and the two 9-character windows of FR-052 already read these letters as digits, at all positions. FR-052 (PR #472) did not add an `O` rule because the letter fix already did this work.

Thus the "no value" of the issue for `OIE22E26` does not come from the parser rules of `master`. Possible causes, which this feature cannot examine from the repository:

- The request used the parser `hh:mm:ss` or no parser. (`hh:mm:ss` needs real colons. It gives no value for `OIE22E26`.)
- The raw text has a character that is not visible in the issue, for example a character that looks like `O` or `I` but is not the ASCII letter, or an extra character.
- The farm runs an earlier build.

The required behavior of the issue is thus the behavior of today. This feature makes this behavior a fixed, tested, and documented rule. It does not change the parser code, unless a test of this feature fails on `master`.

## Clarifications

### Session 2026-12-19

- Q: The current parser already gives 01:22:26 for `OIE22E26`. What does this feature change? → A: No parser rule changes. The feature adds tests that lock the letter-to-digit reads in the 8-character rule and in the two 9-character windows, and it adds the rule to the OpenAPI text, `docs/architecture.md`, and `CHANGELOG.md`. Reason: the issue asks for a behavior that the code has today. A code change with no failing test adds risk and no value. The tests stop a future change from removing the behavior.
- Q: The issue says "read in a digit position". The letter fix of today changes `O`, `o`, `I`, `l`, and `|` at **all** positions, also at a separator position. Must the feature limit the change to digit positions? → A: No. The letter fix stays as it is at all positions. Reason: FR-006 of feature 233 and the non-goals of the issue ("do not change the parse of a read that does not fit") forbid a change to the common letter fix. At a separator position the result is the same, because the 8-character rule accepts any character at a separator position. The 9-character rule compares the two separators after the letter fix, and that comparison stays as it is.
- Q: What does the feature do about the measured "no value" on the farm? → A: The feature records the finding in the spec and in the PR description, and asks the operator for the code points of the raw text (or the parser name of the request) when a new read of `OIE22E26` still gives no value with a build of this feature. Reason: the repository cannot reproduce the failure. A guess (for example, read Cyrillic or Greek letters as digits) is a non-goal of the issue ("do not read other letters as digits").
- Q: Where does the operator see the finding? → A: In the PR description (the PR closes #480, so the issue links to it). The pipeline does not write a separate issue comment. Reason: the PR is the one output of the pipeline that the issue shows. A separate comment is a step that no task owns.
- Q: In which section of `CHANGELOG.md` is the entry? → A: In `### Changed` of `[Unreleased]` (make the section when it is not there), with the version line. Reason: no behavior is broken or new; the parser rule is now documented and tested. "Fixed" would say that a defect was repaired, and the analysis shows that this is not so.
- Q: What if a new test of this feature fails on `master`? → A: Change the parser in `ColonTolerantDurationParser` so that the test passes, with the smallest change, and keep all existing tests green. Then the CHANGELOG entry goes to `### Fixed`. Reason: the issue requires the behavior; the tests are the contract.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Read O and I as digits in the 8-character rule (Priority: P1)

A sequence author uses `parser: "hh:mm:ss-lenient"` for the camp countdown of the Daily To-Do panel. When OCR reads `OIE22E26`, the value is 01:22:26, not the 1 h fallback.

**Why this priority**: This is the read of the issue that has a known screen value.

**Independent Test**: Run the lenient parser on `OIE22E26`. Make sure that the value is 01:22:26.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `OIE22E26`, **Then** the value is 01:22:26.
2. **Given** the lenient parser, **When** OCR reads an 8-character text in the form `HH?MM?SS` with `O`, `o`, `I`, `l`, or `|` at a digit position, and all other digit positions hold digits, **Then** the letter is read as its digit (`O` and `o` as `0`; `I`, `l`, and `|` as `1`). Examples: `o1:22:26` gives 01:22:26, `0l:22:26` gives 01:22:26, `|0E22E26` gives 10:22:26, `01E2OE26` gives 01:20:26, `01E22EI6` gives 01:22:16.

---

### User Story 2 - Read O and I as digits in the 9-character windows (Priority: P1)

When OCR reads a 9-character text whose qualified window (FR-052) has `O`, `o`, `I`, `l`, or `|` at a digit position, the lenient parser reads the letter as its digit.

**Why this priority**: The issue names the two windows of FR-052.

**Independent Test**: Run the lenient parser on `OO7227317` and `7OO72273I`. Make sure that both values are 00:22:31.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `OO7227317` (the first window, with `O` for `0`), **Then** the value is 00:22:31.
2. **Given** the lenient parser, **When** OCR reads `7OO72273I` (the last window, with `O` for `0` and `I` for `1`), **Then** the value is 00:22:31.

---

### User Story 3 - Do not read other letters as digits (Priority: P1)

Letters other than `O`, `o`, `I`, `l`, `|`, and the `N` of FR-052 stay letters. A text that does not fit the rules gives no value.

**Why this priority**: A wrong value books a wrong time. No value books the fallback, which is safe.

**Independent Test**: Run the lenient parser on `OIE2DE22`, `(Onm22m49`, `OIEQNES6`, and `OIE2nEISo`. Make sure that there is no value.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `OIE2DE22`, **Then** there is no value (`D` at a digit position).
2. **Given** the lenient parser, **When** OCR reads `(Onm22m49`, **Then** there is no value (`n` at a digit position).
3. **Given** the lenient parser, **When** OCR reads `OIEQNES6` or `OIE2nEISo`, **Then** there is no value.

---

### User Story 4 - Keep all other results (Priority: P1)

Each OCR text that gives a value today gives the same value. The parser `hh:mm:ss` does not change.

**Why this priority**: Sequences in production use both parsers.

**Independent Test**: Run all existing tests of `hh:mm:ss` and `hh:mm:ss-lenient`. Make sure that they pass with no change in expected values. Run the lenient parser on `(00700513)`. Make sure that the value is 00:00:13.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `(00700513)`, **Then** the value is 00:00:13 (as today).
2. **Given** the existing tests of features 219, 220, 221, 227, and 233, **When** they run, **Then** they pass with no change in expected values.

---

### User Story 5 - The same behavior in all three places (Priority: P2)

The `ocrOffset` value source, the `ocrText` condition, and `POST /api/ocr/read` give the same result for `OIE22E26` with the lenient parser.

**Why this priority**: The issue names all three places. They share one parser, so one test in each place is sufficient.

**Independent Test**: Call `POST /api/ocr/read` with a fake OCR result of `OIE22E26` and the lenient parser. Make sure that `parsed.value` is `01:22:26`. Evaluate an `ocrText` condition with a fake read `OIE22E26`, the lenient parser, and `expected: "01:22:26"`. Make sure that the condition is true. Resolve an `ocrOffset` with a fake read `OIE22E26`. Make sure that the offset is 01:22:26.

**Acceptance Scenarios**:

1. **Given** a request to `POST /api/ocr/read` with the lenient parser, **When** OCR reads `OIE22E26`, **Then** `parsed.value` is `01:22:26` and the raw text in the answer is `OIE22E26` (no change).
2. **Given** an `ocrText` condition with the lenient parser, **When** OCR reads `OIE22E26`, **Then** the compare uses 01:22:26.
3. **Given** an `ocrOffset` with the lenient parser, **When** OCR reads `OIE22E26`, **Then** the offset is 01:22:26.

---

### Edge Cases

- `OIE22E26`: the letter fix gives `01E22E26`. The positional rule reads 01:22:26.
- `OIE2DE22`: the letter fix gives `01E2DE22`. `D` is at a digit position (minutes). No rule reads `D` as a digit. No value.
- `(Onm22m49`: the letter fix gives `(0nm22m49`. The end-character removal removes `(`. `n` is at a digit position (hours). A lowercase `n` is not read as `0` (feature 233). No value.
- `OIE2nEISo`: 9 characters. The letter fix gives `01E2nE1S0`. Both windows have a letter (`n` or `S`) at a digit position. No value.
- `OIEQNES6`: the letter fix gives `01EQNES6`. `Q` and `S` are at digit positions. No value.
- A letter of the letter fix at a separator position (`01O22O26`): the letter fix changes it to `0`. The 8-character rule accepts any separator. The value is 01:22:26, as today.
- A `|` or `I` at an end: the letter fix runs before the end-character removal, so the end character is a digit and is not removed (as today).
- `hh:mm:ss` on `OIE22E26`: no value, as today (it needs real colons).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: In the 8-character rule of FR-049 (feature 220) and in the two 8-character windows of FR-052 (feature 233), the lenient parser MUST read `O` and `o` as `0`, and `I`, `l`, and `|` as `1`, at a digit position. (The common letter fix of today does this. The feature keeps it.) At a separator position, the letter fix also changes these letters, as it does today; the result does not change (see Clarifications and the Edge Case `01O22O26`).
- **FR-002**: The lenient parser MUST NOT read other letters as digits. The `N` to `0` rule of FR-052 stays. Examples: `D`, `n`, `Q`, `E`, `S` at a digit position stay letters.
- **FR-003**: An OCR text that does not fit the rules MUST give no value, as today. `OIE2DE22`, `(Onm22m49`, `OIEQNES6`, and `OIE2nEISo` MUST give no value.
- **FR-004**: Each OCR text that gives a value today MUST give the same value. `(00700513)` MUST give 00:00:13. The parser `hh:mm:ss`, the common letter fix, the order of the rules, and the parser name list MUST not change.
- **FR-005**: The behavior MUST be the same in all places that use `hh:mm:ss-lenient`: the `ocrOffset` value source, the `ocrText` condition, and `POST /api/ocr/read`.
- **FR-006**: Automated tests MUST cover each text of the table in "Background", each of the five letters at a digit position of the 8-character rule, each of the two FR-052 windows with a letter at a digit position, one test in each of the three places of FR-005, and one contract test of `POST /api/ocr/read` through HTTP.
- **FR-007**: The OpenAPI description of the `parser` field, the parser text of `POST /api/ocr/read` in `docs/architecture.md`, and `CHANGELOG.md` MUST state that the lenient parser reads `O` and `o` as `0`, and `I`, `l`, and `|` as `1`, with the example `OIE22E26` gives 01:22:26. The `CHANGELOG.md` entry is in `### Changed` of `[Unreleased]` (in `### Fixed` only when a parser change was necessary, see Clarifications).
- **FR-009**: The PR description MUST state the analysis finding (the text `OIE22E26` gives 01:22:26 on `master`) and MUST ask the operator for the code points of the raw text, or the parser name of the request, when a read still gives no value with a build of this feature.
- **FR-008**: The OCR engine and the raw OCR text MUST not change. The web UI does not change. The feature has no phone support level to state.

### Key Entities

- **Letter fix**: the common step of both parsers that changes `O` and `o` to `0`, and `I`, `l`, and `|` to `1`, at all positions of the text. It runs before the positional rules.
- **Prepared text**: the OCR text after the white space removal, the letter fix, and the end-character removal.
- **Digit position**: a position of `HH`, `MM`, or `SS` in the form `HH?MM?SS`.
- **Window**: 8 characters in the form `HH?MM?SS` (feature 233).
- **Raw OCR text**: the text that the OCR engine gives. It does not change.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With the lenient parser, `OIE22E26` gives 01:22:26 (1 of 1).
- **SC-002**: With the lenient parser, `OIE2DE22`, `(Onm22m49`, `OIEQNES6`, and `OIE2nEISo` give no value (4 of 4), and `(00700513)` gives 00:00:13.
- **SC-003**: All existing tests of `hh:mm:ss`, `hh:mm:ss-lenient`, `ocrOffset`, `ocrText`, and `POST /api/ocr/read` pass with no change in expected values.
- **SC-004**: The three places (`ocrOffset`, `ocrText`, `POST /api/ocr/read`) give 01:22:26 for `OIE22E26`.
- **SC-005**: An operator who reads the OpenAPI text or `docs/architecture.md` can find the letter-to-digit rule and its example.

## Assumptions

- The raw text of the issue table is the exact ASCII text that the OCR engine gave. If it is not, the analysis finding applies, and the operator must send the code points.
- The common letter fix (since feature 219) is correct and stays.
- FR-049 is the positional rule of feature 220. FR-052 is the 9-character rule and the `N` rule of feature 233.

## Out of scope

- Other letters read as digits (`D`, `n`, `Q`, `E`, `S`, and letters of other scripts).
- A new read area or a new read place for the countdown.
- A change to the fallback of `PNS.TrainTroops` (PNS repository).
- A change to the parse of a read that does not fit the 8-character rule or the 9-character windows.
- A change to the parser `hh:mm:ss` or to the common letter fix.
