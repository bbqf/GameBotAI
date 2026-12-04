# Feature Specification: Read a countdown whose colons OCR reads as 7

**Feature Branch**: `219-ocr-colon-tolerant-countdown`
**Created**: 2026-12-04
**Status**: Implemented (iterated by 220)
**Input**: GitHub issue #442, "FR-048: Read a countdown whose colons OCR reads as 7 (text on a progress-bar fill)". Closes #442.

## Background

A game shows a training countdown in a progress bar. When the bar under the digits is empty, OCR reads the countdown correctly (`02:39:34`). When the green fill is under the white digits, OCR reads the colons as `7` and adds brackets. Examples from the issue:

| OCR read | Countdown on the screen |
|----------|-------------------------|
| `00721720)` | 00:21:20 |
| `(00722700)` | 00:22:27 or 00:22:00 (not clear) |
| `01705705)` | 01:05:05 |
| `00745719)` | 00:45:19 |
| `0130:35`, `01%30:57`, `01311:20` | not known |

Today the `ocrOffset` value source has only the fields `region`, `fallback`, `min`, and `max`. The author cannot change how the text is parsed. Thus each such read books the fallback (1 hour), and the training camps stay idle for up to the remainder of that hour.

The issue gives two possible shapes: a parser option (shape 1) and an OCR pre-processing option (shape 2). This feature selects **shape 1 only**: a new parser name, `hh:mm:ss-lenient`. Shape 2 is out of scope (see "Out of scope").

## Clarifications

### Session 2026-12-04

- Q: Which shape from the issue does the platform select? → A: Shape 1 only, as the parser name `hh:mm:ss-lenient`. Reason: it is a pure text rule, easy to test, and it reads all four acceptance reads. Shape 2 needs image work and a tuned threshold.
- Q: How does the author select the parser on `ocrOffset`? → A: With a new optional field `parser`, the same name and values as on the `ocrText` condition and `POST /api/ocr/read`. Reason: one field name in all three places (FR-010, SC-004).
- Q: What value does `(00722700)` give? → A: 00:22:00. Reason: the colon rule reads characters 3 and 6 as colons; the issue does not give a different correct value.
- Q: Must the colon rule check that minutes and seconds are 59 or less? → A: Yes. Reason: a value above 59 shows that the read is not a countdown; the read stays unread and books the fallback (FR-003 step 5).
- Q: Must the result show which rule (the `hh:mm:ss` rules or the colon rule) gave the value? → A: No. The existing data stays: the raw text, the value, and the fallback reason (for example `parse-failed`). Reason: the raw text already shows the misread; no new field is necessary.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Book the real countdown from a read with misread colons (Priority: P1)

A sequence author has a `reschedule-self` step with an `ocrOffset` that reads a training countdown. The author sets `parser: "hh:mm:ss-lenient"` on the `ocrOffset`. When OCR reads `00721720)`, the step books 00:21:20, not the 1-hour fallback.

**Why this priority**: This is the loss that the issue reports. Each misread books the fallback and the camps stay idle.

**Independent Test**: Run the `ocrOffset` read with a fake OCR result of `00721720)` and the lenient parser. Make sure that the booked offset is 00:21:20. Run it again without the parser field and make sure that the fallback is booked, as today.

**Acceptance Scenarios**:

1. **Given** an `ocrOffset` with `parser: "hh:mm:ss-lenient"`, **When** OCR reads `00721720)`, **Then** the offset is 00:21:20.
2. **Given** the same `ocrOffset`, **When** OCR reads `(00722700)`, `01705705)`, or `00745719)`, **Then** the offset is 00:22:00, 01:05:05, or 00:45:19.
3. **Given** the same `ocrOffset`, **When** OCR reads `02:39:34`, **Then** the offset is 02:39:34 (a good read gives the same result as with `hh:mm:ss`).
4. **Given** the same `ocrOffset`, **When** OCR reads text that does not fit the colon rule (for example `0130:35`, `01%30:57`, `01311:20`, or empty text), **Then** the result is the same as with `hh:mm:ss` today (the value that `hh:mm:ss` gives, or the fallback). The lenient parser makes no new guess.
5. **Given** an `ocrOffset` with no `parser` field, **When** OCR reads `00721720)`, **Then** the fallback is booked, as today.
6. **Given** an `ocrOffset` with the lenient parser, **When** the colon rule gives a value outside `min` and `max`, **Then** the fallback is booked, as for all out-of-bounds values today.

---

### User Story 2 - Use the same parser in an `ocrText` condition (Priority: P2)

