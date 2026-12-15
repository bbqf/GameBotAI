# Feature Specification: Remove all white space from the OCR text in hh:mm:ss-lenient

**Feature Branch**: `227-fix-lenient-ocr-whitespace`
**Created**: 2026-12-07
**Status**: Implemented (iterated by 233)
**Input**: GitHub issue #454, "FR-051: hh:mm:ss-lenient: remove every space from the OCR text before the other rules". Closes #454. Follow-up to FR-048 (feature 219-ocr-colon-tolerant-countdown, #442), FR-049 (feature 220-ocr-positional-countdown, #444), and FR-050 (feature 221-ocr-hhmm-lenient-countdown, #447).

## Background

The parse format `hh:mm:ss-lenient` removes white space only at the two ends of the OCR text. When OCR puts a space in the text (for example after a separator), the lenient rules do not fit and the parser gives a wrong value or no value.

The countdown on the screen has no space. The space comes from the OCR.

Measured in production, service 1.12.59:

| OCR read | Value with no space | `hh:mm:ss-lenient` today | Effect today |
|----------|---------------------|--------------------------|--------------|
| `701: 24:27` (Fighter, 2026-12-06 06:31 UTC) | 01:24:27 | 701:24:27, out of bounds | The booking used the 1 h fallback. |
| `701: 24:48` (Shooter, same run) | 01:24:48 | 701:24:48, out of bounds | The booking used the 1 h fallback. |
| `701:30:19` (Rider, same run, no space) | 01:30:19 | 01:30:19 | Correct. |
| `2158: 20` (2026-12-04/05) | 21:58:20 | 35:58:20 before FR-050, no value after FR-050 | Fallback. |
| `03200: 27` (2026-12-04/05) | 03:00:27 | 53 h before FR-050, no value after FR-050 | Fallback. |

Run reference: `PNS.TrainTroops`, execution `a16a94e13df84ffd94f8af01e3ed7a51`. Evidence in the authoring repository: `evidence/run-review/20261206-0845-analysis.md` (R6).

## Clarifications

### Session 2026-12-07

- Q: FR-050 kept `2158: 20` unread on purpose. Does this feature now read it as 21:58:20, the value of `2158:20`? → A: Yes. Reason: acceptance criterion 3 of the issue says that a text with white space gives the same result as the text with no white space. The booking bounds still catch a value that is too long.
- Q: Which characters are white space? → A: All Unicode white space characters (space, tab, line break, non-breaking space, and the others). Reason: the issue says "all whitespace". OCR can give each of these characters.
- Q: Is there an exception for a day part after a letter (for example `in 1d 02:00:00`, which loses its day part after removal)? → A: No. Reason: the issue says that the rules of FR-048, FR-049, and FR-050 do not change, and that the result is the same as for the text with no white space. The OCR region holds only the countdown, so this read is not expected.
- Q: Do the trace, the booking message, and the `POST /api/ocr/read` answer show the text with no white space? → A: No. They show the raw OCR text, as today. Reason: the issue says that the OCR text that the engine returns does not change. Only the parsed value changes.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Read a countdown when OCR adds a space (Priority: P1)

A sequence author has a `reschedule-self` step with an `ocrOffset` that uses `parser: "hh:mm:ss-lenient"`. When OCR reads `701: 24:27`, the step books 01:24:27, as it does for `701:24:27` and `701:30:19`.

**Why this priority**: In production, two of three troop trainings in one run used the 1 h fallback. The real countdown was about 01:24, so the booking was about 24 minutes too early.

**Independent Test**: Run the lenient parser on `701: 24:27` and `701: 24:48`. Make sure that the values are 01:24:27 and 01:24:48.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `701: 24:27`, **Then** the value is 01:24:27.
2. **Given** the lenient parser, **When** OCR reads `701: 24:48`, **Then** the value is 01:24:48.
3. **Given** the lenient parser, **When** OCR reads `03200: 27`, **Then** the value is 03:00:27 (the same value as `03200:27`).
4. **Given** the lenient parser, **When** OCR reads `2158: 20`, **Then** the value is 21:58:20 (the same value as `2158:20`).
5. **Given** an `ocrOffset` with the lenient parser and `min`/`max` bounds, **When** the value is inside the bounds, **Then** the step books that value. **When** the value is outside the bounds, **Then** the fallback is booked, as today.

---

### User Story 2 - The same result with or without white space (Priority: P1)

For each OCR text, the lenient parser gives the same result as for the same text with all white space removed.

**Why this priority**: The countdown on the screen has no space. A space from OCR must not change the result.

**Independent Test**: Run the lenient parser on a set of texts with white space (spaces, tabs, line breaks, at the start, in the middle, and at the end). Compare each result with the result for the same text with no white space. Make sure that the results are the same.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads a text with white space at any position, **Then** the result (a value or no value) is the same as for the text with all white space removed.
2. **Given** the lenient parser, **When** OCR reads `01 : 47 : 53` or `0 1:47:53`, **Then** the value is 01:47:53.

---

### User Story 3 - Keep the other results (Priority: P1)

Texts with no white space give the same results as before. The parser `hh:mm:ss` does not change.

**Why this priority**: Sequences in production use both parsers now. A change in a correct value would break them.

**Independent Test**: Run all existing tests of `hh:mm:ss` and `hh:mm:ss-lenient`. Make sure that they pass with no change in expected values.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads a text with no white space (for example `701:30:19`, `0156:11`, `01206722)`, `mmO300:26`), **Then** the value is the same as today.
2. **Given** the parser `hh:mm:ss`, **When** OCR reads `701: 24:27`, **Then** the value is the same as today.

---

### User Story 4 - The same behaviour in conditions and in the test endpoint (Priority: P2)

