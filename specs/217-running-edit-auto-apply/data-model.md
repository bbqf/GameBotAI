# Data Model: Running queue edits save at once and apply automatically (217)

All new state is in memory, on the run handle. Nothing new is persisted. A restart ends the run, and the state with it.

## AutoApplyRequest (on `QueueRunHandle`)

| Field | Type | Rule |
|---|---|---|
| `AutoApplyRequested` | bool | True from a template save until the apply takes the request. |
| `AutoApplyRequestedAt` | DateTimeOffset? | Local clock time of the first request that is not taken yet. |

Operations (all under one lock `_autoApplyLock`):

- `RequestAutoApply(at)`: sets the flag. Keeps the first time when the flag is already set.
- `TakeAutoApplyRequest()`: returns true and clears the flag when it was set.
- `PutBackAutoApplyRequest(at)`: sets the flag again (apply lock busy, R-006).

## AutoApplyResult (on `QueueRunHandle.LastAutoApply`)

| Field | Type | Rule |
|---|---|---|
| `At` | DateTimeOffset | Local clock time of the end of the apply. |
| `State` | `AutoApplyState` | `Applied`, `NothingToApply`, `NeedsUpgrade`, `Failed`. |
| `AppliedCount` | int | Number of applied differences. 0 for all states except `Applied`. |
| `Errors` | string list | Error texts for `Failed`. Empty for the other states. |

State transitions of one request:

```text
saved ──► requested ──(safe point)──► apply
                                     ├─ no differences ───────► NothingToApply
                                     ├─ template needs upgrade ► NeedsUpgrade   (queue unchanged)
                                     ├─ check fails ──────────► Failed          (queue unchanged, FR-012)
                                     ├─ apply lock busy ──────► requested again (R-006)
                                     └─ swap done ────────────► Applied         (plan version + 1)
```

## AutoApplyCaller (enum, for the log)

`RunLoopGate`, `OperatorPaused`, `PolicyPaused`.

## Client: TemplateSaveState (web UI)

| Field | Type | Rule |
|---|---|---|
| `status` | `'idle' \| 'waiting' \| 'saving' \| 'saved' \| 'error'` | `waiting`: a typing delay runs. |
| `error` | string \| undefined | The text of the last failed save, or of a field check. |

## Client: notice state (from `autoApply` of the diff response)

| Server data | Notice text |
|---|---|
| `autoApply.pending = true`, differences > 0 | "Changes apply after the current sequence." (when a sequence runs) or "Changes apply now." |
| `lastResult.state = applied`, `at` less than 10 s ago, no difference waits | "N change(s) applied to the running queue." |
| `needsUpgrade = true` | Current upgrade text and "Review changes" (unchanged). |
| `lastResult.state = failed`, a difference waits | "The changes could not be applied: <error>." and "Review changes". |
