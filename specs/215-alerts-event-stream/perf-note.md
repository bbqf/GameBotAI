# Performance note: alert event stream (feature 215)

Task T046. All values come from a Release build on the development PC.

## Query time (T011)

The test data is 10,000 events in the store.

| Query | Median time |
|-------|-------------|
| Default (no filter, sort by time, page 1) | 0.011 ms |
| 5 filters and a sort by queue | 5.843 ms |

Both values are far below the goal of 200 ms (SC-004).

## Store memory

10,000 events use about 3.76 MB in memory. The limit is not a risk for the
retention period of the execution log.

## Cost in the notification worker

A record is one memory append (`Append`, about 5.5 microseconds) and one
write to the channel. The worker does not wait for the disk. The
`AlertEventWriter` hosted service writes the line to the day file.

## Manual check (T045)

I did the steps of `quickstart.md` with the Release service and the built web
UI, on a desktop width and on a phone width (375 px).

- The Alerts table shows the rows, the status chips, and the filters.
- One difference was found and fixed: the Time column was cut off on a
  desktop width. The time text now uses a smaller font and shows in full.
- The phone view shows the list rows, the filter, and the paging.
- More > Alert settings opens the settings page with a back arrow.
- The address `/notifications` still opens Alert settings.
