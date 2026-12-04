using System.Collections.Generic;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Actions;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.SelfReschedule;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1859

namespace GameBot.UnitTests.Sequences;

/// <summary>Issue #442: the payload parse of <c>ocrOffset.parser</c>.</summary>
public sealed class SelfRescheduleOcrOffsetParserTests {
  private static SequenceActionPayload PayloadFromJson(string parserJson) {
    var json = "{\"region\":{\"x\":1,\"y\":2,\"width\":30,\"height\":10},\"fallback\":\"00:06:00\""
      + (parserJson.Length == 0 ? string.Empty : ",\"parser\":" + parserJson) + "}";
    using var doc = JsonDocument.Parse(json);
    return new SequenceActionPayload {
      Type = ActionTypes.RescheduleSelf,
      Parameters = { ["option"] = "Timer", ["ocrOffset"] = doc.RootElement.Clone() }
    };
  }

  private static SequenceActionPayload PayloadFromDictionary(object? parser) {
    var ocr = new Dictionary<string, object?> {
      ["region"] = new Dictionary<string, object?> { ["x"] = 1, ["y"] = 2, ["width"] = 30, ["height"] = 10 },
      ["fallback"] = "00:06:00"
    };
    if (parser is not null) {
      ocr["parser"] = parser;
    }
    return new SequenceActionPayload {
      Type = ActionTypes.RescheduleSelf,
      Parameters = { ["option"] = "Timer", ["ocrOffset"] = ocr }
    };
  }

  [Theory]
  [InlineData("", null)]
  [InlineData("null", null)]
  [InlineData("\"\"", null)]
  [InlineData("\"hh:mm:ss\"", "hh:mm:ss")]
  [InlineData("\" HH:MM:SS-Lenient \"", "hh:mm:ss-lenient")]
  public void JsonPayloadGivesTheCanonicalParser(string parserJson, string? expected) {
    SelfReschedulePayload.TryRead(PayloadFromJson(parserJson), out var result, out var error).Should().BeTrue(error);
    result!.OcrOffset!.Parser.Should().Be(expected);
  }

  [Fact]
  public void DictionaryPayloadGivesTheCanonicalParser() {
    SelfReschedulePayload.TryRead(PayloadFromDictionary(" HH:MM:SS-Lenient "), out var result, out _).Should().BeTrue();
    result!.OcrOffset!.Parser.Should().Be("hh:mm:ss-lenient");
  }

  [Fact]
  public void DictionaryPayloadWithNoParserGivesNull() {
    SelfReschedulePayload.TryRead(PayloadFromDictionary(null), out var result, out _).Should().BeTrue();
    result!.OcrOffset!.Parser.Should().BeNull();
  }

  [Fact]
  public void UnknownNameGivesAnError() {
    SelfReschedulePayload.TryRead(PayloadFromJson("\"hh:mm\""), out _, out var error).Should().BeFalse();
    error.Should().Be("ocrOffset.parser 'hh:mm' is not known. Supported parsers: hh:mm:ss, hh:mm:ss-lenient.");
  }

  [Fact]
  public void NumberGivesTheUnknownNameError() {
    SelfReschedulePayload.TryRead(PayloadFromJson("5"), out _, out var error).Should().BeFalse();
    error.Should().Be("ocrOffset.parser '5' is not known. Supported parsers: hh:mm:ss, hh:mm:ss-lenient.");
  }
}
