# Data Model: A commandOutcome reference to a step that did not run

No persisted data changes. The change is in the in-memory outcome map of a run.

## Step outcome map (for each run)

- **Key**: step id (case-insensitive).
- **Value**: the outcome text that the step recorded last, or a default.
- **Lifetime**: one run of one sequence (`SequenceRunner.ExecuteAsync`), or one step-through session from its last `Restart`.

### Defaults at the start of a run

| Step | Default before this feature | Default after this feature |
|------|-----------------------------|----------------------------|
| Break step with a unique id | `no_break` | `no_break` (no change) |
| Step of any other type with a step id (Action, Command, Loop, If, WaitForImage, and other types) | no entry | `not_executed` |
| Id that names a Break and a step of another type | no entry | `not_executed` |
| Step with an empty step id | no entry | no entry (no change) |
| `stepRef` that names no step of the sequence | no entry | no entry (no change) |

The walk covers the root steps, each Loop `Body`, each If `Body`, and each If `ElseBody`, at each depth.

### State transitions

```text
start of run ──► default (no_break | not_executed)
step runs    ──► recorded outcome (success | failed | skipped | break | no_break | restarted | not_executed | quiz or WaitForStill state)
later iteration does not reach the step ──► recorded outcome stays
```

### Read rule (`commandOutcome` leaf)

| Map entry for `stepRef` | Leaf result |
|-------------------------|-------------|
| Entry exists | `StepOutcomeStates.Matches(entry, expectedState)`, then `negate` |
| Entry is `not_executed` | false for each allowed `expectedState`; true when `negate` is true |
| No entry | error `CommandOutcomeUnavailable` (no change) |

## New constant

- `StepOutcomeStates.NotExecuted = "not_executed"`. It is not in `StepOutcomeStates.All`, so it is not an allowed `expectedState`. The save validation does not change.
