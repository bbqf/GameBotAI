# Research: Read 3 or 4 digits before the last colon as hours and minutes

## R1 - Where the new rule goes in the rule order

- **Decision**: After the stray-digit rule, before the `hh:mm:ss` rules.
- **Rationale**: The issue says "after the current rules". The rules of features 219 and 220 keep their values. The
  `hh:mm:ss` rules read `0156:11` as 156 minutes, so the new rule must run before them.
- **Alternatives considered**: Before the positional rule. Rejected: the new rule and the positional rule do not
  overlap, so the order only adds risk to the values of feature 220.

## R2 - How the lenient parser gets the minute field of an `hh:mm:ss` read

- **Decision**: Add an internal overload of `CooldownDurationParser.TryParse` with `out long minuteField`. The
  existing internal overload (`out bool isThreePart`, feature 220) calls it.
- **Rationale**: The regular expression stays in one place (constitution Principle I). The public method does not
  change.
- **Alternatives considered**: (a) Compute the minute field from the `TimeSpan`. Rejected: `75:00` and `01:15:00`
  give the same `TimeSpan`, so the minute field is lost. (b) Copy the regular expression into the lenient parser.
  Rejected: two copies of one rule.

## R3 - Scope of the minute limit

- **Decision**: Every value that the lenient parser takes from the `hh:mm:ss` rules: the last step and the
  three-part value of the no-fragment step of feature 220. The seconds field keeps the behaviour of today.
- **Rationale**: Spec clarification 1. The issue rule has no exception. The issue names only the minute field.
- **Alternatives considered**: Only for 3 or more minute digits. Rejected: `75:00` is not a real countdown either,
  and a narrow limit adds a second rule to explain.

## R4 - Separator characters

- **Decision**: One character that is not a letter, not a digit, and not white space (`!char.IsLetterOrDigit(c) &&
  !char.IsWhiteSpace(c)`).
- **Rationale**: Spec clarifications 3 and 4. A letter can be a day marker. White space makes `2158: 20` fit, and
  the issue does not settle its value.

## R5 - Hours of a 4-digit form

- **Decision**: The first 2 digits (`HHMM`). `2158:20` gives 21:58:20.
- **Rationale**: Spec clarification 5. This is the literal `H?HMM:SS` form of the issue.

## R6 - Removal of the characters before the first digit

- **Decision**: Only inside the new rule, on the prepared text of feature 220.
- **Rationale**: Spec clarification 2. The other rules keep their results. The letter-to-digit corrections run first,
  so `mmO300:26` gives `mm0300:26` and then `0300:26`.
