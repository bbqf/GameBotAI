# Quickstart: check the letter-to-digit read of hh:mm:ss-lenient

## Unit tests

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~ColonTolerantDurationParserTests|FullyQualifiedName~CooldownDurationParserTests|FullyQualifiedName~OcrOffsetResolverTests|FullyQualifiedName~OcrTextConditionReaderTests|FullyQualifiedName~OcrReadServiceTests"
```

Use the path of the checkout (for a worktree, the worktree path).

## Contract tests

```powershell
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~OpenApi|FullyQualifiedName~OcrReadContractTests"
```

## Manual check on a device

1. Open the Daily To-Do panel of the game on the emulator.
2. Send `POST /api/ocr/read` with `serial`, the region of the camp countdown, and `"parser": "hh:mm:ss-lenient"`.
3. When `text` is `OIE22E26`, `parsed.value` is `01:22:26`.
4. When `text` looks like `OIE22E26` but `parsed` is missing, record the code points of `text` (for example with
   PowerShell: `[int[]][char[]]$response.text`) and the `parser` of the response. Send them to the GameBot maintainer.
