# Feature Specification: Read more damaged countdown forms by position

**Feature Branch**: `220-ocr-positional-countdown`
**Created**: 2026-12-04
**Status**: Implemented (iterated by 221)
**Input**: GitHub issue #444, "Extend the OCR countdown parser `hh:mm:ss-lenient` so that it reads three more forms of a garbled countdown and does not return a wrong value from a fragment". Closes #444. Follow-up to #442 (feature 219-ocr-colon-tolerant-countdown, PR #443).

## Background

Feature 219 added the parser name `hh:mm:ss-lenient`. It reads a training countdown on a green progress-bar fill when OCR reads the colons as `7` (for example `00705748)` gives 00:05:48). The OCR region holds only the countdown.

Production runs and a live check on 2026-12-04 (region 100 x 24 px) show more reads that the lenient parser does not read today:

| OCR read | Probable value | `hh:mm:ss-lenient` today | Form |
|----------|----------------|--------------------------|------|
| `00705748)` | 00:05:48 | 00:05:48 | (works) |
| `00708228)` | 00:08:28 | no value | colon read as the digit `2` |
| `00705228)` | 00:05:28 | no value | colon read as the digit `2` |
| `01206722)` | 01:06:22 | no value | colon read as the digit `2` |
| `00706709!` | 00:06:09 | no value | `!` at the end, not a bracket |
| `01704735"` | 01:04:35 | no value | `"` at the end, not a bracket |
| `01704750!` | 01:04:50 | no value | `!` at the end, not a bracket |
| `901:47:53` | 01:47:53 | 901:47:53 (the `max` bound then books the fallback) | one additional digit at the start |
| `01=06:22` | 01:06:22 | **00:06:22 (wrong value)** | first colon read as `=` |

The last row is the most dangerous: the `hh:mm:ss` rules find the fragment `06:22`, read it as minutes and seconds, and drop `01=`. A booking from this value is one hour too early.

A narrower region was checked and does not help (it reads the first colon as `2` in every sample).

## Clarifications

### Session 2026-12-04

- Q: Does the platform extend `hh:mm:ss-lenient` or add a second parser name (for example `hh:mm:ss-positional`)? → A: Extend `hh:mm:ss-lenient`. Reason: the reads come from the same countdown that the lenient parser is for. Authors already use this name, so they get the fix with no sequence change. A second name would let authors keep the wrong-value behaviour of rule 4 by mistake.
- Q: Does the stray-digit rule (rule 3) apply when any character is before the last 8 characters? → A: No. It applies only when the character directly before the last 8 characters is a digit, so that the `hh:mm:ss` rules would read 3 or more hour digits. Reason: a read such as `1d 01:47:53` (a day part) or `x01:47:53` gives a correct value today, and the rule must not change it.
- Q: What happens when the 8 characters have the positional form but minutes or seconds are above 59 (for example `01=06:75`)? → A: The positional read gives no value. Then the `hh:mm:ss` rules apply only if they find a three-part value (`h:m:s`). A two-part fragment (`m:s`) gives no value. Reason: rule 4 of the issue ("give no value rather than the fragment value"), and a three-part value is the same value as today.
- Q: Which end characters does rule 1 remove? → A: After the white space at the two ends is removed and the letter-to-digit corrections are applied, one character at the start and one character at the end are removed if each is not a letter and not a digit. Brackets, quotes, `!`, `:`, `.`, and `=` are examples. Reason: the issue rule; letters stay so that they do not hide a day part or text that is not a countdown.
- Q: Does the default parser `hh:mm:ss` change? → A: No. Only `hh:mm:ss-lenient` changes. Reason: the issue scope; authors who use `hh:mm:ss` keep the behaviour of today.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Book the real countdown when OCR reads a colon as a digit or adds an additional character (Priority: P1)

A sequence author has a `reschedule-self` step with an `ocrOffset` that uses `parser: "hh:mm:ss-lenient"`. When OCR reads `00708228)`, `01206722)`, `00706709!`, `01704735"`, or `901:47:53`, the step books the real countdown, not the 1-hour fallback.

**Why this priority**: These reads book the fallback today, and the training camps stay idle for the remainder of the hour.

**Independent Test**: Run the lenient parser on each read of the acceptance table and make sure that the value is the probable value.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `00708228)` or `00705228)`, **Then** the value is 00:08:28 or 00:05:28.
2. **Given** the lenient parser, **When** OCR reads `01206722)`, **Then** the value is 01:06:22.
3. **Given** the lenient parser, **When** OCR reads `00706709!`, `01704735"`, or `01704750!`, **Then** the value is 00:06:09, 01:04:35, or 01:04:50.
4. **Given** the lenient parser, **When** OCR reads `901:47:53`, **Then** the value is 01:47:53.
5. **Given** an `ocrOffset` with the lenient parser and `min`/`max` bounds, **When** a new rule gives a value inside the bounds, **Then** the step books that value. **When** the value is outside the bounds, **Then** the fallback is booked, as today.

---