A sequence author has an `ocrText` condition that compares a countdown with `expected` or `pattern` (for example `pattern: "^00:[0-2]"`). The author sets `parser: "hh:mm:ss-lenient"`. The condition then compares the value that the lenient parser gives.

**Why this priority**: The same screen is also used in conditions. The issue requires the option in all three places.

**Independent Test**: Evaluate an `ocrText` condition with a fake read `00721720)`, the lenient parser, and `expected: "00:21:20"`. Make sure that the condition is true. With `parser: "hh:mm:ss"`, make sure that the result is the same as today (no parsed value).

**Acceptance Scenarios**:

1. **Given** an `ocrText` condition with `parser: "hh:mm:ss-lenient"`, **When** OCR reads `00721720)`, **Then** the compare uses 00:21:20.
2. **Given** an `ocrText` condition with `parser: "hh:mm:ss"`, **When** OCR reads `00721720)`, **Then** the result is the same as today.
3. **Given** a sequence with an `ocrText` condition that has `parser: "hh:mm:ss-lenient"`, **When** the author saves it, **Then** the save is accepted. **When** the parser name is not known, **Then** the save is refused with the same error as today for an unknown parser.

---

### User Story 3 - Test the lenient parser on a stored capture (Priority: P2)

The author calls `POST /api/ocr/read` with a stored capture, the countdown region, and `parser: "hh:mm:ss-lenient"`. The answer shows the raw text and the parsed value. Thus the author can see whether the lenient parser reads the countdown before they change the sequence.

**Why this priority**: The author needs this to select the parser with confidence.

**Independent Test**: Call `POST /api/ocr/read` with a fake OCR result of `01705705)` and the lenient parser. Make sure that `parsed.value` is `01:05:05`.

**Acceptance Scenarios**:

1. **Given** a request with `parser: "hh:mm:ss-lenient"`, **When** OCR reads `01705705)`, **Then** the answer has `text` `01705705)`, `parser` `hh:mm:ss-lenient`, and `parsed.value` `01:05:05` with `parsed.totalSeconds` 3905.
2. **Given** a request with the lenient parser, **When** the read does not fit any rule, **Then** the answer has no `parsed` value and has a `parseFailureReason`, as for `hh:mm:ss` today.
3. **Given** a request with no parser or with `hh:mm:ss`, **Then** the answer is the same as today.

---

### Edge Cases

- `(00722700)`: the issue does not say if the screen showed 00:22:27 or 00:22:00. The colon rule gives **00:22:00**. This spec accepts 00:22:00 as the correct result of the rule.
- A read with brackets on the two sides, or on one side only, or with no brackets: the rule removes not more than one opening bracket at the start and one closing bracket at the end.
- A read with two brackets at the start (for example `((00721720)`): only one is removed. The remaining text has 9 characters, so the colon rule does not apply.
- A read with 8 characters where the 3rd or 6th character is a digit other than `7` (for example `00121720`): the colon rule does not apply. The read stays unread.
- A read where the colon rule gives minutes or seconds above 59 (for example `00799700`): the read stays unread.
- A read that `hh:mm:ss` can parse (it has a real colon): the lenient parser gives the same value as `hh:mm:ss`. The colon rule is used only when `hh:mm:ss` cannot parse the read.
- A read with white space at the start or at the end: the white space is removed before the colon rule.
- A read that has the OCR letter confusions that `hh:mm:ss` already corrects (`O`, `o` to `0`; `l`, `I`, `|` to `1`): the same corrections apply before the colon rule.
- An `ocrOffset` saved before this feature (no `parser` field): it loads and runs as today.
- An `ocrOffset` with an unknown parser name: the save is refused with a clear error. The step is not saved.
- A stored sequence with an unknown `ocrOffset.parser` (for example a file that a person changed, or an import): the payload parse fails in the same way as for any other invalid `ocrOffset` field today. The feature adds no new run-time path.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST have a second parser name, `hh:mm:ss-lenient`, in the parser registry. Names are compared without case, as today.
- **FR-002**: The `hh:mm:ss-lenient` parser MUST first apply the `hh:mm:ss` rules. If they give a value, the lenient parser MUST give the same value.
- **FR-003**: If the `hh:mm:ss` rules give no value, the lenient parser MUST apply the colon rule:
  1. Remove white space at the start and at the end.
  2. Apply the same letter-to-digit corrections as `hh:mm:ss`.
  3. Remove one opening bracket (`(`, `[`, or `{`) at the start, if there is one. Remove one closing bracket (`)`, `]`, or `}`) at the end, if there is one.
  4. The remaining text MUST have exactly 8 characters. Characters 1, 2, 4, 5, 7, and 8 MUST be digits `0` to `9`. Characters 3 and 6 MUST each be `7` or a character that is not a digit.
  5. Read characters 1-2 as hours, 4-5 as minutes, and 7-8 as seconds. Minutes and seconds MUST each be 59 or less.
  If one of these conditions is not true, the read MUST stay unread (the parser gives no value).
