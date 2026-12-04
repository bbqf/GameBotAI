# Quickstart: Read more damaged countdown forms by position

## Unit tests

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ColonTolerantDurationParser|FullyQualifiedName~CooldownDurationParser|FullyQualifiedName~OcrDurationParsers|FullyQualifiedName~OcrOffsetResolver|FullyQualifiedName~OcrTextConditionReader|FullyQualifiedName~OcrReadService"
```

Expected: all tests pass. The reads of the contract test table give the listed results.

## Contract tests

```powershell
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~OcrRead|FullyQualifiedName~OcrTextCondition"
```

## Manual check with a stored capture

1. Start the service and store a capture of the training countdown.
2. Call `POST /api/ocr/read` with `captureId`, the countdown region, and `parser: "hh:mm:ss-lenient"`.
3. If `text` is, for example, `01206722)`, make sure that `parsed.value` is `01:06:22`.
4. If `text` is `01=06:22`, make sure that `parsed.value` is `01:06:22`, not `00:06:22`.

## Sequence check

An `ocrOffset` with `parser: "hh:mm:ss-lenient"` needs no change. After the update, reads such as `00706709!` book the
countdown, not the 1-hour fallback.
