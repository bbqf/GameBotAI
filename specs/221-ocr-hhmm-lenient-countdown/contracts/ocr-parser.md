# Contract: the `hh:mm:ss-lenient` parser (feature 221)

The parser name, the `parser` field, the error texts, and the three places (`ocrOffset`, `ocrText`,
`POST /api/ocr/read`) do not change. See `specs/219-ocr-colon-tolerant-countdown/contracts/ocr-parser.md`.
Only the parser rule changes. Steps 1 to 4 are the rule of feature 220
(`specs/220-ocr-positional-countdown/contracts/ocr-parser.md`), with the minute limit added in step 3.3.

## Parser rule

Input: the raw OCR text. Output: a duration, or no value. "Digit" means an ASCII digit `0` to `9`.

1. If the text is null, empty, or only white space, return no value.
2. Prepare the text:
   1. Remove white space at the start and at the end.
   2. Apply the letter-to-digit corrections of `hh:mm:ss`: `O`, `o` to `0`; `l`, `I`, `|` to `1`.
   3. If the first character is not a letter and not a digit, remove it. Then, if the last character is not a letter
      and not a digit, remove it.
3. **Positional rule.** If the prepared text has exactly 8 characters and characters 1, 2, 4, 5, 7, 8 are digits:
   1. Hours = characters 1-2, minutes = characters 4-5, seconds = characters 7-8.
   2. If minutes and seconds are each 59 or less, return hours, minutes, and seconds.
   3. Else apply the `hh:mm:ss` rules to the raw text. If they give a three-part (`h:m:s`) value **and its minute
      field is 59 or less**, return it. Else return no value.
4. **Stray-digit rule.** If the prepared text has more than 8 characters, the last 8 characters are `DD:DD:DD`
   (digits and real colons), and the character directly before them is a digit: read the last 8 characters. If
   minutes and seconds are each 59 or less, return the value. Else continue with step 5.
5. **Hours and minutes rule (new).**
   1. Remove all characters of the prepared text before its first digit. If there is no digit, continue with step 6.
   2. If the rest is 3 or 4 digits, one separator, and 2 digits, read it as `H?HMM:SS`: the 2 digits directly before
      the separator are the minutes, the 1 or 2 digits before them are the hours, and the 2 digits after the separator
      are the seconds. The separator is one character that is not a letter, not a digit, and not white space.
   3. If minutes and seconds are each 59 or less, return the value. Else continue with step 6.
6. **`hh:mm:ss` rules with the minute limit (changed).** Apply the `hh:mm:ss` rules to the raw text. If they give a
   value and its minute field is 59 or less, return it. Else return no value.

The minute field is the first number of a two-part (`m:s`) read or the middle number of a three-part (`h:m:s`) read.
It is 0 for a day token alone (`1d`).

## Test table

"today" means the value that `ColonTolerantDurationParser.TryParse` gives on master (platform 1.12.56 rule).

### New values (issue #447)

| Input | Result | Today |
|---|---|---|
| `mmO300:26` | 03:00:26 | 05:00:26 |
| `0156:11` | 01:56:11 | 02:36:11 |
| `300:26` | 03:00:26 | 05:00:26 |
| `0300:26` | 03:00:26 | 05:00:26 |
| `(0156:11` | 01:56:11 | 02:36:11 |
| `ml56:11` | 01:56:11 | 02:36:11 |
| `0156.11` | 01:56:11 | no value |
| `d 130:35` | 01:30:35 | 02:10:35 |
| `2158:20` | 21:58:20 | 35:58:20 |

### Changed on purpose

| Input | Result | Today | Reason |
|---|---|---|---|
| `0130:35` | 01:30:35 | 02:10:35 | Hours and minutes rule (FR-008 a) |
| `00:75:00` | no value | 01:15:00 | Minute limit in step 3.3 (FR-008 b) |
| `75:00` | no value | 01:15:00 | Minute limit in step 6 (FR-008 b) |
| `0156:11 x` | no value | 02:36:11 | Minute limit in step 6 (FR-008 b) |
| `1d 130:35` | no value | 1.02:10:35 | Minute limit in step 6 (FR-008 b) |

### No value (also no value from the minute limit)

| Input | Today | Why |
|---|---|---|
| `03200: 27` | 53:20:27 | 5 digits: no rule fits; minute field 3200 |
| `2158: 20` | 35:58:20 | White space after the separator; minute field 2158 |
| `0175:11` | 02:55:11 | Minutes 75 in step 5; minute field 175 |
| `0156:75` | 02:37:15 | Seconds 75 in step 5; minute field 156 |
| `0156711` | no value | Separator is a digit; no colon |
| `0156a11` | no value | Separator is a letter; no colon |
| `01=06:75` | no value | Feature 220, no change |

### Same value as today

| Input | Result |
|---|---|
| `02:39:34` | 02:39:34 |
| `05:30` | 00:05:30 |
| `1d 02:00:00` | 1.02:00:00 |
| `1d 23:29:10` | 1.23:29:10 |
| `x01:47:53` | 01:47:53 |
| `901:47:75` | the `hh:mm:ss` value (minute field 47) |
| `00705748)` | 00:05:48 |
| `01206722)` | 01:06:22 |
| `901:47:53` | 01:47:53 |
| `01=06:22` | 01:06:22 |
| `03200:27` | 03:00:27 (8 characters: the positional rule runs first) |
| `00121720` | 00:21:20 |
| `01311:20` | 01:11:20 |
| `0072172` | no value |
| `((00721720)` | no value |
| empty, white space, `null` | no value |

### The parser `hh:mm:ss` (no change)

| Input | Result |
|---|---|
| `0156:11` | 02:36:11 |
| `75:00` | 01:15:00 |
| `00:75:00` | 01:15:00 |

## OpenAPI text

`OcrParserDescriptions.ParserField` (shared by `POST /api/ocr/read`, the `ocrText` condition, and
`reschedule-self` `ocrOffset.parser`). Suggested STE text:

"A parser name: hh:mm:ss or hh:mm:ss-lenient. The name is not case-sensitive. hh:mm:ss-lenient removes one character
that is not a letter or a digit at each end. Then 8 characters in the form HH?MM?SS, where ? is any character, give
HH:MM:SS. A digit before HH:MM:SS is ignored. Then 3 or 4 digits, one separator, and 2 digits give H?HMM:SS. Letters
and marks before the first digit are ignored for this form. Minutes and seconds must be 59 or less. Other text uses
the hh:mm:ss rules, but a minute field above 59 gives no value. For example, 01206722) gives 01:06:22, 901:47:53
gives 01:47:53, and 0156:11 gives 01:56:11."
