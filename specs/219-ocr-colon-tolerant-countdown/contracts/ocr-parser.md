# Contract: the `hh:mm:ss-lenient` parser and the `parser` field

## Parser rule

Input: the raw OCR text. Output: a duration, or no value.

1. Apply the `hh:mm:ss` rules (`CooldownDurationParser.TryParse`). If they give a value, return that value.
2. Remove white space at the start and at the end.
3. Apply the letter-to-digit corrections of `hh:mm:ss`: `O`, `o` to `0`; `l`, `I`, `|` to `1`.
4. If the first character is `(`, `[`, or `{`, remove it. If the last character is `)`, `]`, or `}`, remove it.
   Remove not more than one character at each end.
5. The text must now have exactly 8 characters.
6. Characters 1, 2, 4, 5, 7, 8 must be ASCII digits `0` to `9`.
7. Characters 3 and 6 must each be `7` or a character that is not an ASCII digit.
8. Hours = characters 1-2. Minutes = characters 4-5. Seconds = characters 7-8. Minutes and seconds must be 59 or less.
9. Return hours, minutes, and seconds as the duration.

If a step from 5 to 8 fails, return no value.

## Test table

| Input | `hh:mm:ss` | `hh:mm:ss-lenient` |
|---|---|---|
| `00721720)` | no value | 00:21:20 |
| `(00722700)` | no value | 00:22:00 |
| `01705705)` | no value | 01:05:05 |
| `00745719)` | no value | 00:45:19 |
| `02:39:34` | 02:39:34 | 02:39:34 |
| `00:21720` | value of today | value of today (step 1) |
| `0130:35` | value of today | value of today (step 1) |
| `01%30:57` | value of today | value of today (step 1) |
| `01311:20` | value of today | value of today (step 1) |
| `00121720` | no value | no value (character 3 is a digit other than `7`) |
| `00799700` | no value | no value (minutes 99) |
| `((00721720)` | no value | no value (9 characters) |
| `0072172` | no value | no value (7 characters) |
| `  00721720)  ` | no value | 00:21:20 |
| `O0721720)` | no value | 00:21:20 |
| `00a21b20` | no value | 00:21:20 |
| empty or white space | no value | no value |

"value of today" means the value that `CooldownDurationParser.TryParse` gives today. The lenient parser must give the
same value or the same "no value".

## `parser` field in the three places

| Place | Field | Accepted values | Default |
|---|---|---|---|
| `reschedule-self` payload, `ocrOffset` object | `parser` | `hh:mm:ss`, `hh:mm:ss-lenient` (no case) | `hh:mm:ss` |
| `ocrText` step condition | `parser` | `hh:mm:ss`, `hh:mm:ss-lenient` (no case) | no parser (raw text) |
| `POST /api/ocr/read` request | `parser` | `hh:mm:ss`, `hh:mm:ss-lenient` (no case) | no parser (raw text) |

Errors for an unknown name:

- `ocrOffset`: sequence save refused, message
  `ocrOffset.parser '<value>' is not known. Supported parsers: hh:mm:ss, hh:mm:ss-lenient.`
- `ocrText`: sequence save refused, message of today; the list of names now has two names.
- `POST /api/ocr/read`: 400 `unknown_parser`, message of today; the list of names now has two names.

## OpenAPI text (shared)

The three places use one text for the `parser` field. It names the two values, says that the name is not
case-sensitive, and gives the colon rule in short form with the example `00721720)` gives 00:21:20.
