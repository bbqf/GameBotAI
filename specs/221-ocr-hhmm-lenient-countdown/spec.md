# Feature Specification: Read 3 or 4 digits before the last colon as hours and minutes

**Feature Branch**: `221-ocr-hhmm-lenient-countdown`
**Created**: 2026-12-05
**Status**: Implemented (iterated by 227)
**Input**: GitHub issue #447, "hh:mm:ss-lenient: read 3 or 4 digits before the last colon as hours and minutes". Closes #447. Follow-up to #444 (feature 220-ocr-positional-countdown, PR #445) and #442 (feature 219-ocr-colon-tolerant-countdown, PR #443).

## Background

The countdown is white text on a gold or green progress bar. OCR drops or merges a colon. Thus the hours and the minutes come together as 3 or 4 digits (for example `0156:11` for 01:56:11).

Today, `hh:mm:ss-lenient` sends such text to the `hh:mm:ss` rules. These rules read the 3 or 4 digits as minutes. The value is too long. When the value is inside the booking bounds, the booking uses it.

Measured in production (2026-12-04 22:28 to 2026-12-05 07:27 UTC, four accounts, platform 1.12.56):

| OCR read | Probable value | `hh:mm:ss-lenient` today | Effect today |
|----------|----------------|--------------------------|--------------|
| `mmO300:26` | 03:00:26 | 05:00:26 (300 minutes) | A production booked 2 hours late. |
| `0156:11` | 01:56:11 | 02:36:11 (156 minutes) | A training booked 40 minutes late. |
| `03200: 27` | 03:00:27 | 53:20:27 (3200 minutes) | Out of the booking bounds, so the 1 h fallback. |
| `2158: 20` | 02:58:20 (probably) | 35:58:20 (2158 minutes) | Out of the booking bounds, so the 1 h fallback. |

The issue gives a proposed shape and says that the platform decides the final shape.

## Clarifications

### Session 2026-12-05

- Q: Does the minute limit (rule 3 of the issue) apply to every value that the `hh:mm:ss` rules give inside the lenient parser, also a 1- or 2-digit minute field (`75:00`) and the three-part value of the feature 220 no-fragment rule (`00:75:00`)? → A: Yes. Each value that the lenient parser gives from the `hh:mm:ss` rules is checked, at the two places where it uses them. Reason: the issue says "never give a value with a minute field above 59", with no exception. The game shows minutes from 00 to 59.
- Q: Does the removal of the characters before the first digit (rule 1 of the issue) apply to all rules, or only to the new hours and minutes rule? → A: Only to the new rule. Reason: the rules of features 219 and 220 then keep their results with no change (for example `x01:47:53`, `((00721720)`).
- Q: Which characters can be the separator of the new rule? → A: One character that is not a digit, not a letter, and not white space. Reason: the issue says "a colon (or any one separator)". A digit separator makes the form ambiguous with the positional and stray-digit rules. A letter can be a day marker (`d`). White space is excluded by the next answer.
- Q: Does the new rule accept white space around the separator, so that `2158: 20` gives a value? → A: No. Reason: the issue does not settle the value of `2158: 20` (21:58:20 by a literal `H?HMM:SS` read, or 02:58:20 as the issue thinks). The text stays unread and the booking uses the fallback. The booked offset is the same as today; only the fallback reason changes (`parse-failed`, not `out-of-bounds`).
- Q: With 4 digits before the separator, are the hours always the first 2 digits? → A: Yes, `HHMM`. Thus `2158:20` gives 21:58:20. Reason: this is the literal `H?HMM:SS` form of the issue. A countdown up to 99 hours is valid in the other rules too.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Book the real countdown when the hours and minutes come together (Priority: P1)

A sequence author has a `reschedule-self` step with an `ocrOffset` that uses `parser: "hh:mm:ss-lenient"`. When OCR reads `mmO300:26`, `0156:11`, `0300:26`, or `300:26`, the step books the real countdown, not a value that is too long.

**Why this priority**: A value that is too long and inside the bounds books the step late. In production this lost about 2 hours of production and 40 minutes of training.

