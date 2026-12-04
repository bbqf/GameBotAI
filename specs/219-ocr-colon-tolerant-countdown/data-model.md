# Data Model: Read a countdown whose colons OCR reads as 7

## Parser name

| Value | Meaning |
|---|---|
| `hh:mm:ss` | The rules of today (`CooldownDurationParser`). The default when no `parser` is given. |
| `hh:mm:ss-lenient` | The `hh:mm:ss` rules. If they give no value, the colon rule (see [contracts/ocr-parser.md](contracts/ocr-parser.md)). |

- Names are compared without case. White space at the start and end is removed.
- The stored canonical name is lower case.

## `ocrOffset` (payload object of `reschedule-self`, option `Timer`)

| Field | Type | Required | Change |
|---|---|---|---|
| `region` | object `{x, y, width, height}` | yes | none |
| `fallback` | `HH:mm:ss` | yes | none |
| `min` | `HH:mm:ss` | no (00:00:01) | none |
| `max` | `HH:mm:ss` | no (24:00:00) | none |
| `parser` | string | no (`hh:mm:ss`) | **new** |

Validation of `parser`:

- Missing, `null`, or empty: the default `hh:mm:ss`.
- A string that is a known name: accepted. The domain object holds the canonical name.
- A string that is not a known name: the save is refused with
  `ocrOffset.parser '<value>' is not known. Supported parsers: hh:mm:ss, hh:mm:ss-lenient.`
- A value that is not a string (for example the number `5`): `NestedReader.TryGetString` gives its text (`5`). The save is thus refused with the unknown-name error above.

Domain type `SelfRescheduleOcrOffset` gets `string? Parser` (the canonical name, or `null` for the default).

Persistence: the sequence file keeps the raw payload JSON, so `parser` is kept as written. A file with no `parser`
loads as today.

## `ocrText` condition

No field change. The `parser` field accepts the new value `hh:mm:ss-lenient`.

## `POST /api/ocr/read` request and answer

No field change. The request `parser` accepts the new value. The answer `parser` shows the canonical name.
`parseFailureReason` is `text did not parse as hh:mm:ss-lenient` when the lenient parser gives no value.
