# Contract: hh:mm:ss-lenient letter-to-digit read

## Rule steps (no change in order)

1. Remove all white space (feature 227).
2. Letter fix: `O` and `o` to `0`; `I`, `l`, and `|` to `1` (all positions; feature 219).
3. Remove one character that is not a letter or a digit at each end.
4. Existing rules: 8-character positional rule (FR-049), stray-digit rule, hours-and-minutes rule, `hh:mm:ss` rules
   with minutes 59 or less.
5. When step 4 gives no value: 8-character rule with `N` as `0`, then the 9-character rule (FR-052).

Because step 2 comes before steps 4 and 5, each digit position of the 8-character rule and of the two 9-character
windows reads `O`/`o` as `0` and `I`/`l`/`|` as `1`. Other letters (except the `N` of step 5) are not digits.

## Test table (lenient parser)

| Text | Value | Covers |
|------|-------|--------|
| `OIE22E26` | 01:22:26 | issue table, 8-character rule |
| `OIE2DE22` | no value | issue table, `D` stays a letter |
| `(Onm22m49` | no value | issue table, `n` stays a letter |
| `(00700513)` | 00:00:13 | issue table, no change |
| `OIEQNES6` | no value | issue table |
| `OIE2nEISo` | no value | issue table, 9 characters |
| `o1:22:26` | 01:22:26 | `o` at hours tens |
| `0l:22:26` | 01:22:26 | `l` at hours ones |
| `\|0E22E26` | 10:22:26 | `\|` at hours tens |
| `01E2OE26` | 01:20:26 | `O` at minutes ones |
| `01E22EI6` | 01:22:16 | `I` at seconds tens |
| `01O22O26` | 01:22:26 | letter at separator positions (no change) |
| `OO7227317` | 00:22:31 | first 9-character window |
| `7OO72273I` | 00:22:31 | last 9-character window |

## `hh:mm:ss` parser

| Text | Value |
|------|-------|
| `OIE22E26` | no value (no change) |

## Three places (lenient parser, fake OCR text `OIE22E26`)

| Place | Result |
|-------|--------|
| `POST /api/ocr/read` (`OcrReadService`) | `parsed.value` `01:22:26`, `parsed.totalSeconds` 4946, `text` `OIE22E26` |
| `ocrText` condition (`OcrTextConditionReader`) | compare value 01:22:26 |
| `ocrOffset` (`OcrOffsetResolver`) | offset 01:22:26, source OCR |

## OpenAPI text (`OcrParserDescriptions.ParserField`)

New sentence after "hh:mm:ss-lenient first removes all white space.":

> It reads O and o as 0, and I, l and | as 1 (OIE22E26 gives 01:22:26).

All existing sentences stay.