The author uses an `ocrText` condition with `hh:mm:ss-lenient`, or calls `POST /api/ocr/read` with `parser: "hh:mm:ss-lenient"`. The white space removal applies in the same way as in `ocrOffset`.

**Why this priority**: The author tests the parser with the endpoint before they trust it in a sequence. The issue names all three places.

**Independent Test**: Call `POST /api/ocr/read` with a fake OCR result of `701: 24:27` and the lenient parser. Make sure that `parsed.value` is `01:24:27`. Evaluate an `ocrText` condition with a fake read `701: 24:27`, the lenient parser, and `expected: "01:24:27"`. Make sure that the condition is true.

**Acceptance Scenarios**:

1. **Given** a request to `POST /api/ocr/read` with the lenient parser, **When** OCR reads `701: 24:27`, **Then** `parsed.value` is `01:24:27` and the raw OCR text in the answer is `701: 24:27` (no change).
2. **Given** an `ocrText` condition with the lenient parser, **When** OCR reads `701: 24:27`, **Then** the compare uses 01:24:27.
3. **Given** an `ocrOffset` with the lenient parser, **When** OCR reads `701: 24:48`, **Then** the offset is 01:24:48.

---

### Edge Cases

- Empty text or white space only: no value, as today.
- White space at the ends only (for example ` 01:47:53 `): the value is the same as today, because the parser already removes it.
- White space of each kind (space, tab, line break, non-breaking space): the parser removes all characters that are white space.
- `03200: 27` gives `03200:27` (8 characters). The FR-049 positional rule reads it as 03:00:27. Today there is no value. This is a change on purpose.
- `2158: 20` gives `2158:20`. The FR-050 hours and minutes rule reads it as 21:58:20. FR-050 kept this text unread because the issue #447 did not settle the value. Issue #454 settles it: the result is the same as for the text with no white space. If 21:58:20 is outside the booking bounds, the booking uses the fallback, as today.
- A day part with white space (for example `1d 02:00:00`) gives `1d02:00:00`. The `hh:mm:ss` rules read 1 day and 2 hours, as today.
- A letter directly before a day part after removal (for example `in 1d 02:00:00` gives `in1d02:00:00`): the `hh:mm:ss` rules do not read a day part after a letter. The value is 02:00:00. Today it is 1 day 02:00:00. This follows the issue rule (the same result as the text with no white space). The OCR region holds only the countdown, so a read with a word before the day part is not expected.
- Digits that come together after removal (for example `3 01:47:53` gives `301:47:53`): the FR-049 stray-digit rule reads 01:47:53, the same value as today.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST change only the parse format `hh:mm:ss-lenient`. The parser name list stays `hh:mm:ss` and `hh:mm:ss-lenient`. No new parser name is added.
- **FR-002 (remove white space)**: As its first step, the lenient parser MUST remove all white space characters from the OCR text, at all positions. A white space character is each Unicode white space character (space, tab, line break, non-breaking space, and the others).
- **FR-003**: After FR-002, the lenient parser MUST apply the rules of FR-048, FR-049, and FR-050 (features 219, 220, and 221) to the text with no white space, with no other change. This includes the step where the lenient parser uses the `hh:mm:ss` rules: it MUST use the text with no white space.
- **FR-004**: For each OCR text, the lenient parser MUST give the same result (the same value, or no value) as for the same text with all white space removed.
- **FR-005**: Each OCR text that has no white space MUST give the same result as today.
- **FR-006**: The parser `hh:mm:ss` and the behaviour with no `parser` field MUST not change.
- **FR-007**: The change MUST apply in all places where the lenient parser is available: the `ocrOffset` value source, the `ocrText` condition, and `POST /api/ocr/read`. The `fallback`, `min`, and `max` rules of `ocrOffset` stay the same.
- **FR-008**: The OCR engine and the raw OCR text MUST not change. The raw OCR text that `POST /api/ocr/read`, the trace, and the booking message show keeps its white space.
- **FR-009**: The OpenAPI description of `hh:mm:ss-lenient`, the parser text in `docs/architecture.md`, and `CHANGELOG.md` MUST describe the white space removal with an example.
- **FR-010**: The web UI does not change. The feature has no phone support level to state.

### Key Entities

- **Parser name**: `hh:mm:ss` (default, no change) or `hh:mm:ss-lenient` (extended by this feature).
- **Compact text**: the OCR text with all white space characters removed (FR-002). The lenient rules use only this text.
- **Raw OCR text**: the text that the OCR engine gives. It does not change.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With the lenient parser, `701: 24:27` and `701: 24:48` give 01:24:27 and 01:24:48 (2 of 2).
- **SC-002**: With the lenient parser, 100% of the test texts with white space give the same result as the same texts with no white space.
- **SC-003**: All existing tests of `hh:mm:ss`, `hh:mm:ss-lenient`, `ocrOffset`, `ocrText`, and `POST /api/ocr/read` pass with no change in expected values, except test cases with white space inside the text that this feature changes on purpose (for example `2158: 20` and `03200: 27`).
- **SC-004**: In the 4 production reads with a space of the issue, the number of reads that give no value or a value out of bounds because of the space goes from 4 to 0, when the value with no space is inside the bounds.

## Assumptions

- The countdown on the screen has no white space. All white space in the OCR text comes from OCR.
- The OCR region holds only the countdown. Thus a word before a day part is not expected.
- FR-048, FR-049, and FR-050 are the rules of features 219, 220, and 221 in this repository.

## Out of scope

- A change to the parser `hh:mm:ss`.
- A change to the rules of FR-048, FR-049, and FR-050, other than the new first step.
- A change to the OCR engine, to OCR region selection, or to image preprocessing.
- A change to the booking bounds or to the 1 h booking fallback.
- A new parser name.
- A change to the web UI.
