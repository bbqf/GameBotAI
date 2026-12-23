# Contract: API fields

All changes add fields. No field is removed, and no value of a current field changes its meaning.

## A-01: `GET /api/queues/{id}/monitor`

New fields:

```json
{
  "running": true,
  "hasDueWork": true,
  "sessionId": "3f0c…",
  "current": { "sequenceId": "ensure-city", "scheduleKind": "BeforeEachRun" },
  "upcoming": [
    { "sequenceId": "collect-gold", "scheduleKind": "SelfReschedule", "relativeLabel": "due", "order": 0 },
    { "sequenceId": "arena", "scheduleKind": "TimerTimeOfDay", "expectedAt": "2026-12-23T14:30:00+01:00", "order": 1 },
    { "sequenceId": "ensure-city", "scheduleKind": "BeforeEachRun", "order": 2 }
  ]
}
```

- **A-01a**: `hasDueWork` is always present. It is `false` for a queue that does not run.
- **A-01b**: `sessionId` is always present. It is null when the queue does not run, when the run has no session, or when the session manager does not know the session.
- **A-01c**: `upcoming` follows the rules P-1 to P-10 of [data-model.md](../data-model.md). `scheduleKind` has no new value.
- **A-01d**: The Swagger example of the operation shows both new fields.

## A-02: `GET /api/queues`

- **A-02a**: `failurePolicyPaused` is `true` or `false` for a queue with a live run. It is absent for all other queues.
- **A-02b**: `status` does not get a new value. An idle queue has `status: "Running"`.

## A-03: `POST /api/queues/{id}/resume`

No change. One call ends one pause, the operator pause first.
