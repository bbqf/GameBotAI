# Quickstart: Verify the watchdog restart retry (235)

## Automatic tests

Run the unit tests of the queue execution and the watchdog. Replace `<repo>` with the absolute path of the checkout:

```powershell
dotnet test "<repo>\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~QueueExecutionServiceTests|FullyQualifiedName~QueueDeviceWatchdogServiceTests|FullyQualifiedName~AppConfig"
```

Expected:

1. A watchdog restart whose first emulator start gives `recovery_timed_out` and whose second start succeeds runs its sequences. No "recovery failed" alert goes out.
2. A watchdog restart whose emulator starts all fail ends with `failure` after 3 attempts and sends one `RecoveryFailed` alert with `Attempts = 3`.
3. `instance_not_found` ends after 1 attempt with one alert.
4. A stop during the wait ends the run with `StoppedManually` and no alert.
5. A manual start or a resume start whose emulator start fails makes 1 attempt only and sends no alert.
6. A watchdog stop gives the summary `stopped by the device watchdog`.
7. The watchdog calls `RestartForWatchdogAsync` and skips a queue whose run still starts its emulator.

## Manual check on a host

1. Set `GAMEBOT_QUEUE_DEVICE_WATCHDOG_START_RETRY_DELAY_MS=10000` and `GAMEBOT_QUEUE_DEVICE_WATCHDOG_STRIKES=1` for a short test.
2. Start a queue with an emulator instance. Close the LDPlayer instance by hand and block its start (for example, rename the instance).
3. Wait for the watchdog restart. Make sure that the service log shows events 1147 and 1148, then 1149, and that the alert arrives.
4. Make sure that the old run segment says `stopped by the device watchdog`.
