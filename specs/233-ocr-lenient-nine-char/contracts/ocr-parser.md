# Contract: hh:mm:ss-lenient parser rules (after feature 233)

The parser name `hh:mm:ss-lenient` is accepted by the `parser` field of `ocrOffset` (`reschedule-self`), of the
`ocrText` condition, and of `POST /api/ocr/read`. All three call `OcrDurationParsers.TryParse`. The result shape does
not change: a duration value, or no value (`parse-failed` in `ocrText` and `POST /api/ocr/read`, the fallback in
`ocrOffset`).

## Rule steps

1. Remove all white space (feature 227).
2. Letter fix: `O`/`o` to `0`, `l`/`I`/`|` to `1` (no change).
3. Remove one character that is not a letter or a digit at each end (feature 220).
4. Existing rules, in the existing order (features 219, 220, 221): positional rule (8 characters), stray-digit rule,
   hours-and-minutes rule, `hh:mm:ss` rules with minutes 59 or less. If one gives a value, stop.
5. **New**: 8-character rule with `N` as `0` at the digit positions (the FR-049 rule of step 4 does not change).
6. **New**: 9-character rule (two windows, same separators, a digit as the extra character, exactly one window).
7. No value.

## Test table

| OCR text | Result | Rule |
|---|---|---|
| `007227317` | 00:22:31 | 6, window A (separators `7`/`7`, extra `7`) |
| `700722731` | 00:22:31 | 6, window B (separators `7`/`7`, extra `7`) |
| `ON207:41` | 00:07:41 | 5 |
| `012918737)` | no value | 6, no window qualifies |
| `OORI8AT8)` | no value | `T` at a digit position |
| `000000000` | no value | 6, both windows qualify |
| `On207:41` | no value | lowercase `n` is not read as `0` |
| `0N7227317` | 00:22:31 | 6, window A, `N` at a digit position |
| `00722731N` | no value | 6, extra character `N` is not a digit |
| `00N220317` | no value | 6, `N` at a separator position is not `0` (separators `N`/`0` and `2`/`3`) |
| `((00721720)` | no value | 6, extra character `(` |
| `01704735")` | no value | 6, extra character `"` |
| `01704735a` | no value | 6, extra character `a` |
| `032000: 27` | no value | 6, no window qualifies |
| `(00700726)` | 00:00:26 | 4 (no change) |
| `00721720)` | 00:21:20 | 4 (no change) |
| `01206722)` | 01:06:22 | 4 (no change) |
| `01=06:22` | 01:06:22 | 4 (no change) |
| `901:47:53` | 01:47:53 | 4 (no change) |
| `701: 24:27` | 01:24:27 | 4 (no change) |
| `0156:11` | 01:56:11 | 4 (no change) |
| `mmO300:26` | 03:00:26 | 4 (no change) |
| `03200: 27` | 03:00:27 | 4 (no change, feature 227) |
| `2158: 20` | 21:58:20 | 4 (no change, feature 227) |

## Parser `hh:mm:ss`

No change. For example, `ON207:41` gives the same result as before this feature.

## OpenAPI text

`OcrParserDescriptions.ParserField` names both new rules with the examples `ON207:41 gives 00:07:41` and
`007227317 gives 00:22:31`. All strings that the existing contract tests check stay in the text.
