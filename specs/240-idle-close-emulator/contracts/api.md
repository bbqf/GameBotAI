# API contract: Close the emulator during a long idle time

All routes use the current authentication of the service. The Swagger tag is "Emulators".

## GET /api/emulators/idle-close

Gives the close limit.

**200**

```json
{
  "idleCloseMinutes": 20,
  "defaultMinutes": 20,
  "minMinutes": 0,
  "maxMinutes": 1440
}
```

Description for Swagger: "The close limit in minutes. It applies to queues with "pause when idle" on. When such a
queue goes idle and its next task is more than this time away, GameBot closes its emulator. GameBot starts the emulator again when the
task is due. The value 0 turns the function off."

## PUT /api/emulators/idle-close

Changes the close limit. The next idle pause of each queue uses the new value. A current idle pause does not change.

**Request**

```json
{ "idleCloseMinutes": 45 }
```

**200**: the same body as `GET`, with the new value.

**400**: the body is missing, or the value is missing, not a whole number, or not in the range. The stored value does
not change.

```json
{
  "status": 400,
  "title": "validation_error",
  "detail": "idleCloseMinutes must be a whole number from 0 to 1440. The value 0 turns the function off.",
  "fixSteps": [],
  "fields": { "idleCloseMinutes": "Use a whole number from 0 to 1440." }
}
```

| Request value | Answer |
|---|---|
| `0`, `1`, `20`, `1440` | 200 |
| `-5`, `1441` | 400 |
| `20.5`, `"20"`, `"abc"`, `null`, `true` | 400 |
| `{}` or no body | 400 |

The literal segment `idle-close` wins over the route `/api/emulators/{key}`. An instance key always has a colon, so no
key can be the same as this segment.

## GET /api/queues/{id}: new field in `health`

```json
{
  "health": {
    "paused": true,
    "pauseKind": "idle",
    "pauseReason": "idle pause: resumes at 15:30",
    "emulatorClosed": true
  }
}
```

| Case | `paused` | `pauseKind` | `emulatorClosed` | `deviceLiveness.state` |
|---|---|---|---|---|
| Usual idle pause | true | `idle` | false | as now |
| Idle close | true | `idle` | true | `unknown` |
| Idle close with an operator pause | true | `operator` | true | `unknown` |
| The emulator did not start, tasks wait | false | null | true | `not_live` (`transport_not_ready`) |
| A task runs | false | null | false | as now |

`emulatorClosed` is always in the `health` block. Its description: "True when GameBot closed the emulator of this queue
for a long idle time and the emulator is not ready again."

## GET /api/queues/{id}/monitor

New field: `deviceLiveness`, with the value `live`, `not_live`, or null. The value null means that the queue does not run,
that it has no report, or that the state is unknown. The field is always present. It has the same values as
`deviceLiveness` in the queue list.

| Case | `current.scheduleKind` | `deviceLiveness` |
|---|---|---|
| Idle close | `IdlePause` | null |
| The emulator did not start, tasks wait | no `IdlePause` item | `not_live` |
| A task runs | as now | `live` |

During an idle close, `current.scheduleKind` is `IdlePause` with the resume time, as
for a usual idle pause. `sessionId` is null, because the run has no session.

## Not changed

- `/api/config` and `/api/config/files` do not contain the close limit.
- The web UI has no call to `/api/emulators/idle-close`.
