using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Gamepacks;
using GameBot.UnitTests.Gamepacks;
using Xunit;
using F = GameBot.UnitTests.Gamepacks.GamepackStepFixtures;

#pragma warning disable CA2007, CA1861, CA1707, CA1416, CA1305, CA1307, CA1310

namespace GameBot.IntegrationTests.Gamepacks;

/// <summary>Feature 214: a gamepack install and an export then install keep a goal-reached step with no change (FR-020).</summary>
public sealed class GoalReachedGamepackTests : IDisposable {
  private const string GoalStep =
    "{\"stepId\":\"goal\",\"stepType\":\"Action\",\"primitiveAction\":{\"type\":\"goal-reached\",\"payload\":{\"message\":\"Found {{step.wait.matchedImageId}}\"}}}";

  private readonly GamepackTestKit _source = new();
  private readonly GamepackTestKit _target = new();

  public void Dispose() {
    _source.Dispose();
    _target.Dispose();
  }

  private static async Task InstallAsync(GamepackTestKit kit, string json) {
    var outcome = await kit.Service.InstallAsync(json, dryRun: false);
    outcome.Status.Should().Be(GamepackInstallStatus.Ok, string.Join("; ", outcome.Problems.Select(p => p.Message)) + outcome.ErrorMessage);
  }

  [Fact]
  public async Task AnInstallKeepsTheStepTypeAndTheText() {
    await InstallAsync(_source, F.PackWith(GoalStep));

    var step = (await _source.SequenceByNameAsync(F.SequenceName))!.Steps.Single();

    step.Action!.Type.Should().Be("goal-reached");
    step.Action.Parameters["message"]!.ToString().Should().Be("Found {{step.wait.matchedImageId}}");
  }

  [Fact]
  public async Task AnExportThenInstallKeepsTheStep() {
    await InstallAsync(_source, F.PackWith(GoalStep));
    var file = new GamepackFile {
      Manifest = new GamepackManifest { Name = F.PackName, Version = "1.0.0" },
      Sequences = await _source.Sequences.ListAsync(),
      Commands = await _source.Commands.ListAsync()
    };

    await InstallAsync(_target, GamepackFileSerializer.Serialize(file));

    var step = (await _target.SequenceByNameAsync(F.SequenceName))!.Steps.Single();
    step.Action!.Type.Should().Be("goal-reached");
    step.Action.Parameters["message"]!.ToString().Should().Be("Found {{step.wait.matchedImageId}}");
  }
}
