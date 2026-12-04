# Data Model: Read more damaged countdown forms by position

No stored data changes. No new field. No new parser name.

## Parser name (no change)

| Value | Behaviour |
|---|---|
| `hh:mm:ss` | No change. |
| `hh:mm:ss-lenient` | New rule order, see [contracts/ocr-parser.md](contracts/ocr-parser.md). |

## Prepared text (in memory only)

The OCR text after these steps:

1. White space at the two ends removed.
2. Letter-to-digit corrections: `O`, `o` to `0`; `l`, `I`, `|` to `1`.
3. One character at the start removed if it is not a letter and not a digit; then one character at the end removed if
   it is not a letter and not a digit.

## Positional form

The prepared text has exactly 8 characters, and characters 1, 2, 4, 5, 7, 8 are ASCII digits. Characters 3 and 6
can be any character.

## Result

A `TimeSpan` or no value. The positional rule and the stray-digit rule give hours 0 to 99. A value from the
`hh:mm:ss` rules (contract steps 3.3 and 5) has the hours of today, which can be more than 99. The three places use the result as today: `ocrOffset`
checks `min`, `max`, and `fallback`; the `ocrText` condition compares the `hh:mm:ss` text; `POST /api/ocr/read`
returns `parsed` or `parseFailureReason`.
