# Data Model: Close the emulator during a long idle time

**Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md)

## 1. Close limit (stored)

File `<data>\emulators\idle-close.json`:

```json
{
  "idleCloseMinutes": 45,
  "updatedAtUtc": "2026-12-30T14:00:00+00:00"
}
```

| Field | Type | Rule |
|---|---|---|
| `idleCloseMinutes` | whole number | 0 to 1440. Default 20. 0 turns the function off |
| `updatedAtUtc` | time | Set at each save |

- No file exists before the first save. The value is then 20.
- A damaged file, or a value out of the range, gives 20. The next save writes a correct file.
- `IdleCloseSettings` has the constants `DefaultMinutes`, `MinMinutes`, and `MaxMinutes`, and the function
  `IsValid(int)`.

## 2. Idle close register (in memory, on `QueueRunHandle`)

| Member | Type | Meaning |
|---|---|---|
| `IdleClosedAt` | time or null | When GameBot closed the emulator. Null when no idle close is active |
| `IdleCloseGap` | duration or null | The gap at the time of the close. The log events use it |
| `NextIdleStartAt` | time or null | When the next group of tries is permitted. Null before the first failed group |
| `IdleStartAlertSent` | yes or no | The "recovery failed" alert went out for this idle close |
| `IsEmulatorIdleClosed` | yes or no | True when `IdleClosedAt` has a value |

Rules:

- One lock protects all members. The run loop writes them. The watch, the watchdog, and the API read them.
- `EnterIdleClose` sets the time and the gap, and clears the other members.
- `ClearIdleClose` clears all members.
- `TryClaimIdleStartAlert` returns true one time for each idle close.
- The register belongs to the run. The resume state does not contain it.

## 3. States of a run with an idle close

| State | `IsEmulatorIdleClosed` | Idle pause shown | Session | Device state |
|---|---|---|---|---|
| Open | no | no | yes | as now |
| Usual idle pause | no | yes | yes | as now |
| Closing | yes | yes | yes, until the stop ends | last known |
| Closed | yes | yes | no | `unknown` |
| Closed, operator pause | yes | no (operator pause) | no | `unknown` |
| Starting | yes | no | no | `unknown` or `not_live` |
| Start failed, tasks wait | yes | no | no | `not_live`, `transport_not_ready` |

| From | To | Cause |
|---|---|---|
| Open | Usual idle pause | The gap is more than the idle threshold, and a close is not permitted |
| Open | Closing | The gap is more than the close limit, and a close is permitted (research R-003) |
| Closing | Closed | The instance is stopped |
| Closing | Usual idle pause | The stop failed |
| Closed | Closed, operator pause | The operator asked for a pause |
| Closed, operator pause | Closed | The operator resumed the queue, and no task is due |
| Closed | Starting | A task is due |
| Starting | Open | The emulator is ready, and the session is bound |
| Starting | Start failed, tasks wait | All tries of the group failed |
| Start failed, tasks wait | Starting | 10 minutes passed |
| Start failed, tasks wait | Closed | A template change removed all due tasks |
| Each state | Run ended | The queue stopped. The emulator stays as it is |

## 4. Log events (service log)

| Event | Level | Text |
|---|---|---|
| 1180 | Information | Queue {QueueId} is idle. The next task is in {GapMinutes} minutes. GameBot closed emulator {Instance}. |
| 1181 | Warning | Queue {QueueId}: GameBot could not close emulator {Instance} for a gap of {GapMinutes} minutes. The queue does the usual idle pause. |
| 1182 | Information | Queue {QueueId}: a task is due. GameBot started emulator {Instance}. The gap was {GapMinutes} minutes. |
| 1183 | Warning | Queue {QueueId}: emulator {Instance} did not start after {Attempts} tries: {Reason}. The gap was {GapMinutes} minutes. The due tasks wait. The next try is at {NextTryAt}. |
| 1184 | Information | The close limit changed from {OldMinutes} to {NewMinutes} minutes. |
| 7208 | Debug | Queue {queueId} device {serial}: GameBot closed the emulator for the idle time. The watchdog does not restart the run. |

## 5. API fields

| Contract | Field | Type |
|---|---|---|
| `QueueHealthResponse` | `emulatorClosed` | yes or no. True from the close until the emulator is ready again |
| `QueueMonitorResponse` | `deviceLiveness` | `live`, `not_live`, or null (research R-014) |
| `IdleCloseResult` (new) | `idleCloseMinutes`, `defaultMinutes`, `minMinutes`, `maxMinutes` | whole numbers |
| `SaveIdleCloseRequest` (new) | `idleCloseMinutes` | JSON value. The service checks that it is a whole number |
