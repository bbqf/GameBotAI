# Research: Read a countdown whose colons OCR reads as 7

## R1. Shape 1 (parser) or shape 2 (pre-processing)

- **Decision**: Shape 1 only. A new parser name `hh:mm:ss-lenient`.
- **Rationale**: All four acceptance reads fit a text rule. A text rule is pure, fast, and easy to test with fixed
  strings. Shape 2 needs image work, a threshold that the author must tune, and a stored capture for each test.
- **Alternatives considered**: Shape 2 (`binarize` or `invert` with a threshold): rejected for this feature, because
  the effect on other screens is not known. Both shapes: rejected, more work with no extra acceptance read.

## R2. Field name for the option

- **Decision**: The field `parser` with the value `hh:mm:ss-lenient`, in all three places.
- **Rationale**: The `ocrText` condition and `POST /api/ocr/read` already have `parser`. A new value needs no new
  field there. `ocrOffset` gets the same field, so the author uses one name everywhere.
- **Alternatives considered**: A boolean `colonTolerant`: rejected, because it adds a second field in two places
  that already have `parser`, and it has no meaning without `hh:mm:ss`.

## R3. Order of the rules in the lenient parser

- **Decision**: First the `hh:mm:ss` rules. Only if they give no value, the colon rule.
- **Rationale**: A good read (`02:39:34`) gives the same value as with `hh:mm:ss`. The lenient parser thus never
  gives a different value for a read that `hh:mm:ss` already accepts.
- **Alternatives considered**: The colon rule first: rejected. A read such as `01:05705` can fit the colon rule and
  also give a value with the `hh:mm:ss` rules. The two values can be different. The rule "same value as `hh:mm:ss`
  when it parses" keeps FR-009 simple and safe.

## R4. Where the parser registry lives

- **Decision**: A new domain class `OcrDurationParsers` in `GameBot.Domain.Commands.SelfReschedule`. The service
  class `OcrTextParsers` calls it.
- **Rationale**: The `reschedule-self` payload parser is in the domain project and must check `ocrOffset.parser`.
  The domain project does not reference the service project.
- **Alternatives considered**: Check the name only in the service endpoint: rejected, because the payload parser is
  the one place that reads `ocrOffset` and gives its field errors.

## R5. Minutes and seconds range in the colon rule

- **Decision**: Minutes and seconds must be 59 or less. Hours are two digits, 00 to 99.
- **Rationale**: A value above 59 shows that the 8 characters are not a countdown. Then the read stays unread and
  the fallback is booked, which is safe.
- **Alternatives considered**: No range check (as in `hh:mm:ss`): rejected, because the colon rule guesses the
  colon places, so an extra check lowers the risk of a wrong booking.

## R6. Value of `(00722700)`

- **Decision**: 00:22:00.
- **Rationale**: The colon rule reads characters 3 and 6 as colons. The issue does not give a different correct
  value.
