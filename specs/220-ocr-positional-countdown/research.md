# Research: Read more damaged countdown forms by position

## R1. Extend `hh:mm:ss-lenient` or add a new parser name

- **Decision**: Extend `hh:mm:ss-lenient`.
- **Rationale**: The reads come from the same countdown. Authors already use the name, so they get the fix with no
  sequence change. The fragment case (`01=06:22`) is a wrong value that no author wants to keep.
- **Alternatives considered**: A new name `hh:mm:ss-positional`. Rejected: authors must change each sequence, and the
  wrong fragment value stays in `hh:mm:ss-lenient`.

## R2. Order of the rules

- **Decision**: Prepare, positional rule, stray-digit rule, then the `hh:mm:ss` rules on the original text.
- **Rationale**: The positional rule must run before the `hh:mm:ss` rules, else `01=06:22` gives the fragment
  00:06:22. For an 8-character text with the positional form, a three-part `hh:mm:ss` match can only be `DD:DD:DD`
  at the same positions, so it gives the same value as the positional rule. Thus the new order changes only
  two-part fragment values.
- **Alternatives considered**: `hh:mm:ss` first (as in feature 219). Rejected: it keeps the fragment value.

## R3. Scope of the stray-digit rule

- **Decision**: Only when the character directly before the last 8 characters is a digit.
- **Rationale**: Then the `hh:mm:ss` rules read 3 or more hour digits, which is not a real countdown on this screen.
  With a space or a letter before (`1d 01:47:53`, `x01:47:53`), the `hh:mm:ss` rules give the correct value today.
- **Alternatives considered**: Any character before (literal issue text). Rejected: it drops the day part of
  `1d 01:47:53`.

## R4. How to know if the `hh:mm:ss` value is three-part

- **Decision**: An internal overload `CooldownDurationParser.TryParse(text, out value, out isThreePart)`.
- **Rationale**: The regular expression already knows if group 3 matched. No rule is copied.
- **Alternatives considered**: A second regular expression in the lenient parser. Rejected: two copies of one rule.

## R5. Which end characters to remove

- **Decision**: One character at each end if `!char.IsLetterOrDigit(c)`, after trim and the letter-to-digit
  corrections.
- **Rationale**: The issue rule. The corrections run first, so `O` at an end becomes `0` and stays. Other letters stay,
  so a day part or a word is not changed.
- **Alternatives considered**: Remove all such characters at each end. Rejected: not in the issue, and two noise
  characters show a bad read.

## R6. The colon rule of feature 219

- **Decision**: Remove its separate step.
- **Rationale**: Each text that it reads is 8 characters with digits at positions 1, 2, 4, 5, 7, 8 after a bracket is
  removed. The new prepare step removes brackets too, so the positional rule reads the same text with the same value.
- **Alternatives considered**: Keep it as a last step. Rejected: dead code.
