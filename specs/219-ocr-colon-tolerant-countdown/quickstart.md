# Quickstart: Read a countdown whose colons OCR reads as 7

## 1. Test the parser on a stored capture

```http
POST /api/ocr/read
Content-Type: application/json

{
  "captureId": "<id of a capture with the green bar under the digits>",
  "region": { "x": 410, "y": 612, "width": 100, "height": 24 },
  "parser": "hh:mm:ss-lenient"
}
```

Expected answer (example):

```json
{ "text": "00721720)", "parser": "hh:mm:ss-lenient",
  "parsed": { "value": "00:21:20", "totalSeconds": 1280 }, "parseFailureReason": null }
```

## 2. Use the parser in a `reschedule-self` step

```json
{
  "type": "reschedule-self",
  "option": "Timer",
  "ocrOffset": {
    "region": { "x": 410, "y": 612, "width": 100, "height": 24 },
    "fallback": "01:00:00",
    "parser": "hh:mm:ss-lenient"
  }
}
```

## 3. Use the parser in an `ocrText` condition

```json
{
  "type": "ocrText",
  "region": { "x": 410, "y": 612, "width": 100, "height": 24 },
  "pattern": "^00:[0-2]",
  "parser": "hh:mm:ss-lenient"
}
```

## 4. Run the tests

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ColonTolerant|FullyQualifiedName~OcrDurationParsers|FullyQualifiedName~OcrOffset|FullyQualifiedName~OcrTextParsers"
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~OcrRead|FullyQualifiedName~OcrTextCondition|FullyQualifiedName~SelfReschedule"
```
