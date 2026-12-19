# Feature Specification: Read a 9-character countdown by position, and N as 0, in hh:mm:ss-lenient

**Feature Branch**: `233-ocr-lenient-nine-char`
**Created**: 2026-12-15
**Status**: Implemented (iterated by 236)
**Input**: GitHub issue #463, "FR-052: hh:mm:ss-lenient: read a 9-character countdown by position, and O as 0". Closes #463. Follow-up to FR-049 (feature 220-ocr-positional-countdown, #444). Related features: 219-ocr-colon-tolerant-countdown (#442), 221-ocr-hhmm-lenient-countdown (#447), 227-fix-lenient-ocr-whitespace (#454).

## Background

The parse format `hh:mm:ss-lenient` reads a countdown from damaged OCR text. All the reads of this feature come from the same progress-bar countdown as #442 and #444: white digits on a green fill, region 100 x 24 px.

Measured in production: `PNS.TrainTroops`, 2026-12-09 05:26 to 2026-12-10 07:29 UTC, four accounts. 4 reads of the countdown gave no value, and the booking used the 1 h fallback:

| OCR read | Value on the screen (from other reads) | `hh:mm:ss-lenient` today | Cause |
|----------|----------------|--------------------------|-------|
| `007227317` | 00:22:31 (earlier reads of the same bar: `00722737)`, `00722735)`, `00722733)`) | no value | OCR read the closing bracket as the digit `7`. Thus the text has 9 characters. |
| `ON207:41` | 00:07:41 | no value | OCR read `0` as `O` and as `N`, and the first colon as `2`. |
| `OORI8AT8)` | - | no value | Damaged too much ("garbled" in the issue). No value is correct. |
| `012918737)` | - | no value | Damaged too much ("garbled" in the issue). No value is correct. |

A fifth read, `(00700726)`, gives 00:00:26 today. The step bound `min` 00:00:30 rejected it. The sequence is already fixed. This feature does not change this read.

Effect today: each unread countdown books the 1 h fallback. Thus the camp can stay idle for up to 1 hour.

## Clarifications

### Session 2026-12-15

