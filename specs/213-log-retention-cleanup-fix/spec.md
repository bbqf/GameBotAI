# Feature Specification: Execution Log Retention Cleanup Fix

**Feature Branch**: `213-log-retention-cleanup-fix`  
**Created**: 2026-12-01  
**Status**: Implemented  
**Input**: User description: "Fix execution log retention cleanup so old logs do not pile up, and stop integration tests from leaving data folders in Temp."

## Background

The execution log cleanup runs at service start and then each `CleanupIntervalMinutes`. It deletes an entry only when the end date that is stored in the entry (`RetentionExpiresUtc`) is in the past. The service writes this end date when it writes the entry:

- When retention is off at write time, the end date is the maximum date. The cleanup never deletes these entries, also after the operator sets retention on again.
- When the operator makes the retention period shorter, the change applies only to new entries. Old entries keep their later end date.

Also, the cleanup never deletes broken entry files or leftover temporary files. When a file delete fails, the cleanup removes the entry from its list and counts it as deleted, but the file stays on disk.

The integration tests make a new data folder in the system temp folder for each test and never delete it. On one developer PC, 56,769 folders had collected.

## Clarifications

### Session 2026-12-01

- Q: Does the cleanup delete an old child entry when its root entry is still "running"? → A: Yes. Each entry is checked by its own age. Only an entry whose own status is "running" is kept. (Rationale: the minimum retention is 1 day and queue roots rotate each 24 hours, so a live run never needs children older than the period.)
- Q: Does the returned delete count include broken `.json` and `.tmp` files? → A: No. The count is only for entries. When the cleanup deletes one or more stray files, the service writes one information line with that count. (Rationale: the count in the service log stays the same as the number of log entries removed from the list.)
- Q: What is a broken `.json` file? → A: A `.json` file in the log folder that is not an entry in the log list (the load step could not read it). (Rationale: all writes and the cleanup use the same lock, so every readable file is in the list; analyze F1.)
- Q: Which time of a test data folder decides its age? → A: The creation time. (Rationale: the files in the folder change while a test runs; analyze U2.)
- Q: Are the temp folders of the unit tests and contract tests in scope? → A: No. Only the integration test helper (`%TEMP%\GameBotTests`) is in scope. (Rationale: each of those helpers is different; analyze C3.)
- Q: How many warnings does the cleanup write when deletes fail? → A: One warning for each cycle that has one or more failed deletes. The warning gives the number of failed files and the first error. (Rationale: a locked file must not write a warning for each file each 30 minutes.)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Retention applies to all old logs (Priority: P1)

An operator sets the retention policy (on, N days). After the next cleanup cycle, the data folder holds no execution log that is older than N days. This is true for logs that the service wrote while retention was off, and for logs that the service wrote while the retention period was longer.

**Why this priority**: This is the cause of the old logs that stay on disk. It fills the disk and makes the log list slow.

**Independent Test**: Put entries on disk with old timestamps and with a stored end date of the maximum date or of a far future date. Set the policy on with a short period. Run one cleanup cycle. Make sure that the old entries are gone and the new entries stay.

**Acceptance Scenarios**:

1. **Given** an entry that is 10 days old with the maximum stored end date (written while retention was off), **When** retention is on with 7 days and a cleanup cycle runs, **Then** the cleanup deletes the entry file and removes the entry from the log list.
2. **Given** an entry that is 10 days old with a stored end date 20 days after its timestamp (written with a 30-day period), **When** the operator sets the period to 7 days and a cleanup cycle runs, **Then** the cleanup deletes the entry.
3. **Given** an entry that is 2 days old with a stored end date in the past, **When** retention is on with 7 days and a cleanup cycle runs, **Then** the entry stays.
4. **Given** retention is off, **When** a cleanup cycle runs, **Then** the cleanup deletes no entry and no file.

---

### User Story 2 - No stale files stay in the log folder (Priority: P2)

Broken entry files and leftover temporary files in the execution log folder do not stay for ever. The cleanup deletes them when they are older than the retention period.

**Why this priority**: These files are rare, but nothing else removes them.

**Independent Test**: Put a broken `.json` file and a `.tmp` file with an old last-write time into the log folder. Run one cleanup cycle. Make sure that both are gone. Put the same files with a new last-write time. Make sure that they stay.

**Acceptance Scenarios**:

1. **Given** a broken `.json` file in the log folder with a last-write time older than the retention period, **When** a cleanup cycle runs, **Then** the cleanup deletes the file.
2. **Given** a `.tmp` file in the log folder with a last-write time older than the retention period, **When** a cleanup cycle runs, **Then** the cleanup deletes the file.
3. **Given** a broken `.json` file or a `.tmp` file with a last-write time in the retention period, **When** a cleanup cycle runs, **Then** the file stays.

---

### User Story 3 - A failed delete is tried again (Priority: P2)

When the cleanup cannot delete an expired entry file (for example, another process locks it), the entry stays in the log list, the cleanup does not count it, and the service writes a warning. The next cycle tries again.

**Why this priority**: The current code hides the failure, and the count in the service log is wrong.

**Independent Test**: Lock an expired entry file, run a cycle, and make sure that the entry stays in the list and the count is 0. Unlock it, run a cycle, and make sure that the entry is gone.

**Acceptance Scenarios**:

1. **Given** one or more expired entries whose file deletes fail, **When** a cleanup cycle runs, **Then** the entries stay in the log list, the returned count does not include them, and the service writes one warning for that cycle.
2. **Given** the same entry after the lock is gone, **When** the next cleanup cycle runs, **Then** the cleanup deletes the entry.

---

