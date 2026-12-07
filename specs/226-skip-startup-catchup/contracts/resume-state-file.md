# Contract: Resume State File

**Path**: `<data>/queue-resume-state/<queueId>.json`
**Writer**: the queue run loop of `QueueExecutionService` (through `QueueResumeStateWriter`)
**Reader**: the same run loop, only in `QueueStartMode.Resume`
**Encoding**: UTF-8, no BOM, camelCase names, enum values as camelCase strings, indented

## Example

```json
{
  "schemaVersion": 1,
  "queueId": "q-farm-01",
  "templateId": "t-daily",
  "savedAt": "2026-12-07T10:02:11+01:00",
  "runStartedAt": "2026-12-07T06:00:03+01:00",
  "oncePerRunPassDone": true,
  "entries": [
    {
      "key": "e-collect",
      "scheduleSignature": "Timer|08:00:00|",
      "timeOfDayFiredOn": "2026-12-07",
      "dailyRetryDueAt": null,
      "dailyRetryAttempt": null,
      "relativeFired": false,
      "oncePerRunDoneThisCycle": false,
      "ranThisRun": false
    }
  ],
  "timerFirings": [
    {
      "id": "b-17",
      "sequenceId": "s-mine",
      "option": "timer",
      "fireAt": "2026-12-07T14:00:00+01:00",
      "entryKey": "e-mine",
      "postponement": null
    }
  ],
  "oncePerRunFirings": [],
  "nextCycleStartFirings": [],
  "everyStepInjections": [],
  "liveSchedules": [
    { "sequenceId": "s-check", "fireAt": "2026-12-07T11:30:00+01:00" }
  ],
  "runNextRequests": []
}
```

## Rules

1. A writer writes `<queueId>.json.tmp` first. Then it replaces `<queueId>.json` in one move. A crash never leaves a half-written `<queueId>.json`.
2. A reader that cannot parse the file, or finds `schemaVersion` not equal to 1, or a different `queueId` or `templateId`, treats the file as not compatible. It does not throw. It logs event 7312 and the run uses the fallback.
3. Unknown members are ignored. A missing list reads as empty.
4. An item with a missing required member is dropped. The other items stay.
5. The store rejects a queue ID that is not safe as a file name, with the same rule as `FileSequenceRunStatisticsStore`.
6. A leftover `<queueId>.json.tmp` is ignored by the reader and overwritten by the next write.
7. The backup of the data folder includes this folder, because the backup copies the full data root.
