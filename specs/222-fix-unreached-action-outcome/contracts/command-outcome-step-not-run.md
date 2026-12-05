# Contract: commandOutcome reference to a step that did not run

**Feature**: 222-fix-unreached-action-outcome | **Issue**: #450 | **Iterates**: feature 117

## Scope

- Save: `POST /api/sequences` (with and without `dryRun: true`), `PUT` and `PATCH /api/sequences/{id}`. No change.
- Run: `POST /api/sequences/{sequenceId}/execute`, and each queue run of a sequence. Changed as below.
- Step-through: `POST /api/step-through`, `POST /api/step-through/{id}/restart`, and the state that `GET /api/step-through/{id}` returns. The `outcomes` map holds the defaults. Changed as below.
- OpenAPI: the description of `CommandOutcomeCondition` and of its property `stepRef`. Changed as below.

## Run rule

| Case | Before | After |
|------|--------|-------|
| `stepRef` names a step that ran | its recorded outcome | same (no change) |
| `stepRef` names a Break that did not run | `no_break` | `no_break` (no change) |
| `stepRef` names a step that is not a Break and that did not run (a Break ended the loop iteration first, an If branch did not run, a Loop with zero iterations) | fails: "Step '<step>' commandOutcome reference '<ref>' is unavailable" | `not_executed`: the leaf is false for each `expectedState`; true with `negate: true` |
| `stepRef` names a step that ran in an earlier iteration and that a later iteration did not reach | outcome of the last run | same (no change) |
| `stepRef` is empty or names no step in the sequence | fails, as above | fails, as above (no change) |

The rule applies in each condition position (step guard, Loop guard, If condition, Break condition, `while`/`repeatUntil` condition) and in each child of an `all`/`any`/`none` composite at each depth.

### Example (issue #450, shortened)

```json
{ "type": "any", "negate": true, "children": [
  { "type": "commandOutcome", "stepRef": "ret-ok-1", "expectedState": "success" },
  { "type": "commandOutcome", "stepRef": "ret-ok-2", "expectedState": "success" } ] }
```

`ret-ok-1` did not run (a Break ended its iteration first) and reads `not_executed`. `ret-ok-2` ran and was `skipped`. Both leaves are false, so `any` is false and the negated node is true. There is no error.

## Step-through state

After a start or a restart, `outcomes` holds `no_break` for each Break and `not_executed` for each other step with a step id. A step that runs writes its outcome over the default. `PUT /api/step-through/{id}/values` works as before: a value replaces the entry, and an empty value removes it.

## OpenAPI text

The `CommandOutcomeCondition` description and the `stepRef` description MUST tell that a reference to a step that did not run evaluates as `not_executed`, which matches no `expectedState`. The text MUST tell that only a `stepRef` that names no step of the sequence fails the run with the "reference is not available" error.
