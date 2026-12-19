# Research: Read O as 0 and I as 1 at a digit position in hh:mm:ss-lenient

## R1. Does the parser of `master` read `O` and `I` at a digit position today?

**Method**: a temporary xUnit test (removed after the run) called `ColonTolerantDurationParser.TryParse` on `master`
(commit `9de0b1c4`, 2026-12-19).

**Result**:

| Text | Result on `master` |
|------|--------------------|
| `OIE22E26` | 01:22:26 |
| `OIE2DE22` | no value |
| `(Onm22m49` | no value |
| `(00700513)` | 00:00:13 |
| `OIEQNES6` | no value |
| `OIE2nEISo` | no value |
| `o1:22:26` | 01:22:26 |
| `0l:22:26` | 01:22:26 |
| `\|0E22E26` | 10:22:26 |
| `01E2OE26` | 01:20:26 |
| `01E22EI6` | 01:22:16 |
| `01O22O26` | 01:22:26 |
| `OO7227317` | 00:22:31 |
| `7OO72273I` | 00:22:31 |
| `hh:mm:ss` on `OIE22E26` | no value |

**Cause**: `TryParseExisting` calls `CooldownDurationParser.NormalizeDigits` (`O`/`o` to `0`, `l`/`I`/`|` to `1`) before
all positional rules. The git history of `ColonTolerantDurationParser.cs` shows this call in each version since
feature 219 (commits `2eef7a7e`, `4896f410`, `8b0add73`, `6374326a`, `74c3717f`).

**Decision**: no parser rule change. Add tests and docs.
**Rationale**: the required behavior exists. A code change with no failing test adds risk and no value.
**Alternatives considered**:
- Add a separate digit-position-only letter rule. Rejected: it duplicates the letter fix and gives the same results.
- Read look-alike letters of other scripts (Cyrillic `О`, `І`; Greek `Ο`) as digits, in case the farm text had them.
  Rejected: a non-goal of the issue ("do not read other letters as digits"), and there is no evidence.

## R2. Why did the issue measure "no value" for `OIE22E26`?

The repository cannot reproduce it. Possible causes: the request used `hh:mm:ss` (no value, see R1) or no parser; the
raw text has a character that the issue text does not show (a look-alike letter or an invisible character); the farm
runs an earlier build. The OCR engine default language is `eng` (`GAMEBOT_TESSERACT_LANG`), so a Cyrillic letter is
not probable, but it is possible when the setting changed.

**Decision**: the PR description states the finding and asks the operator for the code points of the raw text, or the
parser name of the request, when a read still gives no value with a build of this feature (spec FR-009).

## R3. Where is the rule documented today?

- `OcrParserDescriptions.ParserField` (OpenAPI text of the `parser` field in three schemas): does not name the letter
  fix.
- `docs/architecture.md`, `POST /api/ocr/read` text: does not name the letter fix.
- `CooldownDurationParser` docs: the letter fix is an internal helper.

**Decision**: add one sentence with the example `OIE22E26` to the OpenAPI text and to the architecture text (spec FR-007).

## R4. Shard balance

The new tests add about 20 fast unit test cases and 3 assertions in existing contract tests. The task list includes a
measurement with `scripts/ci/measure-shards.ps1` (constitution, "Shard balance").
