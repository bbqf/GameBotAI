using FluentAssertions;
using GameBot.Domain.Actions;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.GoalReached;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>Feature 214: the read and the validation of the payload of a goal-reached step.</summary>
public sealed class GoalReachedPayloadTests {
  private static SequenceActionPayload Payload(object? message) {
    var action = new SequenceActionPayload { Type = ActionTypes.GoalReached };
    if (message is not null) action.Parameters["message"] = message;
    return action;
  }

  [Fact]
  public void ATextWithPlaceholdersIsAccepted() {
    var ok = GoalReachedPayload.TryRead(Payload("Found {{step.wait.matchedImageId}} for {{account}}"), out var payload, out var error);

    ok.Should().BeTrue();
    error.Should().BeNull();
    payload!.Message.Should().Be("Found {{step.wait.matchedImageId}} for {{account}}");
  }

  [Fact]
  public void AnAbsentTextIsRejected() {
    GoalReachedPayload.TryRead(Payload(null), out _, out var error).Should().BeFalse();
    error.Should().Contain("non-empty 'message'");
  }

  [Theory]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData("\t\n")]
  public void ABlankTextIsRejected(string text) {
    GoalReachedPayload.TryRead(Payload(text), out _, out var error).Should().BeFalse();
    error.Should().Contain("non-empty 'message'");
  }

  [Fact]
  public void ATextOf1000CharactersIsAccepted() {
    GoalReachedPayload.TryRead(Payload(new string('x', 1000)), out _, out _).Should().BeTrue();
  }

  [Fact]
  public void ATextOf1001CharactersIsRejected() {
    GoalReachedPayload.TryRead(Payload(new string('x', 1001)), out _, out var error).Should().BeFalse();
    error.Should().Contain("at most 1000 characters");
  }

  [Fact]
  public void AnUnknownFieldIsRejected() {
    var action = Payload("text");
    action.Parameters["url"] = "https://example.test";

    GoalReachedPayload.TryRead(action, out _, out var error).Should().BeFalse();
    error.Should().Be("unknown field 'url'");
  }

  [Fact]
  public void AMissingActionIsRejected() {
    GoalReachedPayload.TryRead(null, out _, out var error).Should().BeFalse();
    error.Should().Contain("missing");
  }

  [Fact]
  public void ValidateGivesNoErrorForACorrectPayloadAndOneErrorOtherwise() {
    GoalReachedPayload.Validate(Payload("text")).Should().BeEmpty();
    GoalReachedPayload.Validate(Payload(" ")).Should().ContainSingle();
  }
}