### User Story 4 - Integration tests do not fill the temp folder (Priority: P3)

A developer runs the integration tests many times. The `GameBotTests` folder in the system temp folder does not grow without limit.

**Why this priority**: It affects only developer PCs and CI agents, not operators.

**Independent Test**: Put an old folder into `%TEMP%\GameBotTests`, run the integration tests, and make sure that the old folder is gone and that the folders of this test run are gone after the run.

**Acceptance Scenarios**:

1. **Given** folders in `%TEMP%\GameBotTests` that are older than 1 day, **When** a test asks for a new data folder, **Then** the helper deletes the old folders first.
2. **Given** a test run that made data folders and then stopped, **When** a new test process asks for a data folder, **Then** the folders of the stopped process are deleted.
3. **Given** a folder that another test process uses now (newer than 1 day), **When** a test in a different process asks for a new data folder, **Then** that folder stays.

### Edge Cases

- An entry with status "running" is never deleted, also when its timestamp is old. A run that is still open must keep its root entry.
- An entry with a timestamp in the future (clock change) is not deleted.
- A file delete that fails because the file is already gone counts as a delete: the file is not on disk, so the entry is removed from the list.
- A broken file or `.tmp` file that the cleanup cannot delete stays, and the cleanup writes a warning. It does not stop the cycle.
- A `.tmp` file that a write makes at the same time is new, so it stays (its last-write time is in the retention period).
- The API and JSON field `RetentionExpiresUtc` stays. The service still writes it, so old clients and old files work as before.
- A test data folder that is locked (an open file) at cleanup is skipped with no error.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: When the retention policy is on, the cleanup MUST delete each execution log entry whose `TimestampUtc` plus the current `RetentionDays` is not later than the cleanup time, except entries with status "running".
- **FR-002**: The cleanup MUST NOT use the stored `RetentionExpiresUtc` value to decide if it deletes an entry.
- **FR-003**: When the retention policy is off, the cleanup MUST delete no entry and no file.
- **FR-004**: When the retention policy is on, the cleanup MUST delete each broken `.json` file in the execution log folder when the file's last-write time plus `RetentionDays` is not later than the cleanup time.
- **FR-005**: When the retention policy is on, the cleanup MUST delete each `.tmp` file in the execution log folder when the file's last-write time plus `RetentionDays` is not later than the cleanup time.
- **FR-006**: When the delete of an expired entry file fails, the cleanup MUST keep the entry in the log list, MUST NOT count it in the returned count, and MUST write a warning to the service log. The cleanup MUST write at most one such warning for each cycle; the warning MUST give the number of failed files and the first error. The next cycle MUST try again.
- **FR-006a**: The cleanup MUST check each entry by its own age. An old child entry is deleted also when its root entry has status "running".
- **FR-006b**: The returned delete count MUST include only entries. When the cleanup deletes one or more broken `.json` or `.tmp` files in a cycle, the service MUST write one information line with that number.
- **FR-007**: The service MUST keep the `RetentionExpiresUtc` field in the entry JSON and in the API with no change to its format.
- **FR-008**: The integration test helper that makes a data folder MUST delete folders in `%TEMP%\GameBotTests` whose creation time is older than 1 day before it makes a new folder.
- **FR-009**: The integration test helper MUST record the owner process of each data folder. At its first call in a process, it MUST delete the data folders whose owner process stopped. It MUST NOT do work when the test process stops, because that work can stop the coverage collector from writing its data.
- **FR-010**: Unit and integration tests MUST cover: an entry written while retention was off and deleted after retention is on; a shorter `RetentionDays` that applies to old entries; broken `.json` and `.tmp` files deleted and kept by age; a failed delete that keeps the entry; a "running" entry that stays; retention off deletes nothing.

### Key Entities

- **Broken entry file**: a `.json` file in the execution log folder that is not an entry in the log list, because the service could not read it when it loaded the list.
- **Execution log entry**: one file `<data>\execution-logs\<id>.json`. Important fields: `Id`, `TimestampUtc`, `FinalStatus`, `RetentionExpiresUtc` (kept, not used for the delete decision).
- **Retention policy**: `Enabled`, `RetentionDays` (at least 1), `CleanupIntervalMinutes`. Stored in `<data>\config\execution-log-policy.json`.
- **Test data folder**: `%TEMP%\GameBotTests\<guid>`, one for each integration test.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: After one cleanup cycle with retention on and N days, 0 entries that are older than N days and not "running" stay in the log folder.
- **SC-002**: After one cleanup cycle, 0 broken `.json` files and 0 `.tmp` files older than N days stay in the log folder.
- **SC-003**: The count of deleted entries in the service log is the same as the number of entry files that the cleanup really deleted.
- **SC-004**: After a full integration test run, `%TEMP%\GameBotTests` holds 0 folders that are older than 1 day and 0 folders from that run.

## Assumptions

- "Old" means the time after the entry's `TimestampUtc`. For an entry that the service writes again (finalize, rotation close), `TimestampUtc` is the time of the last write, as the current code sets it.
- Entries with status "running" are kept, because the start sweep closes abandoned "running" entries at service start (feature 198). After that they get a normal status and normal retention.
- 1 day is a safe age limit for leftover test folders: no test run takes that long, and parallel test processes on the same PC use newer folders.
- The cleanup interval and the API for the retention policy do not change.
- Out of scope: the unit tests and the contract tests also leave folders in the system temp folder (for example `%TEMP%\GameBot.UnitTests`, 2,806 folders, and about 30 other `%TEMP%\GameBot*` folders). This feature changes only the integration test helper. A later feature can fix the other helpers.
- The web UI does not change.
