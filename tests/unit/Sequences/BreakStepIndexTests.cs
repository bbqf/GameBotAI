using System;
using System.Collections.Generic;
using FluentAssertions;
using GameBot.Domain.Actions;
using GameBot.Domain.Commands;
using GameBot.Domain.Services;
using Xunit;

// Test-code analyzer relaxations (permitted by the constitution for test code).
#pragma warning disable CA1861

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Features 117 and 222: <see cref="BreakStepIndex"/> finds each Break step of a sequence and gives it the
/// default outcome <c>no_break</c>. It gives each other step the default <c>not_executed</c>.
/// </summary>
public sealed class BreakStepIndexTests {
  private static SequenceStep Tap(string stepId) => new() {
    StepId = stepId,
    StepType = SequenceStepType.Action,
    Action = new SequenceActionPayload { Type = ActionTypes.Tap, Parameters = { ["x"] = 1, ["y"] = 2 } }
  };

  private static SequenceStep Brk(string stepId) => new() { StepId = stepId, StepType = SequenceStepType.Break };

  private static SequenceStep Loop(string stepId, params SequenceStep[] body) => new() {
    StepId = stepId,
    StepType = SequenceStepType.Loop,
    Loop = new CountLoopConfig { Count = 1 },
    Body = body
  };

  private static SequenceStep If(string stepId, SequenceStep[] body, SequenceStep[]? elseBody = null) => new() {
    StepId = stepId,
    StepType = SequenceStepType.If,
    If = new IfConfig { Condition = new CommandOutcomeStepCondition { StepRef = "probe", ExpectedState = "success" } },
    Body = body,
    ElseBody = elseBody
  };

  [Fact]
  public void CollectsABreakInALoopBodyAndInEachIfBranch() {
    var steps = new[] {
      Loop("loop1",
        Brk("brk-direct"),
        If("if1", new[] { Brk("brk-then") }, new[] { Brk("brk-else") }))
    };

    var ids = BreakStepIndex.CollectBreakStepIds(steps);

    ids.Should().BeEquivalentTo(new[] { "brk-direct", "brk-then", "brk-else" });
  }

  [Fact]
  public void DoesNotCollectTheIdsOfActionLoopAndIfSteps() {
    var steps = new[] {
      Tap("probe"),
      Loop("loop1", If("if1", new[] { Tap("then-tap"), Brk("brk") }))
    };

    var ids = BreakStepIndex.CollectBreakStepIds(steps);

    ids.Should().BeEquivalentTo(new[] { "brk" });
    ids.Should().NotContain(new[] { "probe", "loop1", "if1", "then-tap" });
  }

  [Theory]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData(null)]
  public void DoesNotCollectABreakWithAnEmptyStepId(string? stepId) {
    var steps = new[] { Loop("loop1", new SequenceStep { StepId = stepId!, StepType = SequenceStepType.Break }) };

    BreakStepIndex.CollectBreakStepIds(steps).Should().BeEmpty();
  }

  [Fact]
  public void DoesNotCollectAnIdThatAlsoNamesAStepOfADifferentType() {
    var steps = new[] {
      Tap("dup"),
      Loop("loop1", Brk("DUP"), Brk("brk"))
    };

    BreakStepIndex.CollectBreakStepIds(steps).Should().BeEquivalentTo(new[] { "brk" });
  }

  [Fact]
  public void TheSetIsCaseInsensitive() {
    var ids = BreakStepIndex.CollectBreakStepIds(new[] { Loop("loop1", Brk("brk")) });

    ids.Contains("BRK").Should().BeTrue();
  }

  [Fact]
  public void SeedAddsNoBreakForEachBreakAndKeepsAValueThatIsAlreadyInTheMap() {
    var steps = new[] { Loop("loop1", Brk("brk"), If("if1", new[] { Brk("brk-then") })) };
    var outcomes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
      ["brk"] = BreakOutcomes.Break
    };

    BreakStepIndex.SeedNoBreakOutcomes(outcomes, steps);

    outcomes.Should().HaveCount(2);
    outcomes["brk"].Should().Be(BreakOutcomes.Break);
    outcomes["brk-then"].Should().Be(BreakOutcomes.NoBreak);
  }

  [Fact]
  public void DefaultsSeedGivesNoBreakToBreaksAndNotExecutedToOtherStepsAtEachDepth() {
    var steps = new[] {
      Tap("root-tap"),
      Loop("loop1", Tap("loop-tap"), Brk("brk"), If("if1", new[] { Tap("then-tap") }, new[] { Tap("else-tap") }))
    };
    var outcomes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    BreakStepIndex.SeedStepOutcomeDefaults(outcomes, steps);

    outcomes["brk"].Should().Be(BreakOutcomes.NoBreak);
    foreach (var id in new[] { "root-tap", "loop1", "loop-tap", "if1", "then-tap", "else-tap" }) {
      outcomes[id].Should().Be(StepOutcomeStates.NotExecuted, id);
    }
    outcomes.Should().HaveCount(7);
  }

  [Fact]
  public void DefaultsSeedKeepsAValueThatIsAlreadyInTheMap() {
    var steps = new[] { Tap("a"), Brk("brk") };
    var outcomes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
      ["a"] = "success",
      ["brk"] = BreakOutcomes.Break
    };

    BreakStepIndex.SeedStepOutcomeDefaults(outcomes, steps);

    outcomes["a"].Should().Be("success");
    outcomes["brk"].Should().Be(BreakOutcomes.Break);
  }

  [Fact]
  public void DefaultsSeedSkipsAStepWithAnEmptyStepId() {
    var steps = new[] { new SequenceStep { StepId = "", StepType = SequenceStepType.Action } };
    var outcomes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    BreakStepIndex.SeedStepOutcomeDefaults(outcomes, steps);

    outcomes.Should().BeEmpty();
  }

  [Fact]
  public void DefaultsSeedGivesNotExecutedToAnIdThatNamesABreakAndAnAction() {
    var steps = new[] { Tap("dup"), Loop("loop1", Brk("dup")) };
    var outcomes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    BreakStepIndex.SeedStepOutcomeDefaults(outcomes, steps);

    outcomes["dup"].Should().Be(StepOutcomeStates.NotExecuted);
  }

  [Fact]
  public void NullArgumentsThrow() {
    var outcomes = new Dictionary<string, string>();
    var steps = Array.Empty<SequenceStep>();

    FluentActions.Invoking(() => BreakStepIndex.CollectBreakStepIds(null!)).Should().Throw<ArgumentNullException>();
    FluentActions.Invoking(() => BreakStepIndex.SeedNoBreakOutcomes(null!, steps)).Should().Throw<ArgumentNullException>();
    FluentActions.Invoking(() => BreakStepIndex.SeedNoBreakOutcomes(outcomes, null!)).Should().Throw<ArgumentNullException>();
    FluentActions.Invoking(() => BreakStepIndex.SeedStepOutcomeDefaults(null!, steps)).Should().Throw<ArgumentNullException>();
    FluentActions.Invoking(() => BreakStepIndex.SeedStepOutcomeDefaults(outcomes, null!)).Should().Throw<ArgumentNullException>();
  }
}
