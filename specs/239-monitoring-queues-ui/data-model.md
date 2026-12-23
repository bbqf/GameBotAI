# Data Model: Clearer Monitor and Queues pages, and tabs that always open their main view

Nothing in this feature is saved to disk. All data is in memory or in the address of the page.

## 1. QueueFiring (service, on `QueueRunHandle`)

The firing group that the run loop handles now. File: `src/GameBot.Service/Services/QueueExecution/QueueFiring.cs`.

| Field | Type | Meaning |
|---|---|---|
| `Step` | `QueueLoopStep` | The step of the loop that fires the group (section 2) |
| `SequenceId` | `string` | The main sequence of the group |
| `EntryKey` | `string?` | The plan key, for a template entry |
| `Booking` | `InFlightBooking?` | The booking, for a group that came from a register |
| `State` | `QueueFiringState` | `Preparing`, `Running`, or `Done` |

**State changes** (members of `QueueRunHandle`; none of them raises `Changed`):

| Call | Change | Where |
|---|---|---|
| `BeginFiring(QueueFiring)` | → `Preparing` | First line of `FireGroupAsync`, before the pause gate; and at the start of a daily retry |
| `MarkFiringRunning()` | `Preparing` → `Running` | Directly before `RunOneSequenceAsync` of the main sequence |
| `CompleteFiring()` | → `Done` | First line of `RunEveryStepPassAsync` (each site marks its entry before this call), and before each `return null` or `continue` of a held group |
| `ClearFiring()` | → none | After the at-queue-start pass, and at the end of each loop iteration, before `if (replanRequested && !held) continue;` |

All four calls do nothing when there is no marker (except `BeginFiring`). The property `Firing` returns the current value, or null. One lock or a volatile reference to an immutable record protects it.

## 2. QueueLoopStep

The values are in the order of one loop iteration.

| Value | Source of the items | Order in the step |
|---|---|---|
| `AtQueueStart` | At-queue-start entries of the plan | Plan order |
| `NextCycleStart` | In flight, then `PendingNextCycleStart` | Queue order |
| `TimeOfDay` | Time-of-day entries that are due | Plan order |
| `DailyRetry` | Armed retries that are due | Order of `DueDailyRetries` |
| `Relative` | Relative entries that are due and did not fire | Plan order |
| `LiveSchedule` | In flight, then the due entries of `PendingLiveSchedules` | Order of the register |
| `RunNext` | In flight, then `SnapshotRunNext()` | Register order |
| `SelfTimer` | In flight, then the due entries of `SnapshotPendingTimerFirings()` | In flight: list order. Register: reverse order |
| `OncePerRun` | `RemainingOncePerRun()` | Plan order |
| `RunNextInPass` | As `RunNext`, for a drain inside the once-per-run pass | Register order |
| `OncePerRunBooking` | In flight, then `PendingOncePerRun` | Queue order |

## 3. Rules of the "Up next" projection

File: `src/GameBot.Service/Services/QueueExecution/QueueUpcomingBuilder.cs` (new; `QueueMonitorService` calls it).

**P-1 Exclusion.** When the marker has the state `Running`, the projection leaves out the item of this group:

- A booking: the in-flight booking that is the same object as `Booking`.
- A once-per-run entry, an at-queue-start entry, or a relative entry: the entry with `EntryKey`.
- A daily entry: its due run. The item shows the time of the next day.
- A daily retry: the retry of this entry. The normal item of the next day stays.

In the state `Preparing` nothing is left out, thus the prepared run shows first. In the state `Done` the registers are already correct.

With no marker, the first once-per-run entry with the current sequence ID is left out (old rule).

**P-2 Pass.** Each due item gets a pass. Pass 0 is the rest of this iteration. Pass 1 is the next iteration.

- No marker: all items have pass 0.
- An item of a step after the current step has pass 0. An item of an earlier step has pass 1.
- A template entry of the current step has pass 0 when its plan index is larger than the index of the marker entry. The marker entry has pass 0 in the state `Preparing`. All other entries of the step have pass 1.
- The current step `NextCycleStart`, `LiveSchedule`, `RunNext`: the register items have pass 0. `DailyRetry`: the other due retries have pass 0.
- The current step `SelfTimer` and `OncePerRunBooking`: the in-flight items have pass 0. The register items have pass 1.
- The current step `RunNextInPass` counts as `OncePerRun`: all once-per-run entries that did not run in this cycle have pass 0.
- Once-per-run entries that belong to the next cycle have pass 1 when the current step is `OncePerRun`, `RunNextInPass`, or `OncePerRunBooking`. They belong to the next cycle when all entries of this cycle ran, or when the last one runs now.

**P-3 Order.** Sort by pass, then by step, then by the order in the step. One exception is the place of the run-next requests:

| Current step | Place of the run-next requests |
|---|---|
| None, or a step before `SelfTimer` | By the step `RunNext` |
| `SelfTimer` | After the first once-per-run entry of pass 0. If there is none: pass 1 |
| `OncePerRun` in the state `Preparing` | After the prepared entry |
| `OncePerRun` in a different state, `RunNextInPass` | Before all other items |
| `OncePerRunBooking` | Pass 1 |

**P-4 Later items.** Timed items with a later time come after all due items, by time. Then the "before each run" entries, and then the "after every step" entries, one time each, in template order (no change).

