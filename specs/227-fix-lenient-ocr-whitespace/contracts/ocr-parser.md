# Contract: the `hh:mm:ss-lenient` parser (feature 227)

The parser name, the `parser` field, the error texts, the answer shapes, and the three places (`ocrOffset`, `ocrText`,
`POST /api/ocr/read`) do not change. See `specs/219-ocr-colon-tolerant-countdown/contracts/ocr-parser.md`.
Only the parser rule changes: a new step 1a, and all next steps use the compact text. Steps 3 to 6 are the rule of
feature 221 (`specs/221-ocr-hhmm-lenient-countdown/contracts/ocr-parser.md`), with "the raw text" replaced by "the
compact text".

## Parser rule

Input: the raw OCR text. Output: a duration, or no value. "Digit" means an ASCII digit `0` to `9`.

1. If the text is null, empty, or only white space, return no value.
   1a. **(new)** Remove all white space characters (each character for which `char.IsWhiteSpace` is true) at all
   positions. The result is the compact text. All next steps use only the compact text.
2. Prepare the compact text:
   1. Apply the letter-to-digit corrections of `hh:mm:ss`: `O`, `o` to `0`; `l`, `I`, `|` to `1`.
   2. If the first character is not a letter and not a digit, remove it. Then, if the last character is not a letter
      and not a digit, remove it.
3. **Positional rule** (feature 220). If the prepared text has exactly 8 characters and characters 1, 2, 4, 5, 7, 8 are
   digits: hours = characters 1-2, minutes = characters 4-5, seconds = characters 7-8. If minutes and seconds are each
   59 or less, return the value. Else apply the `hh:mm:ss` rules to the **compact text**. If they give a three-part
   value with a minute field of 59 or less, return it. Else return no value.
4. **Stray-digit rule** (feature 220, no change).
5. **Hours and minutes rule** (feature 221, no change).
6. **`hh:mm:ss` rules with the minute limit** (feature 221). Apply the `hh:mm:ss` rules to the **compact text**. If they
   give a value and its minute field is 59 or less, return it. Else return no value.

The parser does not change the raw OCR text. The answers show the raw text.

## Test table

"today" means the value that `ColonTolerantDurationParser.TryParse` gives on master (service 1.12.59 rule).

### New values (issue #454)

| Input | Compact text | Result | Today |
|---|---|---|---|
| `701: 24:27` | `701:24:27` | 01:24:27 | 701:24:27 (the `hh:mm:ss` rules read 701 hours; out of the booking bounds) |
| `701: 24:48` | `701:24:48` | 01:24:48 | 701:24:48 (out of the booking bounds) |
| `01 : 47 : 53` | `01:47:53` | 01:47:53 | 01:47:53 (the `hh:mm:ss` rules accept white space around a colon) |
| `0 1:47:53` | `01:47:53` | 01:47:53 | 01:47:53 (the `hh:mm:ss` rules find `1:47:53`) |
| `701:\t24:27` (tab) | `701:24:27` | 01:24:27 | 701:24:27 |
| `701:\n24:27` (line break) | `701:24:27` | 01:24:27 | 701:24:27 |
| `701:\u00A024:27` (non-breaking space) | `701:24:27` | 01:24:27 | 701:24:27 |

The tests assert only the "Result" column.

### Changed on purpose

| Input | Result | Today | Reason |
|---|---|---|---|
| `03200: 27` | 03:00:27 | no value | Compact text `03200:27`, positional rule |
| `2158: 20` | 21:58:20 | no value | Compact text `2158:20`, hours and minutes rule |
| `in 1d 02:00:00` | 02:00:00 | 1.02:00:00 | Compact text `in1d02:00:00`: no day part after a letter (research R5) |

### Same value as today (white space in the text)

| Input | Result |
|---|---|
| `  00721720)  ` | 00:21:20 |
| `1d 02:00:00` | 1.02:00:00 |
| `1d 23:29:10` | 1.23:29:10 |
| `d 130:35` | 01:30:35 |
| `0156:11 x` | no value |
| `1d 130:35` | no value |
| `032000: 27` | no value |
| `3 01:47:53` | 01:47:53 (compact `301:47:53`, stray-digit rule) |
| empty, white space only (also tab and line break), `null` | no value |

### Same value as today (no white space)

All rows of the feature 221 test table with no white space in the input give the same result (spec FR-005). The
existing tests stay with no change.

### Compact-text equality (spec FR-004)

For each input `t` of the tables above, `TryParse(t)` and `TryParse(t with all white space removed)` give the same
success flag and the same value.

### The parser `hh:mm:ss` (no change)

| Input | Result |
|---|---|
| `701: 24:27` | the same value as today |
| `2158: 20` | 35:58:20 |

## OpenAPI text

`OcrParserDescriptions.ParserField` (shared by `POST /api/ocr/read`, the `ocrText` condition, and
`reschedule-self` `ocrOffset.parser`). New STE text:

"A parser name: hh:mm:ss or hh:mm:ss-lenient. The name is not case-sensitive. hh:mm:ss-lenient first removes all
white space. Then it removes one character that is not a letter or a digit at each end. Then 8 characters in the form
HH?MM?SS, where ? is any character, give HH:MM:SS. A digit before HH:MM:SS is ignored. Then 3 or 4 digits, one
separator, and 2 digits give H?HMM:SS. Letters and marks before the first digit are ignored for this form. Minutes and
seconds must be 59 or less. Other text uses the hh:mm:ss rules, but a minute field above 59 gives no value. For
example, 01206722) gives 01:06:22, 701: 24:27 gives 01:24:27, and 0156:11 gives 01:56:11."