- Q: Rule 1 of the issue ("exactly one window of 8 gives a valid time") gives no value for `007227317` (both `00722731` = 00:22:31 and `07227317` = 07:27:17 are valid) and gives 12:18:37 for `012918737)` (the last 8, `12918737`, are valid). Which extra condition selects the window? → A: A window qualifies only when its two separator characters (the `?` positions of `HH?MM?SS`) are the same character. Reason: OCR reads both colons of one countdown as the same digit (`00722737)`, `00722735)`). With this condition, `007227317` gives 00:22:31 (separators `7`/`7`; the last window has `2`/`3`) and `012918737)` gives no value (the last window has `9`/`7`). The other candidate ("use only the first 8") also gives these two results, but it cannot read a 9-character text with the extra character at the start. A check of all acceptance examples and all examples that give a value today found no conflict with this condition (see Edge Cases and User Story 3). One more condition is necessary: the one character outside the window (the extra character) must be a digit. Without it, three texts that give no value today by design (`((00721720)`, `01704735")`, and `01704735a`, existing tests of features 219 and 220) get a value from a window with the separators `7`/`7`. In the measured reads, the extra character is a digit (the closing bracket read as `7`).
- Q: Where is `N` read as `0`? → A: Only at a digit position of the two new positional rules of `hh:mm:ss-lenient` (a new 8-character rule with `N` as `0`, and the 9-character rule). The existing FR-049 rule does not change. Not in a separator position, not in the other lenient rules, not in the common letter fix, and never in `hh:mm:ss`. Reason: the issue asks for this scope. In a positional rule the form fixes where the digits must be, so the risk of a wrong value is small.
- Q: Is a lowercase `n` also read as `0`? → A: No. Reason: no measured read has a lowercase `n` for `0`. A narrow rule has less risk of a wrong value.
- Q: When do the new rules apply, relative to the existing lenient rules? → A: Only after all existing lenient rules give no value. Reason: then each text that gives a value today keeps the same value by design (acceptance criterion "all reads that give a value today keep the same value").
- Q: The issue says that `03200: 27` and `2158: 20` give no value today. Feature 227 (#454) changed this on purpose: today they give 03:00:27 and 21:58:20. Which result is correct? → A: The value of today (03:00:27 and 21:58:20). Reason: the issue rule "all reads that give a value today keep the same value" governs, and feature 227 set these values on purpose. This feature does not change them.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Read a 9-character countdown by position (Priority: P1)

A sequence author has a `reschedule-self` step with an `ocrOffset` that uses `parser: "hh:mm:ss-lenient"`. When OCR reads `007227317`, the step books 00:22:31, not the 1 h fallback.

**Why this priority**: This is the most frequent form in the measured run. The three earlier reads of the same bar show that the value is 00:22:31.

**Independent Test**: Run the lenient parser on `007227317`. Make sure that the value is 00:22:31. Run it on `012918737)`. Make sure that there is no value.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `007227317`, **Then** the value is 00:22:31.
2. **Given** the lenient parser, **When** OCR reads `012918737)`, **Then** there is no value.
3. **Given** the lenient parser, **When** OCR reads a 9-character text where the extra character is at the start and the last 8 characters have the form `HH?MM?SS` with the same separator character two times (for example `700722731`), **Then** the value comes from the last 8 characters (00:22:31).
4. **Given** the lenient parser, **When** OCR reads a 9-character text where both windows of 8 characters qualify (for example `000000000`: both windows are `00000000`, with the separators `0` and `0`), **Then** there is no value.

---

### User Story 2 - Read N as 0 in a digit position (Priority: P1)

When OCR reads `ON207:41`, the lenient parser gives 00:07:41.

**Why this priority**: This read is in the measured run. Today the `N` stops the positional rule.

**Independent Test**: Run the lenient parser on `ON207:41`. Make sure that the value is 00:07:41. Run the parser `hh:mm:ss` on `ON207:41`. Make sure that the result is the same as today.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `ON207:41`, **Then** the value is 00:07:41.
2. **Given** the lenient parser, **When** OCR reads `OORI8AT8)`, **Then** there is no value.
3. **Given** the parser `hh:mm:ss`, **When** OCR reads `ON207:41`, **Then** the result is the same as today.

---

### User Story 3 - Keep all other results (Priority: P1)

Each OCR text that gives a value today gives the same value. Each OCR text that gives no value today, and that does not fit the new rules, still gives no value. The parser `hh:mm:ss` does not change.

**Why this priority**: Sequences in production use both parsers now. A change in a correct value would break them.

**Independent Test**: Run all existing tests of `hh:mm:ss` and `hh:mm:ss-lenient`. Make sure that they pass with no change in expected values. Run the lenient parser on each example in the current docs and in the table below. Make sure that the values are the same as today.

**Acceptance Scenarios**:

1. **Given** the lenient parser, **When** OCR reads `(00700726)`, **Then** the value is 00:00:26 (as today).
2. **Given** the lenient parser, **When** OCR reads `00721720)`, `01206722)`, `01=06:22`, `901:47:53`, `701: 24:27`, `0156:11`, or `mmO300:26`, **Then** the value is the same as today: 00:21:20, 01:06:22, 01:06:22, 01:47:53, 01:24:27, 01:56:11, 03:00:26.
3. **Given** the lenient parser, **When** OCR reads `03200: 27` or `2158: 20`, **Then** the value is the same as today: 03:00:27 and 21:58:20 (feature 227).
4. **Given** the lenient parser, **When** OCR reads `((00721720)`, `01704735")`, `01704735a`, `00799700`, or `032000: 27`, **Then** there is no value, as today.

---

### User Story 4 - The same behaviour in all three places (Priority: P2)

The author uses an `ocrText` condition with `hh:mm:ss-lenient`, or calls `POST /api/ocr/read` with `parser: "hh:mm:ss-lenient"`. The new rules apply in the same way as in `ocrOffset`.

**Why this priority**: The author tests the parser with the endpoint before they trust it in a sequence. The issue names all three places.

**Independent Test**: Call `POST /api/ocr/read` with a fake OCR result of `007227317` and the lenient parser. Make sure that `parsed.value` is `00:22:31`. Evaluate an `ocrText` condition with a fake read `ON207:41`, the lenient parser, and `expected: "00:07:41"`. Make sure that the condition is true. Resolve an `ocrOffset` with a fake read `007227317`. Make sure that the offset is 00:22:31.

**Acceptance Scenarios**:

1. **Given** a request to `POST /api/ocr/read` with the lenient parser, **When** OCR reads `007227317`, **Then** `parsed.value` is `00:22:31` and the raw OCR text in the answer is `007227317` (no change).
2. **Given** an `ocrText` condition with the lenient parser, **When** OCR reads `ON207:41`, **Then** the compare uses 00:07:41.
3. **Given** an `ocrOffset` with the lenient parser, **When** OCR reads `007227317`, **Then** the offset is 00:22:31.

---

### Edge Cases

- `007227317`: the first 8 characters (`00722731`) have the separators `7` and `7` (the same character) and give 00:22:31. The last 8 characters (`07227317`) have the separators `2` and `3` (not the same). Only the first window qualifies. The value is 00:22:31.
- `012918737)`: the parser removes the `)` at the end. 9 characters remain (`012918737`). The first 8 (`01291873`) give minutes 91, not valid. The last 8 (`12918737`) have the separators `9` and `7` (not the same). No window qualifies. There is no value.
- `OORI8AT8)`: the letter fix gives `00R18AT8)`. The parser removes the `)`. 8 characters remain. The `T` is in a digit position, and `T` is not read as a digit. There is no value.
- `ON207:41`: the letter fix gives `0N207:41`. The existing rules give no value. The new 8-character rule with `N` as `0` reads `00207:41` as 00:07:41. As in the FR-049 rule, the separators (`2` and `:`) need not be the same character.
- `N` in a separator position: the `N` is a separator, as each other character. It is not read as `0`. For example, `00N220317` gives no value: the first window has the separators `N` and `0`, and the last window has the separators `2` and `3`.
- `N` at a digit position of a 9-character window: `0N7227317` gives 00:22:31 (the first window, separators `7` and `7`).
- `N` as the extra character of a 9-character text: the extra character must be a digit `0` to `9`, so `00722731N` gives no value.
- A lowercase `n`: not read as `0`.
- A 9-character text that gives a value today by an existing rule (for example `901:47:53` by the stray-digit rule, or `mmO300:26` by the hours-and-minutes rule): the value does not change, because the new rules apply only when no existing rule gives a value.
- 9 characters where the extra character is not a digit: the window does not qualify. Thus `((00721720)` (9 characters `(00721720` after the end-character removal), `01704735")` (`01704735"`), and `01704735a` give no value, as today.
- 9 characters where both windows qualify: no value. The parser cannot know which window is correct.
- 10 or more characters, or 7 or fewer characters: the 9-character rule does not apply.
- A window with minutes or seconds above 59: it does not qualify.
- An `N` in the `hh:mm:ss` rules: not read as `0`. The parser `hh:mm:ss` does not change.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST change only the parse format `hh:mm:ss-lenient`. The parser name list stays `hh:mm:ss` and `hh:mm:ss-lenient`. No new parser name is added.
- **FR-002 (order)**: The existing preparation steps (white space removal, letter fix, end-character removal) do not change. The new rules of FR-003 and FR-004 MUST apply only when all the existing lenient rules (positional rule, stray-digit rule, hours-and-minutes rule, `hh:mm:ss` rules with minutes 59 or less) give no value. Thus each OCR text that gives a value today gives the same value.
- **FR-003 (N as 0)**: The lenient parser MUST have a new 8-character rule with `N` as `0`: the FR-049 positional rule again, but the uppercase letter `N` at a digit position is read as the digit `0`. The 9-character rule of FR-004 also reads `N` at a digit position as `0`. `N` at a separator position stays a separator. `N` MUST not be read as `0` at other positions, in the existing lenient rules (the FR-049 rule does not change), or in the parser `hh:mm:ss`.
- **FR-004 (9-character rule)**: When exactly 9 characters remain after the white space removal, the letter fix, and the end-character removal, the lenient parser MUST examine two windows: the first 8 characters and the last 8 characters. A window qualifies only when all these conditions are true:
  - Each digit position (`HH`, `MM`, `SS` of `HH?MM?SS`) has a digit, or an `N` (FR-003).
  - The two separator characters (the `?` positions) are the same character.
  - The one character of the 9 that is not in the window (the extra character) is a digit `0` to `9`.
  - Minutes and seconds are 59 or less.
  If exactly one window qualifies, the value is the `HH:MM:SS` of that window. If both or no windows qualify, there is no value.
- **FR-005**: An OCR text that does not fit the rules MUST give no value, as today. The texts `OORI8AT8)` and `012918737)` MUST give no value.
- **FR-006**: The parser `hh:mm:ss` and the behaviour with no `parser` field MUST not change. The letter fix that is common to both parsers (`O`/`o` to `0`, `l`/`I`/`|` to `1`) MUST not change.
- **FR-007**: The change MUST apply in all places where the lenient parser is available: the `ocrOffset` value source, the `ocrText` condition, and `POST /api/ocr/read`. The `fallback`, `min`, and `max` rules of `ocrOffset` stay the same.
- **FR-008**: The OCR engine and the raw OCR text MUST not change. The raw OCR text that `POST /api/ocr/read`, the trace, and the booking message show does not change.
- **FR-009**: The OpenAPI description of `hh:mm:ss-lenient`, the parser text in `docs/architecture.md`, and `CHANGELOG.md` MUST describe the 9-character rule and the `N` as `0` rule, each with an example (`007227317` gives 00:22:31; `ON207:41` gives 00:07:41).
- **FR-010**: The web UI does not change. The feature has no phone support level to state.

### Key Entities

- **Parser name**: `hh:mm:ss` (default, no change) or `hh:mm:ss-lenient` (extended by this feature).
- **Prepared text**: the OCR text after the white space removal, the letter fix, and the end-character removal. The positional rules use this text.
- **Window**: 8 characters one after the other in the prepared text, in the form `HH?MM?SS`. A 9-character prepared text has two windows: the first 8 and the last 8 characters.
- **Digit position**: a position of `HH`, `MM`, or `SS` in a window.
- **Separator**: the character at a `?` position of a window.
- **Extra character**: the one character of a 9-character prepared text that is not in the window.
- **Qualified window** (technical name): a window that agrees with all conditions of FR-004. "A window qualifies" means that it is a qualified window.
- **Raw OCR text**: the text that the OCR engine gives. It does not change.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: With the lenient parser, `007227317` gives 00:22:31 and `ON207:41` gives 00:07:41 (2 of 2).
- **SC-002**: With the lenient parser, `OORI8AT8)` and `012918737)` give no value (2 of 2).
- **SC-003**: All existing tests of `hh:mm:ss`, `hh:mm:ss-lenient`, `ocrOffset`, `ocrText`, and `POST /api/ocr/read` pass with no change in expected values.
- **SC-004**: In the 4 unread production reads of the issue, the number of reads with a known screen value that give no value goes from 2 to 0. The 2 reads that are damaged too much stay unread.
- **SC-005**: The three places (`ocrOffset`, `ocrText`, `POST /api/ocr/read`) give the same result for `007227317` and for `ON207:41`.

## Assumptions

- The OCR region holds only the countdown. The countdown on the screen has the form `HH:MM:SS`, sometimes in brackets.
- When OCR reads a colon as a digit, it reads both colons of one countdown as the same digit (for example `00722737)`, `00722735)`). The 9-character rule uses this to find the correct window.
- `N` for `0` is an OCR confusion of this font. It is safe to read only in a digit position of a positional rule, because there the form fixes where digits must be.
- FR-049 is the positional rule of feature 220 in this repository.

## Out of scope

- A change to the parser `hh:mm:ss`.
- A change to the letter fix that is common to both parsers.
- A change to the existing lenient rules, other than the new rules that apply after them.
- A change to the OCR engine, the capture, or the region of the countdown.
- A change to the step bounds (`min`) or to the 1 h fallback of the `PNS.TrainTroops` sequence.
- A new parser name.
- A change to the web UI.
