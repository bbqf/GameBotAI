# Quickstart: Remove all white space from the OCR text in hh:mm:ss-lenient

## 1. Run the parser tests

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ColonTolerantDurationParserTests|FullyQualifiedName~CooldownDurationParserTests|FullyQualifiedName~OcrDurationParsersTests|FullyQualifiedName~OcrOffsetResolverTests|FullyQualifiedName~OcrTextConditionReaderTests|FullyQualifiedName~OcrReadServiceTests"
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~Ocr"
```

Expected: all tests pass. `701: 24:27` gives 01:24:27 with `hh:mm:ss-lenient`.

## 2. Try the endpoint (optional, with a running service)

Send `POST /api/ocr/read` with a stored capture whose region shows the countdown, and `"parser": "hh:mm:ss-lenient"`.
When the OCR text is `701: 24:27`, the answer has `text` `701: 24:27` (the raw text, no change) and `parsed.value`
`01:24:27` (`parsed.totalSeconds` 5067).

## 3. Check in a sequence

Use a `reschedule-self` step with `ocrOffset.parser` `hh:mm:ss-lenient`. When OCR reads `701: 24:48` and the value is
inside `min`/`max`, the booking message shows the source `ocr` and the offset 01:24:48, not the fallback.