- **FR-004**: The `ocrOffset` value source MUST accept an optional field `parser`. The permitted values are `hh:mm:ss` and `hh:mm:ss-lenient` (no case). When the field is not there, the behaviour MUST be the same as `hh:mm:ss` (the behaviour of today).
- **FR-005**: The `ocrOffset` value source MUST refuse an unknown `parser` value when the sequence is saved, with an error that names the field and the permitted values.
- **FR-006**: The `ocrOffset` value source MUST keep its `fallback`, `min`, and `max` rules for the lenient parser: no value, or a value outside `min` and `max`, books the fallback.
- **FR-007**: The `ocrText` condition MUST accept `parser: "hh:mm:ss-lenient"` and compare the value that it gives, in the same way as for `hh:mm:ss`.
- **FR-008**: `POST /api/ocr/read` MUST accept `parser: "hh:mm:ss-lenient"` and return `parser`, `parsed`, and `parseFailureReason` in the same way as for `hh:mm:ss`.
- **FR-009**: When the `parser` field is not there or is `hh:mm:ss`, the behaviour of `ocrOffset`, the `ocrText` condition, and `POST /api/ocr/read` MUST not change.
- **FR-010**: The OpenAPI contract MUST show the `parser` field and its permitted values, with the same description of `hh:mm:ss-lenient`, for `ocrOffset`, the `ocrText` condition, and `POST /api/ocr/read`.
- **FR-011**: A saved `ocrOffset` with `parser` MUST keep the field when the sequence is saved again and loaded again.
- **FR-012**: The user documentation for `ocrOffset`, the `ocrText` condition, and `POST /api/ocr/read` MUST describe the lenient parser, its rule, and an example. The `CHANGELOG.md` MUST have an entry.
- **FR-013**: The web UI does not change. The feature has no phone support level to state.

### Key Entities

- **Parser name**: a text value that selects how the OCR text becomes a duration. Values: `hh:mm:ss` (the default) and `hh:mm:ss-lenient`.
- **`ocrOffset` value source**: the screen region, `fallback`, `min`, `max`, and now an optional `parser`.
- **`ocrText` condition**: the screen region, `expected` or `pattern`, the optional `parser`, and `negate`.
- **OCR read request**: the capture or device, the region, and the optional `parser`.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With the lenient parser, all 4 issue reads `00721720)`, `(00722700)`, `01705705)`, and `00745719)` give 00:21:20, 00:22:00, 01:05:05, and 00:45:19 (4 of 4).
- **SC-002**: With the lenient parser, all reads that do not fit the colon rule (`0130:35`, `01%30:57`, `01311:20`, 8-character reads with a digit other than `7` at character 3 or 6, empty text) give the same result as `hh:mm:ss` today (0 new guesses).
- **SC-003**: With no parser field or `hh:mm:ss`, all existing tests of `ocrOffset`, `ocrText`, and `POST /api/ocr/read` pass with no change.
- **SC-004**: The author can select the lenient parser in all 3 places with the same field name and value.
- **SC-005**: For the account in the issue, a countdown that OCR reads with misread colons books the real time, not the 1-hour fallback.

## Assumptions

- Shape 1 (a parser option) is enough for the reads in the issue. Shape 2 (pre-processing) is not necessary for the four acceptance reads.
- The parser is selected with the field name `parser` in all three places, because the `ocrText` condition and `POST /api/ocr/read` already use `parser`. A boolean such as `colonTolerant` is not used.
- The colon rule accepts `7` or any non-digit at characters 3 and 6, as the issue states. A read with one real colon (for example `00:21720`) is parsed by the `hh:mm:ss` rules first and gives the value of today. The colon rule does not apply to it (FR-002).
- Hours are two digits (00 to 99) in the colon rule. Reads with three hour digits are not in the issue.

## Out of scope

- Shape 2: OCR pre-processing (binarize, invert, threshold).
- A change to the default `hh:mm:ss` parsing.
- A guess for reads that do not fit the rule (for example `01311:20`).
- A change to the `fallback`, `min`, or `max` rules of `ocrOffset`.
- A change to the OCR engine.
- A change to the web UI.
