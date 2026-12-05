# Quickstart: Read 3 or 4 digits before the last colon as hours and minutes

## Run the tests

```powershell
dotnet build "C:\src\GameBot\GameBot.sln" -c Debug
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ColonTolerantDurationParser|FullyQualifiedName~CooldownDurationParser|FullyQualifiedName~OcrDurationParsers"
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~OcrRead|FullyQualifiedName~OcrTextCondition|FullyQualifiedName~PrimitiveActionTypesOpenApi"
```

## Check by hand with the test endpoint

1. Start the service and store a capture that shows a countdown such as `01:56:11`.
2. Call `POST /api/ocr/read` with the `captureId`, the countdown region, and `"parser": "hh:mm:ss-lenient"`.
3. If OCR reads `0156:11`, the answer has `parsed.value` `01:56:11` and `parsed.totalSeconds` 6971.
4. Call it again with `"parser": "hh:mm:ss"`. The answer has `parsed.value` `02:36:11`, as before.

## Use in a sequence

An `ocrOffset` with `parser: "hh:mm:ss-lenient"` needs no change. A read of `mmO300:26` books 03:00:26. A read of `03200: 27` gives no value, so the step books the fallback.
