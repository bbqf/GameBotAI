# Data Model: Read O as 0 and I as 1 at a digit position in hh:mm:ss-lenient

No stored data, no new field, and no new type. The parser works on a string and gives a `TimeSpan`.

## Terms

- **Raw OCR text**: the text from the OCR engine. It does not change. `POST /api/ocr/read` gives it in `text`.
- **Letter fix**: `CooldownDurationParser.NormalizeDigits`. It changes `O` and `o` to `0`, and `I`, `l`, and `|` to `1`, at
  all positions. Both parsers use it. It does not change.
- **Prepared text**: the raw text after the white space removal, the letter fix, and the removal of one character that
  is not a letter or a digit at each end.
- **Digit position**: a position of `HH`, `MM`, or `SS` in the form `HH?MM?SS`.
- **Separator**: the character at a `?` position.
- **Window**: 8 characters of the prepared text in the form `HH?MM?SS` (feature 233).
- **Parsed value**: `HH:MM:SS` (in `POST /api/ocr/read`: `parsed.value` and `parsed.totalSeconds`).
