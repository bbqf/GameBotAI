using System.Collections.Generic;
using FluentAssertions;
using GameBot.Domain.Actions;
using GameBot.Domain.Commands;
using GameBot.Domain.Services;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>Feature 214: the save-time validation of a goal-reached step.</summary>
public sealed class GoalReachedValidationTests {
  private static readonly SequenceStepValidationService Svc = new();

  private static SequenceStep Goal(string stepId, object? message, string? extraField = null) {
    var step = new SequenceStep {
      Order = 0,
      StepId = stepId,
      StepType = SequenceStepType.Action,
      Action = new SequenceActionPayload { Type = ActionTypes.GoalReached }
    };
    if (message is not null) step.Action.Parameters["message"] = message;
    if (extraField is not null) step.Action.Parameters[extraField] = "x";
    return step;
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  public void ABlankOrAbsentTextIsRejectedAndNamesTheStep(string? text) {
    var errors = Svc.Validate(new[] { Goal("found-quest", text) });

    errors.Should().ContainSingle(e => e.Contains("found-quest") && e.Contains("goal-reached") && e.Contains("message"));
  }

  [Fact]
  public void ATextOf1001CharactersIsRejected() {
    var errors = Svc.Validate(new[] { Goal("g", new string('x', 1001)) });

    errors.Should().ContainSingle(e => e.Contains("at most 1000"));
  }

  [Fact]
  public void AnUnknownFieldIsRejected() {
    var errors = Svc.Validate(new[] { Goal("g", "text", "url") });

    errors.Should().ContainSingle(e => e.Contains("unknown field 'url'"));
  }

  [Fact]
  public void AValidStepIsAcceptedAtTheTopLevel() {
    Svc.Validate(new[] { Goal("g", "Found it") }).Should().BeEmpty();
  }

  [Fact]
  public void AValidStepIsAcceptedInALoopBodyAndInAnIfBranch() {
    var loop = new SequenceStep {
      Order = 0,
      StepId = "loop",
      StepType = SequenceStepType.Loop,
      Loop = new CountLoopConfig { Count = 2 },
      Body = new List<SequenceStep> { Goal("in-loop", "Found it") }
    };
    var ifStep = new SequenceStep {
      Order = 1,
      StepId = "if1",
      StepType = SequenceStepType.If,
      If = new IfConfig { Condition = new ImageVisibleStepCondition { ImageId = "img" } },
      Body = new List<SequenceStep> { Goal("in-if", "Found it") }
    };

    Svc.Validate(new[] { loop, ifStep }).Should().BeEmpty();
  }
}
