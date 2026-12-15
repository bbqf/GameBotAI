# Quickstart: check the new hh:mm:ss-lenient rules

## Unit tests

```powershell
dotnet test C:\src\GameBot-463\tests\unit\GameBot.UnitTests.csproj --filter "FullyQualifiedName~ColonTolerantDurationParserTests|FullyQualifiedName~CooldownDurationParserTests|FullyQualifiedName~OcrDurationParsersTests|FullyQualifiedName~OcrOffsetResolverTests|FullyQualifiedName~OcrTextConditionReaderTests|FullyQualifiedName~OcrReadServiceTests"
```

Expected: all tests pass. `007227317` gives 00:22:31, `ON207:41` gives 00:07:41, `OORI8AT8)` and `012918737)` give
no value.

## Contract tests

```powershell
dotnet test C:\src\GameBot-463\tests\contract\GameBot.ContractTests.csproj --filter "FullyQualifiedName~OcrRead|FullyQualifiedName~OcrTextConditionOpenApiTests|FullyQualifiedName~PrimitiveActionTypesOpenApiTests"
```

Expected: all tests pass. The OpenAPI `parser` text names `007227317` and `ON207:41`.

## Manual check (optional, running service)

Send `POST /api/ocr/read` with a stored capture of the countdown and `"parser": "hh:mm:ss-lenient"`. When the raw text
is `007227317`, `parsed.value` is `00:22:31` and the raw text stays `007227317`.
