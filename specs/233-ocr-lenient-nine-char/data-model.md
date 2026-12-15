# Data Model: Read a 9-character countdown by position, and N as 0, in hh:mm:ss-lenient

No stored data, payload field, or API field changes. The model below describes the values inside the parser only.

## Prepared text

- The OCR text after the existing steps of `hh:mm:ss-lenient`: all white space removed (feature 227), the letter fix
  (`O`/`o` to `0`, `l`/`I`/`|` to `1`), and one character that is not a letter or a digit removed at each end.
- The new rules use only this text.

## Window

- 8 characters one after the other in the prepared text, at the start index `start`.
- Digit positions: `start`, `start + 1` (hours), `start + 3`, `start + 4` (minutes), `start + 6`, `start + 7`
  (seconds).
- Separator positions: `start + 2` and `start + 5`.
- Digit read: `0` to `9` give their value. The uppercase `N` gives `0`. Each other character makes the window fail.
- Validation: minutes 59 or less, seconds 59 or less. Hours are 00 to 99.

## 8-character rule with N

- Applies when the prepared text has 8 characters and the existing rules gave no value.
- One window at `start = 0`. No condition on the separators.

## 9-character rule

- Applies when the prepared text has 9 characters and the existing rules gave no value.
- Window A: `start = 0`, extra character at index 8.
- Window B: `start = 1`, extra character at index 0.
- A window qualifies when: the digit read passes at all six digit positions, the two separators are the same
  character, the extra character is `0` to `9`, and the validation passes.
- Result: exactly one qualified window gives its `HH:MM:SS`. Two or zero qualified windows give no value.