**Independent Test**: Run the lenient parser on each read of the acceptance table and make sure that the value is the probable value.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `mmO300:26`, **Then** the value is 03:00:26.
2. **Given** the lenient parser, **When** OCR reads `0156:11`, **Then** the value is 01:56:11.
3. **Given** the lenient parser, **When** OCR reads `300:26`, **Then** the value is 03:00:26.
4. **Given** the lenient parser, **When** OCR reads `0300:26`, **Then** the value is 03:00:26.
5. **Given** an `ocrOffset` with the lenient parser and `min`/`max` bounds, **When** the new rule gives a value inside the bounds, **Then** the step books that value. **When** the value is outside the bounds, **Then** the fallback is booked, as today.

---

### User Story 2 - Never give a value with a minute field above 59 (Priority: P1)

The lenient parser never gives a value from a read whose minute field is above 59. A read that fits no rule stays unread, and the booking uses its fallback.

**Why this priority**: A minute field above 59 is not a real countdown. A value from it can be too long and still inside the bounds. No value is better than a wrong value.

**Independent Test**: Run the lenient parser on `03200: 27`, `2158: 20`, `0156:75`, `75:00`, and `00:75:00`. Make sure that there is no value.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `03200: 27` (5 digits before the colon), **Then** there is no value.
2. **Given** the lenient parser, **When** OCR reads `2158: 20` (a white space after the colon), **Then** there is no value.
3. **Given** the lenient parser, **When** OCR reads 3 or 4 digits, one separator, and 2 digits, but the minutes or the seconds are above 59 (for example `0175:11` or `0156:75`), **Then** there is no value.
4. **Given** the lenient parser, **When** the `hh:mm:ss` rules find a value whose minute field is above 59 (for example `75:00`, `00:75:00`, or `1d 130:35`), **Then** there is no value.

---

### User Story 3 - Keep the `hh:mm:ss` parser and the other lenient values (Priority: P1)

The parser `hh:mm:ss` keeps its plain `MMM:SS` reading. Reads that the lenient parser reads today with a minute field of 59 or less give the same value after this change.

**Why this priority**: Sequences in production use both parsers now. A change in a correct value would break them.

**Independent Test**: Run all existing tests of `hh:mm:ss` with no change. Run the existing lenient parser tests. Make sure that each value is the same, except the reads that this feature changes on purpose (see FR-008).

**Acceptance Scenarios**:

1. **Given** the parser `hh:mm:ss`, **When** OCR reads `0156:11`, **Then** the value is 02:36:11, as today.
2. **Given** the lenient parser, **When** OCR reads a read of features 219 and 220 (for example `00705748)`, `01206722)`, `901:47:53`, `01=06:22`), **Then** the value is the same as today.
3. **Given** the lenient parser, **When** OCR reads a correct countdown (for example `02:39:34`, `05:30`, `1d 02:00:00`, `x01:47:53`), **Then** the value is the same as with `hh:mm:ss`.

---

### User Story 4 - See the new behaviour in the test endpoint and in conditions (Priority: P2)

The author calls `POST /api/ocr/read` with a stored capture and `parser: "hh:mm:ss-lenient"`, or uses an `ocrText` condition with that parser. The new rules apply in the same way as in `ocrOffset`.

**Why this priority**: The author tests the parser with the endpoint before they trust it in a sequence. The issue scope names all three places.

**Independent Test**: Call `POST /api/ocr/read` with a fake OCR result of `0156:11` and the lenient parser. Make sure that `parsed.value` is `01:56:11`. Evaluate an `ocrText` condition with a fake read `mmO300:26`, the lenient parser, and `expected: "03:00:26"`. Make sure that the condition is true.

**Acceptance Scenarios**:

1. **Given** a request with the lenient parser, **When** OCR reads `0156:11`, **Then** the answer has `parsed.value` `01:56:11` and `parsed.totalSeconds` 6971.
2. **Given** an `ocrText` condition with the lenient parser, **When** OCR reads `mmO300:26`, **Then** the compare uses 03:00:26.
3. **Given** an `ocrOffset` with the lenient parser, **When** OCR reads `0156:11`, **Then** the offset is 01:56:11.

