# Data Model: Read 3 or 4 digits before the last colon as hours and minutes

No stored data, payload field, or entity changes. The feature changes only the rule of the parser
`hh:mm:ss-lenient`.

## Terms

- **Parser name**: `hh:mm:ss` (default, no change) or `hh:mm:ss-lenient` (changed). The names are in
  `OcrDurationParsers.Names`. The list does not change.
- **Prepared text**: the OCR text after white space removal at the ends, the letter-to-digit corrections (`O`, `o` to
  `0`; `l`, `I`, `|` to `1`), and removal of one non-letter, non-digit character at each end (feature 220).
- **Start-removed text**: the prepared text from its first ASCII digit to the end.
- **Hours and minutes form**: a start-removed text of 3 or 4 ASCII digits, one separator, and 2 ASCII digits.
- **Separator**: one character that is not a letter, not a digit, and not white space.
- **Minute field**: the minutes number of an `hh:mm:ss` read before any conversion: the first number of a two-part
  (`m:s`) read, or the middle number of a three-part (`h:m:s`) read. It is 0 for a day token alone.

## Validation rules

- Hours and minutes form: minutes (the last 2 digits before the separator) and seconds are each 59 or less.
- Minute limit: a value from the `hh:mm:ss` rules inside the lenient parser needs a minute field of 59 or less.