### User Story 2 - Never book a value from a fragment of the countdown (Priority: P1)

When OCR reads `01=06:22`, the lenient parser gives 01:06:22, never 00:06:22.

**Why this priority**: A wrong value is worse than no value: the step books one hour too early and the fallback does not catch it.

**Independent Test**: Run the lenient parser on `01=06:22` and make sure that the value is 01:06:22. Run it on `01=06:75` and make sure that there is no value.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `01=06:22`, **Then** the value is 01:06:22.
2. **Given** the lenient parser, **When** OCR reads 8 characters with digits at positions 1, 2, 4, 5, 7, and 8 but minutes or seconds above 59, and the `hh:mm:ss` rules find only a two-part fragment (for example `01=06:75`), **Then** there is no value.

---

### User Story 3 - Keep every value that the lenient parser gives today (Priority: P1)

Reads that the lenient parser reads today give the same value after this change.

**Why this priority**: Sequences in production use the lenient parser now. A change in a correct value would break them.

**Independent Test**: Run all existing lenient parser tests and the reads of the live check that parse today. Make sure that each value is the same.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `00705748)`, `01705704)`, `01705702)`, `01704759)`, `01704732)`, `01704729)`, `01704744)`, or `01704747`, **Then** the value is the same as today (00:05:48, 01:05:04, 01:05:02, 01:04:59, 01:04:32, 01:04:29, 01:04:44, 01:04:47).
2. **Given** the lenient parser, **When** OCR reads a correct countdown (for example `02:39:34`, `05:30`, `1d 02:00:00`), **Then** the value is the same as with `hh:mm:ss`.
3. **Given** the lenient parser, **When** OCR reads text that does not fit any new rule (for example `0130:35`, `((00721720)`, `0072172`, `1d 23:29:10`, or empty text), **Then** the result is the same as today.

---

### User Story 4 - See the new behaviour in the test endpoint and in conditions (Priority: P2)

The author calls `POST /api/ocr/read` with a stored capture and `parser: "hh:mm:ss-lenient"`, or uses an `ocrText` condition with that parser. The new rules apply in the same way as in `ocrOffset`.

**Why this priority**: The author tests the parser with the endpoint before they trust it in a sequence. The issue scope names all three places.

**Independent Test**: Call `POST /api/ocr/read` with a fake OCR result of `01206722)` and the lenient parser. Make sure that `parsed.value` is `01:06:22`. Evaluate an `ocrText` condition with a fake read `01=06:22`, the lenient parser, and `expected: "01:06:22"`. Make sure that the condition is true.

**Acceptance Scenarios**:

1. **Given** a request with the lenient parser, **When** OCR reads `01206722)`, **Then** the answer has `parsed.value` `01:06:22` and `parsed.totalSeconds` 3982.
2. **Given** an `ocrText` condition with the lenient parser, **When** OCR reads `01=06:22`, **Then** the compare uses 01:06:22.

---

### Edge Cases

- Two characters that are not letters or digits at one end (for example `01704735")`): only one is removed. The remaining text has 9 characters, so the positional rule does not apply. The stray-digit rule does not apply. The `hh:mm:ss` rules apply as today (here: no value).
- A letter at an end (for example `01704735a`): the letter is not removed. The text has 9 characters and no rule gives a value.
- 8 characters where a digit is at position 3 or 6 (for example `00708228`, or `00121720` from the tests of feature 219): the positional rule reads it (00:08:28, 00:21:20). This is the new behaviour; feature 219 accepted only `7` or a non-digit there and gave no value.
- 8 characters in the positional form where the `hh:mm:ss` rules find only a two-part fragment today: the positional value replaces the fragment value. Examples: `01=06:22` (today 00:06:22, now 01:06:22), `00:21720` (today 00:00:21, now 00:21:20), `01%30:57` (today 00:30:57, now 01:30:57), `01311:20` (today 1311 minutes and 20 seconds, now 01:11:20). These are the only positional-form reads with a value today that get a different value. The other change is a read with 3 or more hour digits (FR-005, for example `901:47:53`). See FR-007.
- 8 characters where position 1, 2, 4, 5, 7, or 8 is not a digit (for example `1d 06:22`): the positional rule does not apply. The `hh:mm:ss` rules apply as today.
- 8 characters with the positional form and a real three-part value with minutes above 59 (for example `00:75:00`): the positional rule gives no value; the `hh:mm:ss` rules give 01:15:00, as today.
- Two or more additional digits (for example `1901:47:53`): the stray-digit rule reads the last 8 characters (01:47:53).
- The stray-digit rule with minutes or seconds above 59 (for example `901:47:75`): the stray-digit rule gives no value. The `hh:mm:ss` rules apply as today.
- A day part before the countdown (`1d 01:47:53`): the character before the last 8 characters is a space, so the stray-digit rule does not apply. The value is 1 day 01:47:53, as today.
- White space at the start or at the end: it is removed before the end characters are removed (FR-002).
- OCR letter confusions (`O`, `o` to `0`; `l`, `I`, `|` to `1`): the corrections apply before all new rules.
- The default parser `hh:mm:ss` and sequences with no `parser` field: no change.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST change only the parser `hh:mm:ss-lenient`. The parser name list stays `hh:mm:ss` and `hh:mm:ss-lenient`. No new parser name is added.
- **FR-002**: The lenient parser MUST prepare the text in this sequence:
  1. Remove white space at the start and at the end.
  2. Apply the same letter-to-digit corrections as `hh:mm:ss`.
  3. Remove one character at the start if it is not a letter and not a digit. Remove one character at the end if it is not a letter and not a digit.
