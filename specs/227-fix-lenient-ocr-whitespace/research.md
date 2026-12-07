# Research: Remove all white space from the OCR text in hh:mm:ss-lenient

## R1: Where to remove the white space

- **Decision**: In `ColonTolerantDurationParser.TryParse`, as the first step after the null/white-space check. All next
  steps, also the last `hh:mm:ss` step, use the compact text.
- **Rationale**: The issue says "first remove all whitespace, then apply the current rules without change". Only one
  class implements `hh:mm:ss-lenient`. The three places call it through `OcrDurationParsers.TryParse`, so one change
  covers all three places (spec FR-007).
- **Alternatives considered**:
  - Remove the white space in `OcrDurationParsers.TryParse` for the lenient name only. Refused: the rule belongs to the
    parser, and the unit tests of `ColonTolerantDurationParser` would not see it.
  - Remove the white space in `OcrRegionReader` (for all parsers). Refused: the issue says that only
    `hh:mm:ss-lenient` changes and that the OCR text does not change.
  - Remove the white space only for the lenient rules and keep the original text for the last `hh:mm:ss` step.
    Refused: then a text with white space and the compact text can give different results (for example a day part
    after a letter), which is against acceptance criterion 3 of the issue (spec FR-004).

## R2: Which characters are white space

- **Decision**: Each character for which `char.IsWhiteSpace` is true.
- **Rationale**: This is the Unicode white space set (space, tab, line break, non-breaking space, and the others). The
  existing parser already uses `string.IsNullOrWhiteSpace` and `Trim()`, which use the same set. The issue says "all
  whitespace".
- **Alternatives considered**: Only the ASCII space. Refused: OCR can give a tab or a line break for a gap.

## R3: Effect on the existing tests

The table gives each existing lenient test read with white space inside the text, and the result after the change.

| Read | Compact text | Result today | Result after | Test change |
|------|--------------|--------------|--------------|-------------|
| `  00721720)  ` | `00721720)` | 00:21:20 | 00:21:20 | None |
| `1d 23:29:10` | `1d23:29:10` | 1 day 23:29:10 | 1 day 23:29:10 | None (the `hh:mm:ss` rules read the day part directly before the time token) |
| `1d 02:00:00` | `1d02:00:00` | 1 day 02:00:00 | 1 day 02:00:00 | None |
| `0156:11 x` | `0156:11x` | no value | no value | None (156 minutes) |
| `1d 130:35` | `1d130:35` | no value | no value | None (130 minutes) |
| `d 130:35` | `d130:35` | 01:30:35 | 01:30:35 | None |
| `03200: 27` | `03200:27` | no value | 03:00:27 | Changes on purpose (positional rule of feature 220) |
| `2158: 20` | `2158:20` | no value | 21:58:20 | Changes on purpose (hours and minutes rule of feature 221) |

- `OcrOffsetResolverTests.LenientParserRefusesFiveMinuteDigits` (`03200: 27`, `parse-failed`) must get a new read. The
  replacement `032000: 27` gives the compact text `032000:27` (9 characters). The positional rule needs 8 characters.
  The stray-digit rule needs real colons at index 2 and 5 of the last 8 characters (`32000:27` has none at index 2).
  The hours and minutes rule needs 6 or 7 characters. The `hh:mm:ss` rules find 32000 minutes, which is above 59.
  Thus the result stays `parse-failed`.
- `OcrDurationParsersTests.LenientParserReadsTheHoursAndMinutesForm` expects no value for `03200: 27`. It must expect
  03:00:27.

## R4: Issue reads after the change

Today, `701: 24:27` fits no lenient rule. The `hh:mm:ss` rules read 701:24:27 (701 hours, minute field 24), which is
out of the booking bounds. After the change:

| Read | Compact text | Rule that fits | Value |
|------|--------------|----------------|-------|
| `701: 24:27` | `701:24:27` | Stray-digit rule (feature 220): `7` before `01:24:27` | 01:24:27 |
| `701: 24:48` | `701:24:48` | Stray-digit rule | 01:24:48 |
| `701:30:19` | `701:30:19` | Stray-digit rule (no change) | 01:30:19 |
| `2158: 20` | `2158:20` | Hours and minutes rule (feature 221) | 21:58:20 |
| `03200: 27` | `03200:27` | Positional rule (feature 220): `03?00?27` | 03:00:27 |

## R5: Known effect on a word before a day part

- **Decision**: Accept. `in 1d 02:00:00` gives `in1d02:00:00`. The `hh:mm:ss` rules do not read a day part after a
  letter, so the value is 02:00:00 (today 1 day 02:00:00).
- **Rationale**: The issue requires the same result as the compact text and no change to the other rules. The OCR region
  holds only the countdown. A test records this case so that a future change is visible.