**P-5 Next cycle.** This rule applies to a cycling queue. When the last once-per-run entry of the cycle runs, the projection shows all once-per-run entries of the next cycle.

**P-6 Bookings that never run.** This rule applies to a queue that does not cycle. The items of `PendingOncePerRun` do not show when the once-per-run pass is done. They also do not show when the current step is `OncePerRunBooking`.

**P-7 Cancelled bookings.** An in-flight once-per-run booking with a cancel mark does not show (`QueueRunHandle.IsInFlightCancelled(id)`).

**P-8 Duplicates.** Read the registers first and the in-flight list second. A booking with the same ID (or, for a live schedule, the same sequence and time) shows one time.

**P-9 At queue start.** While the current step is `AtQueueStart`, the at-queue-start entries that did not run show first. Without this step they do not show (no change).

**P-10 Start anchor.** When `handle.RunStartedAt` has the default value, the fallback schedule uses the current time as the anchor.

### Item values

| Source | `ScheduleKind` | `Reason` | `ExpectedAt` | `RelativeLabel` |
|---|---|---|---|---|
| Daily retry | `TimerTimeOfDay` | `At HH:mm, retry` | Due time of the retry | `due` when due |
| Next-cycle-start booking | `SelfReschedule` | `Rescheduled by a sequence` | null | `next cycle` |
| Held at-queue-start entry (ID prefix `at-queue-start:`) | `AtQueueStart` | `At queue start` | null | `due` |
| Once-per-run booking | `SelfReschedule` | `Rescheduled by a sequence` | null | `end of cycle` |
| At-queue-start entry | `AtQueueStart` | `At queue start` | null | `next`, then `up next` |
| Live schedule or self-reschedule timer that is due | No change | No change | Booked time | `due` |

All other values do not change. The label `waiting` goes to the first timed item only when nothing is due.

## 4. New API fields

| Response | Field | Type | Rule |
|---|---|---|---|
| `QueueMonitorResponse` | `hasDueWork` | `bool` | See research R-004. `false` when the queue does not run |
| `QueueMonitorResponse` | `sessionId` | `string?` | The session of the run when the session manager knows it, else null |
| `QueueResponse` (list) | `failurePolicyPaused` | `bool?` | Set for a live run only. Absent in other cases |

`hasDueWork` is `true` when one of these conditions agrees:

- The run did not publish its schedule yet.
- A real sequence runs (an item of the kind `IdlePause` is not a sequence).
- `Firing` is not null.
- A main item is due, or a once-per-run entry still has to run in this run.
- A standalone "after every step" pass is pending. The plan then has "after every step" entries and no once-per-run entry. The queue also cycles, or its pass is not done.

## 5. Queue status in the UI

Input: `QueueStatusInput = Pick<QueueDto, 'status' | 'operatorPause' | 'failurePolicyPaused' | 'deviceLiveness'>` and the monitor (or none). The function `queueStatusInput(detail, health)` makes this input for the detail pages: `failurePolicyPaused` is `health.pauseKind === 'failurePolicy'`, and `deviceLiveness` is `health.deviceLiveness.state`.

The first rule that agrees gives the values:

| # | Condition | Chip | Activity |
|---|---|---|---|
| 1 | The status is not `Running` | Stopped (or Unknown, as now) | `Stopped` |
| 2 | `failurePolicyPaused` | Paused | `Paused after failures` |
| 3 | Operator pause `paused` | Paused | `Paused` |
| 4 | Operator pause `pausing` | Pausing | `Pausing` |
| 5 | No monitor data | Running | `Running` |
| 6 | A real sequence runs | Running | `Running: <name>` |
| 7 | `hasDueWork` is not `false`, and not live | Running | `Waiting for the device` |
| 8 | `hasDueWork` is not `false` | Running | As now (next time, nothing scheduled, or `Waiting`) |
| 9 | Other cases | Idle | As now |

An item of the kind `IdlePause` is not a real sequence. The mark "Not live" shows for each started queue with `deviceLiveness = 'not_live'`, in all rows of the table except row 1.

**Filter**: `running` → chip Running. `idle` → chip Idle. `paused` → chip Paused or Pausing. `stopped` → chip Stopped.

## 6. Text of an emulator on the Monitor page

`sessionActivity(session, queue, monitor)`. The first rule that agrees gives the text:

1. `currentSequenceName` is set → this name.
2. `ownerQueueId` is null → `No queue`.
3. No data of the queue → `—`.
4. The monitor has a real current sequence → its name.
5. Other cases → `buildQueueActivity(queue, monitor)`.

`queueNameLine(session)` gives `ownerQueueName` when the title does not contain it, else null.

## 7. Navigation

| Item | Type | Meaning |
|---|---|---|
| `NavigationPosition.sessionId` | `string?` | The open session of the Monitor area. The key is absent when there is none |
| `navKey` | `number` | The React key of the area content. Each click on a navigation control raises it |
| `linkedItem` | `{ tab, create, id } \| null` | The item that the address named at the start. The first navigation sets it to null |
| `openQueueId` | `string \| null` | The queue that the desktop Queues page opens at its mount, one time |

**Item parameters of the address**: `queue`, `entry`, `session`, `fromQueue`, `gameId`, `instanceIndex`, `create`, `id`. A navigation control removes all of them from the new address.

**LeaveGuard**: `{ isBlocking(): boolean; ask(proceed: () => void): void }`.
