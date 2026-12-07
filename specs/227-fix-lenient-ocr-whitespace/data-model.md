# Data Model: Remove all white space from the OCR text in hh:mm:ss-lenient

This feature adds no stored field, no payload field, and no new type. It changes the internal text flow of one parser.

## Entities

### Raw OCR text

- The text that the OCR engine gives for the region.
- No change. `POST /api/ocr/read` (`text`), the trace, and the booking message show it with its white space.

### Compact text (new, internal)

- The raw OCR text with each white space character removed (`char.IsWhiteSpace`).
- Only `ColonTolerantDurationParser` makes and uses it. It is not stored and not returned.
- If the raw text has no white space, the compact text is the raw text.

### Prepared text (feature 220, input changes)

- Before: `NormalizeDigits(raw.Trim())`, then removal of one character that is not a letter or a digit at each end.
- After: `NormalizeDigits(compact)`, then the same end removal.

### Parsed value

- A `TimeSpan`, or no value. No change in type.
- `POST /api/ocr/read` returns it as `parsed.value` and `parsed.totalSeconds`, as today.

## Validation rules

- Empty text or white space only: no value (no change).
- For each raw text `t`: `TryParse(t)` = `TryParse(compact(t))` (spec FR-004).
- For each raw text `t` with no white space: the result is the same as before this feature (spec FR-005).