---

### Edge Cases

- `03200: 27` (5 digits before the colon): no rule fits. The `hh:mm:ss` rules find 3200 minutes, which is above 59, so there is no value (FR-006). Today the value is 53:20:27, which is out of the booking bounds, so the booking effect is the same (the fallback). Only the fallback reason in the booking message changes: `parse-failed`, not `out-of-bounds`.
- `2158: 20` (4 digits, a colon, and a white space): the separator of the new rule is one character, so the rule does not fit. The `hh:mm:ss` rules find 2158 minutes, so there is no value (FR-006). The issue says that the probable value is 02:58:20, but a literal `H?HMM:SS` read of `2158:20` gives 21:58:20. The issue does not settle this. This feature does not read this text. See Out of scope.
- `2158:20` (4 digits with no white space): the new rule reads 21:58:20. The 4 digits are always `HHMM`.
- `0130:35`: the new rule reads 01:30:35. Today the value is 02:10:35 (130 minutes). This is a change on purpose (FR-008).
- `05:30` (2 digits before the colon): the new rule does not apply. The `hh:mm:ss` rules give 00:05:30, as today.
- `00:75:00` (a real three-part value with minutes above 59): today the value is 01:15:00. Now there is no value (FR-006). This is a change on purpose (FR-008).
- `901:47:75` (seconds above 59 in a `hh:mm:ss` read): the minute field is 47, so FR-006 does not apply. The value stays as today.
- Letters and marks before the first digit (for example `mmO300:26`, `(0156:11`, `d 130:35`): the new rule removes them before it tries the form. A letter that the letter-to-digit corrections change into a digit (`O`, `o`, `l`, `I`, `|`) is a digit, not a letter.
- Characters after the last 2 digits (for example `0156:11 x`): the new rule does not fit. The `hh:mm:ss` rules find 156 minutes, so there is no value (FR-006).
- A separator that is a digit or a letter (for example `0156711`, `0156a11`): the new rule does not fit. The `hh:mm:ss` rules find no colon, so there is no value, as today.
- A day part before the digits (for example `1d 130:35`): the text starts with a digit, so the new rule does not fit. The `hh:mm:ss` rules find 1 day and 130 minutes, so there is no value (FR-006). Today the value is 1 day 02:10:35.
- 8-character reads in the positional form of feature 220: the positional rule runs first, as today. The new rule does not change them.
- OCR letter confusions (`O`, `o` to `0`; `l`, `I`, `|` to `1`): the corrections apply before all rules.
- Empty text or white space only: no value, as today.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST change only the parser `hh:mm:ss-lenient`. The parser name list stays `hh:mm:ss` and `hh:mm:ss-lenient`. No new parser name is added.
- **FR-002**: The rules of features 219 and 220 (text preparation, positional rule, no fragment value, stray-digit rule) MUST run first and stay the same, with one exception: the minute limit of FR-006 also applies to the three-part value that the no-fragment rule of feature 220 takes from the `hh:mm:ss` rules. The new rules of FR-003 and FR-004 apply only when the rules of features 219 and 220 give no value and do not stop the read (that is, at the step where the parser uses the `hh:mm:ss` rules today).
- **FR-003 (remove the start)**: Before it tries the form of FR-004, the parser MUST remove all characters before the first digit `0` to `9` of the prepared text (the prepared text of feature 220, after the letter-to-digit corrections). Example: `mmO300:26` gives `mm0300:26` after the corrections, and then `0300:26`.
- **FR-004 (hours and minutes rule)**: If the text of FR-003 is exactly 3 or 4 digits, one separator, and 2 digits, the parser MUST read it as `H?HMM:SS`: the last 2 digits before the separator are the minutes, the 1 or 2 digits before them are the hours, and the 2 digits after the separator are the seconds. The separator is one character that is not a digit, not a letter, and not white space (for example `:`, `.`, `;`, `=`). If the minutes and the seconds are each 59 or less, the parser MUST give this value. If not, this rule gives no value.
- **FR-005**: If FR-004 does not give a value, the parser MUST apply the `hh:mm:ss` rules on the original text, as today, with the limit of FR-006.
- **FR-006 (minute limit)**: The lenient parser MUST never give a value from a read whose minute field is above 59. The minute field is the first number of a two-part read (`m:s`) or the middle number of a three-part read (`h:m:s`). When the `hh:mm:ss` rules give a value with a minute field above 59, the lenient parser MUST give no value. This applies at each place where the lenient parser uses the `hh:mm:ss` rules (FR-002 and FR-005). The seconds field keeps the behaviour of today in the `hh:mm:ss` rules.
- **FR-007**: The new rules MUST apply in all places where the lenient parser is available: the `ocrOffset` value source, the `ocrText` condition, and `POST /api/ocr/read`. The `fallback`, `min`, and `max` rules of `ocrOffset` stay the same.
- **FR-008**: Each read that the lenient parser reads today MUST give the same value, except these changes on purpose: (a) a read that fits FR-004 (for example `0130:35`, today 02:10:35, now 01:30:35), and (b) a read whose minute field is above 59 (for example `00:75:00` or `0156:11 x`), which now gives no value. For such a read, `ocrOffset` books the fallback with the reason `parse-failed`, not `out-of-bounds` or a value as today.
- **FR-009**: The parser `hh:mm:ss` and the behaviour with no `parser` field MUST not change. The plain `MMM:SS` reading stays in `hh:mm:ss`.
- **FR-010**: The OpenAPI description of `hh:mm:ss-lenient`, the parser text in `docs/architecture.md`, and `CHANGELOG.md` MUST describe the new rules with examples.
- **FR-011**: The web UI does not change. The feature has no phone support level to state.

