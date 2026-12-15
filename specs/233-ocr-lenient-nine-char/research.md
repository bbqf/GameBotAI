# Research: Read a 9-character countdown by position, and N as 0, in hh:mm:ss-lenient

## R1 - Which window of a 9-character text is correct

- **Decision**: A window of 8 characters qualifies only when its two separators are the same character, the extra
  character outside the window is a digit, its digit positions hold digits (or `N`), and minutes and seconds are 59 or
  less. Exactly one qualified window gives the value.
- **Rationale**: The issue rule ("exactly one window gives a valid time") fails for both measured texts.
  `007227317` has two valid windows (00:22:31 and 07:27:17). `012918737)` has one valid window (12:18:37), but no value
  is correct. When OCR reads the colons of one countdown as digits, it reads both colons as the same digit
  (`00722737)`, `00722735)`, `00722733)`, `01705705)`). The same-separator condition selects 00:22:31 and refuses
  12:18:37 (separators `9` and `7`).
- **Why the extra character must be a digit**: without this condition, three texts that give no value today by design
  get a value. Each has a window with the separators `7`/`7`:
  - `((00721720)` gives the prepared text `(00721720` (feature 220 removes only one character at each end).
  - `01704735")` gives `01704735"`.
  - `01704735a` stays `01704735a`.
  In these texts the extra character is `(`, `"`, or `a`. In the measured read, the extra character is the digit `7`
  (the closing bracket read as `7`).
- **Alternatives considered**:
  - "Use only the first 8 characters". It gives the correct result for the two measured texts. It cannot read a text
    with the extra character at the start (for example `700722731`). Rejected: the same-separator rule covers both
    ends with no extra risk.
  - The issue rule with no extra condition. Rejected: it fails acceptance criteria 1 and 4 of the issue.
  - "The extra character is a letter or a digit". Rejected: `01704735a` would give 01:04:35.

## R2 - Effect on existing results

- **Decision**: The new rules run only when all existing lenient rules give no value.
- **Rationale**: Then each text that gives a value today gives the same value, by construction. Only texts that give
  no value today can change. The texts with no value in the existing tests were checked against the new rules:

| Text | Prepared text | New rule result |
|---|---|---|
| `00799700` | `00799700` | 8 characters, minutes 99: no value |
| `((00721720)` | `(00721720` | 9 characters, window B extra `(`, window A digit position `(`: no value |
| `0072172` | `0072172` | 7 characters: no rule |
| `01=06:75` | `01=06:75` | seconds 75: no value |
| `01704735")` | `01704735"` | extra `"` for window A, window B digit position `"`: no value |
| `01704735a` | `01704735a` | extra `a` for window A, window B digit position `a`: no value |
| `0175:11`, `0156:75`, `0156711`, `0156a11` | 7 characters | no rule |
| `75:00` | 5 characters | no rule |
| `00:75:00` | `00:75:00` | minutes 75: no value |
| `0156:11 x` | `0156:11x` | digit position `x`: no value |
| `1d 130:35` | `1d130:35` | digit position `d`: no value |
| `032000: 27` | `032000:27` | window A digit position `:`; window B separators `0` and `:`: no value |
| empty, white space, `null` | - | no rule |

## R3 - Where `N` is read as `0`

- **Decision**: Only the uppercase `N`, only at a digit position of a window of the new rules (the 8-character rule
  with `N` and the 9-character rule). Not in the common letter fix `NormalizeDigits`, and not in the parser
  `hh:mm:ss`.
- **Rationale**: The issue asks for this scope. A change in `NormalizeDigits` would also change the parser `hh:mm:ss`
  (spec FR-006). At a digit position of a window, the form fixes where the digits must be, so the risk is small.
- **Alternatives considered**: `N` and `n`. Rejected: no measured read has `n`.
- **Note**: `O` and `o` are already read as `0` by `NormalizeDigits` before the lenient rules (feature 068). Rule 2
  of the issue needs only the `N` part.

## R4 - The values of `03200: 27` and `2158: 20`

- **Decision**: No change. They give 03:00:27 and 21:58:20, as since feature 227 (#454).
- **Rationale**: The issue text says that they give no value today. This is not correct since feature 227. The issue
  rule "all reads that give a value today keep the same value" governs.