- **FR-003 (positional rule)**: If the prepared text has exactly 8 characters, and characters 1, 2, 4, 5, 7, and 8 are digits `0` to `9`, the text has the *positional form*. Characters 3 and 6 can be any character, also a digit. The parser MUST read characters 1-2 as hours, 4-5 as minutes, and 7-8 as seconds. If minutes and seconds are each 59 or less, the parser MUST give this value.
- **FR-004 (no fragment value)**: If the prepared text has the positional form but minutes or seconds are above 59, the parser MUST give the value of the `hh:mm:ss` rules only when these rules find a three-part (`h:m:s`) value. If they find only a two-part (`m:s`) value or no value, the parser MUST give no value.
- **FR-005 (stray-digit rule)**: If the prepared text has more than 8 characters, its last 8 characters have the form `DD:DD:DD` (`D` is a digit `0` to `9`), and the character directly before these 8 characters is a digit, the parser MUST read the last 8 characters as hours, minutes, and seconds. If minutes and seconds are each 59 or less, the parser MUST give this value.
- **FR-006**: If the prepared text does not have the positional form, and FR-005 gives no value, the parser MUST apply the `hh:mm:ss` rules on the original text, as today. The colon rule of feature 219 is a part of the positional rule (each read that it reads has the positional form after FR-002), so it needs no separate step. Thus a read that fits no new rule gives the same result as today.
- **FR-007**: Except for the reads that FR-004 and FR-005 change on purpose (a two-part fragment of an 8-character positional read, and a read with 3 or more hour digits that ends in `DD:DD:DD`), each read that the lenient parser reads today MUST give the same value.
- **FR-008**: The new rules MUST apply in all places where the lenient parser is available: the `ocrOffset` value source, the `ocrText` condition, and `POST /api/ocr/read`. The `fallback`, `min`, and `max` rules of `ocrOffset` stay the same.
- **FR-009**: The parser `hh:mm:ss` and the behaviour with no `parser` field MUST not change.
- **FR-010**: The OpenAPI description of `hh:mm:ss-lenient`, the user documentation for the parser, and `CHANGELOG.md` MUST describe the new rules with examples.
- **FR-011**: The web UI does not change. The feature has no phone support level to state.

### Key Entities

- **Parser name**: `hh:mm:ss` (default, no change) or `hh:mm:ss-lenient` (extended by this feature).
- **Prepared text**: the OCR text after white space removal, letter-to-digit corrections, and removal of one non-letter, non-digit character at each end.
- **Positional form**: 8 characters with digits at positions 1, 2, 4, 5, 7, and 8.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With the lenient parser, all 7 reads `00708228)`, `00705228)`, `00706709!`, `901:47:53`, `01206722)`, `01704735"`, and `01704750!` give their probable value (7 of 7).
- **SC-002**: With the lenient parser, `01=06:22` gives 01:06:22 (never 00:06:22).
- **SC-003**: With the lenient parser, all reads of the live check that parse today give the same value (7 of 7). All existing lenient parser tests pass with no change in expected values, except the test cases that the positional rule changes on purpose (`00121720`, `00:21720`, `01%30:57`, `01311:20`; see Edge Cases).
- **SC-004**: A positional or stray-digit read with minutes or seconds above 59 gives no value from the new rules (0 new wrong values).
- **SC-005**: With `hh:mm:ss` or no parser field, all existing tests of `ocrOffset`, `ocrText`, and `POST /api/ocr/read` pass with no change.
- **SC-006**: In the 10-read live check of the issue, the share of reads that give the real countdown goes from 7 of 10 to 10 of 10.

## Assumptions

- The countdown has two hour digits (00 to 99). The lenient parser does not need to read 3 or more hour digits, so the stray-digit rule can drop the extra digits.
- The OCR region holds only the countdown, as in the issue. Thus an additional character at an end is noise, not data.
- The value that `hh:mm:ss` gives for `901:47:53` today (901 hours) is not a real countdown. The change to 01:47:53 is the purpose of the issue and is not a regression.
- Rule 3 of the issue says "has more characters before it". The spec limits it to a digit directly before the last 8 characters, so that a day part (`1d 01:47:53`) keeps the value of today.

## Out of scope

- A change to OCR region selection or image preprocessing.
- A change to the 1-hour fallback booking or to booking logic.
- A change to the default `hh:mm:ss` parser.
- A new parser name.
- A value from text that does not fit the rules above.
- A change to the web UI.