### Key Entities

- **Parser name**: `hh:mm:ss` (default, no change) or `hh:mm:ss-lenient` (extended by this feature).
- **Prepared text**: the OCR text after white space removal at the ends, letter-to-digit corrections, and removal of one non-letter, non-digit character at each end (feature 220).
- **Start-removed text**: the prepared text from its first digit to the end (FR-003).
- **Hours and minutes form**: a start-removed text of 3 or 4 digits, one separator, and 2 digits.
- **Minute field**: the minutes number in the read text, before any conversion to hours.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With the lenient parser, all 4 reads `mmO300:26`, `0156:11`, `300:26`, and `0300:26` give their probable value (4 of 4).
- **SC-002**: With the lenient parser, 0 reads give a value with a minute field above 59. `03200: 27` and `2158: 20` give no value.
- **SC-003**: With `hh:mm:ss` or no parser field, all existing tests of the parser, `ocrOffset`, `ocrText`, and `POST /api/ocr/read` pass with no change.
- **SC-004**: All existing lenient parser tests pass with no change in expected values, except the test cases that FR-008 changes on purpose (`0130:35` and `00:75:00`).
- **SC-005**: In the 4 production reads of the issue, the number of reads that give a value that is too long and inside the booking bounds goes from 2 to 0.

## Assumptions

- The countdown has 1 or 2 hour digits. When 3 or 4 digits come before the last colon, the last 2 digits are the minutes.
- The OCR region holds only the countdown. Thus letters and marks before the first digit are noise, not data.
- The minute limit (FR-006) uses the literal issue rule: "never give a value with a minute field above 59". It also applies to the reads that the `hh:mm:ss` rules give, for example `75:00`. The game shows minutes from 00 to 59, so such a read is not a real countdown.
- The seconds field above 59 in an `hh:mm:ss` read is not in the issue. It keeps the behaviour of today.

## Out of scope

- A read of 5 or more digits before the last colon (for example `03200: 27`). Such text stays unread (FR-006).
- A read with white space around the separator in the new rule (for example `2158: 20`). The issue does not settle its value (21:58:20 or 02:58:20). Such text stays unread (FR-006).
- A change to the parser `hh:mm:ss`.
- A change to the booking bounds or to the 1 h booking fallback.
- A change to OCR region selection or image preprocessing.
- A new parser name.
- A change to the web UI.
