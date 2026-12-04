# Contract: the `hh:mm:ss-lenient` parser (feature 220)

The parser name, the `parser` field, the error texts, and the three places (`ocrOffset`, `ocrText`,
`POST /api/ocr/read`) do not change. See `specs/219-ocr-colon-tolerant-countdown/contracts/ocr-parser.md`.
Only the parser rule changes.

## Parser rule

Input: the raw OCR text. Output: a duration, or no value. "Digit" means an ASCII digit `0` to `9`.

1. If the text is null, empty, or only white space, return no value.
2. Prepare the text:
   1. Remove white space at the start and at the end.
   2. Apply the letter-to-digit corrections of `hh:mm:ss`: `O`, `o` to `0`; `l`, `I`, `|` to `1`.
   3. If the first character is not a letter and not a digit, remove it. Then, if the last character is not a letter
      and not a digit, remove it.
3. **Positional rule.** If the prepared text has exactly 8 characters and characters 1, 2, 4, 5, 7, 8 are digits:
   1. Hours = characters 1-2, minutes = characters 4-5, seconds = characters 7-8. Characters 3 and 6 can be any
      character.
   2. If minutes and seconds are each 59 or less, return hours, minutes, and seconds.
   3. Else apply the `hh:mm:ss` rules to the raw text. If they give a three-part (`h:m:s`) value, return it. Else
      return no value.
4. **Stray-digit rule.** If the prepared text has more than 8 characters, the last 8 characters are
   `DD:DD:DD` (digits and real colons), and the character directly before them is a digit:
   1. Read the last 8 characters as hours, minutes, and seconds.
   2. If minutes and seconds are each 59 or less, return the value. Else continue with step 5.
5. Apply the `hh:mm:ss` rules to the raw text and return their result (value or no value), as today.

## Test table

"today" means the value that `CooldownDurationParser.TryParse` gives for the same text.

### New values (issue #444)

| Input | Result |
|---|---|
| `00708228)` | 00:08:28 |
| `00705228)` | 00:05:28 |
| `00706709!` | 00:06:09 |
| `901:47:53` | 01:47:53 |
| `01206722)` | 01:06:22 |
| `01704735"` | 01:04:35 |
| `01704750!` | 01:04:50 |
| `01=06:22` | 01:06:22 |
| `1901:47:53` | 01:47:53 |

### Same value as today (compatibility)

| Input | Result |
|---|---|
| `00705748)` | 00:05:48 |
| `01705704)` | 01:05:04 |
| `01705702)` | 01:05:02 |
| `01704759)` | 01:04:59 |
| `01704732)` | 01:04:32 |
| `01704729)` | 01:04:29 |
| `01704744)` | 01:04:44 |
| `01704747` | 01:04:47 |
| `00721720)` | 00:21:20 |
| `(00722700)` | 00:22:00 |
| `01705705)` | 01:05:05 |
| `00745719)` | 00:45:19 |
| `  00721720)  ` | 00:21:20 |
| `O0721720)` | 00:21:20 |
| `00a21b20` | 00:21:20 |
| `02:39:34` | 02:39:34 |
| `05:30` | today (00:05:30) |
| `1d 02:00:00` | today (1 day 02:00:00) |
| `1d 23:29:10` | today |
| `x01:47:53` | today (01:47:53) |
| `0130:35` | today |
| `00:75:00` | today (01:15:00, step 3.3) |
| `901:47:75` | today (step 4.2 then step 5) |

### No value

| Input | Reason |
|---|---|
| `01=06:75` | positional form, seconds 75, `hh:mm:ss` finds only the fragment `06:75` |
| `00799700` | positional form, minutes 99, no three-part value |
| `01704735")` | 9 characters after one character is removed at the end |
| `01704735a` | a letter is not removed; 9 characters |
| `((00721720)` | 9 characters after one bracket is removed at each end |
| `0072172` | 7 characters |
| empty, white space, null | step 1 |

### Changed on purpose (a two-part fragment or no value today)

| Input | Today | Now |
|---|---|---|
| `00121720` | no value | 00:21:20 |
| `00:21720` | 00:00:21 (fragment `00:21`) | 00:21:20 |
| `01%30:57` | 00:30:57 (fragment `30:57`) | 01:30:57 |
| `01311:20` | 21:51:20 (fragment `01311:20` as 1311 minutes) | 01:11:20 |
| `01=06:22` | 00:06:22 (fragment `06:22`) | 01:06:22 |

## OpenAPI text (shared, `OcrParserDescriptions.ParserField`)

The text names the two values and says that the name is not case-sensitive. For `hh:mm:ss-lenient` it says, in short
form: remove one character that is not a letter or a digit at each end; 8 characters in the form `HH?MM?SS` (any
character at `?`) give `HH:MM:SS`; a digit before `HH:MM:SS` is ignored; minutes and seconds must be 59 or less;
other text uses the `hh:mm:ss` rules. Examples: `01206722)` gives 01:06:22; `901:47:53` gives 01:47:53.
