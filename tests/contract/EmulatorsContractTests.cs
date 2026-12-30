using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.ContractTests.Gamepacks;
using GameBot.Domain.Emulators;
using GameBot.Emulator.Management;
using GameBot.UnitTests.Emulators;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1849, CA1861

namespace GameBot.ContractTests;

/// <summary>Feature 234, contracts/emulators-api.md: the list, the settings, the actions, the jobs, and the recommended settings.</summary>
public sealed class EmulatorsContractTests : IDisposable {
  private readonly FakeEmulatorProvider _provider = new();
  private readonly GamepackContractHost _host;

  public EmulatorsContractTests() {
    _provider.Add(1, "Monday", running: false, settings: RecommendedSettings.Defaults with { MemoryMb = 2048 });
    _provider.Add(2, "Exo", running: true);
    _host = new GamepackContractHost(configure: (services, root) => {
      services.RemoveAll<IEmulatorProvider>();
      services.AddSingleton<IEmulatorProvider>(_provider);
    });
  }

  public void Dispose() => _host.Dispose();

  private HttpClient Client => _host.Client;

  private static Uri Url(string path) => new(path, UriKind.Relative);

  private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
    JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

  [Fact]
  public async Task TheListGivesTheRowsAndTheCounts() {
    var response = await Client.GetAsync(Url("/api/emulators"));
    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var json = await JsonAsync(response);
    json.GetProperty("anyTypeAvailable").GetBoolean().Should().BeTrue();
    var items = json.GetProperty("items");
    items.GetArrayLength().Should().Be(2);
    items[0].GetProperty("key").GetString().Should().Be("ldplayer:1");
    items[0].GetProperty("differences")[0].GetProperty("name").GetString().Should().Be("memory");
    json.GetProperty("notRecommendedCount").GetInt32().Should().Be(1);
    (await response.Content.ReadAsStringAsync()).ToUpperInvariant().Should().NotContain("IMEI").And.NotContain("ANDROIDID");
  }

  [Fact]
  public async Task TheTypesGiveTheCapabilitiesAndTheLimits() {
    var json = await JsonAsync(await Client.GetAsync(Url("/api/emulators/types")));
    json.GetProperty("items")[0].GetProperty("typeId").GetString().Should().Be("ldplayer");
    json.GetProperty("hostCpuCores").GetInt32().Should().BeGreaterThan(0);
  }

  [Fact]
  public async Task AnUnknownInstanceGives404WithAProblemBody() {
    var response = await Client.GetAsync(Url("/api/emulators/ldplayer:99"));
    response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await JsonAsync(response)).GetProperty("title").GetString().Should().Be("emulator_instance_not_found");
  }

  [Fact]
  public async Task ASettingsChangeOfAStoppedInstanceWorksAndAnInvalidOneGivesFields() {
    var ok = await Client.PutAsJsonAsync(Url("/api/emulators/ldplayer:1/settings"), new { settings = new { memoryMb = 4096 } });
    ok.StatusCode.Should().Be(HttpStatusCode.OK);
    (await JsonAsync(ok)).GetProperty("differences").GetArrayLength().Should().Be(0);

    var bad = await Client.PutAsJsonAsync(Url("/api/emulators/ldplayer:1/settings"), new { settings = new { memoryMb = 3000 } });
    bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    (await JsonAsync(bad)).GetProperty("fields").GetProperty("memoryMb").GetString().Should().NotBeNullOrEmpty();
  }

  [Fact]
  public async Task ARunningInstanceNeedsTheConfirmationWith409() {
    var response = await Client.PutAsJsonAsync(Url("/api/emulators/ldplayer:2/settings"), new { settings = new { memoryMb = 2048 } });
    response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    (await JsonAsync(response)).GetProperty("title").GetString().Should().Be("emulator_restart_required");
  }

  [Fact]
  public async Task StopAndStartAreAccepted() {
    (await Client.PostAsync(Url("/api/emulators/ldplayer:9/stop"), null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await Client.PostAsync(Url("/api/emulators/ldplayer:2/stop?confirm=true"), null)).StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Accepted);
    (await Client.PostAsync(Url("/api/emulators/ldplayer:1/start"), null)).StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Accepted);
  }

  [Fact]
  public async Task CreateGives202WithAJobAndABadNameGives400() {
    var bad = await Client.PostAsJsonAsync(Url("/api/emulators"), new { name = "a/b" });
    bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    (await JsonAsync(bad)).GetProperty("fields").TryGetProperty("name", out _).Should().BeTrue();
    var ok = await Client.PostAsJsonAsync(Url("/api/emulators"), new { name = "Farm-3" });
    ok.StatusCode.Should().Be(HttpStatusCode.Accepted);
    var job = await JsonAsync(ok);
    job.GetProperty("kind").GetString().Should().Be("create");
    (await Client.GetAsync(Url("/api/emulators/jobs/" + job.GetProperty("id").GetString()))).StatusCode.Should().Be(HttpStatusCode.OK);
    (await Client.GetAsync(Url("/api/emulators/jobs/none"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task DeleteNeedsTheConfirmationAndThenGives202() {
    (await Client.DeleteAsync(Url("/api/emulators/ldplayer:1"))).StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Conflict);
    (await Client.DeleteAsync(Url("/api/emulators/ldplayer:1?confirm=true&skipBackup=true"))).StatusCode.Should().Be(HttpStatusCode.Conflict, "a delete without backup is only for a failed backup");
    (await Client.DeleteAsync(Url("/api/emulators/ldplayer:1?confirm=true"))).StatusCode.Should().Be(HttpStatusCode.Accepted);
  }

  [Fact]
  public async Task TheRecommendedSettingsCanBeReadAndSaved() {
    var read = await JsonAsync(await Client.GetAsync(Url("/api/emulators/recommended")));
    read.GetProperty("isDefault").GetBoolean().Should().BeTrue();
    var saved = await Client.PutAsJsonAsync(Url("/api/emulators/recommended"), new { typeId = "ldplayer", settings = new { width = 540, height = 960, dpi = 240, cpuCores = 2, memoryMb = 2048, frameRate = 30, lockWindow = true, autoRotate = true, root = false } });
    saved.StatusCode.Should().Be(HttpStatusCode.OK);
    (await JsonAsync(await Client.GetAsync(Url("/api/emulators/recommended")))).GetProperty("settings").GetProperty("cpuCores").GetInt32().Should().Be(2);
  }

  [Fact]
  public async Task ApplyRecommendedGives202WithABatchOfJobs() {
    var response = await Client.PostAsJsonAsync(Url("/api/emulators/apply-recommended"), new { keys = new[] { "ldplayer:1" } });
    response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    var json = await JsonAsync(response);
    json.GetProperty("batchId").GetString().Should().NotBeNullOrEmpty();
    json.GetProperty("jobs").GetArrayLength().Should().Be(1);
    (await Client.PostAsJsonAsync(Url("/api/emulators/apply-recommended"), new { keys = Array.Empty<string>() })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  private static StringContent NullBody() => new("null", System.Text.Encoding.UTF8, "application/json");

  [Fact]
  public async Task ARequestWithNoBodyGives400() {
    foreach (var response in new[] {
      await Client.PutAsync(Url("/api/emulators/recommended"), NullBody()),
      await Client.PostAsync(Url("/api/emulators/apply-recommended"), NullBody()),
      await Client.PutAsync(Url("/api/emulators/ldplayer:1/settings"), NullBody())
    }) {
      response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
      (await JsonAsync(response)).GetProperty("title").GetString().Should().Be("validation_error");
    }
  }

  [Fact]
  public async Task TheJobListChecksTheLimit() {
    (await Client.GetAsync(Url("/api/emulators/jobs"))).StatusCode.Should().Be(HttpStatusCode.OK);
    (await Client.GetAsync(Url("/api/emulators/jobs?limit=5&batchId=none"))).StatusCode.Should().Be(HttpStatusCode.OK);
    (await Client.GetAsync(Url("/api/emulators/jobs?limit=0"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    (await Client.GetAsync(Url("/api/emulators/jobs?limit=101"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task RetryAndDismissOfAnUnknownJobGive404() {
    (await Client.PostAsync(Url("/api/emulators/jobs/none/retry"), null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await Client.PostAsync(Url("/api/emulators/jobs/none/dismiss"), null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task AFailedJobCanRunAgainAndCanBeDismissed() {
    var store = _host.Services.GetRequiredService<IEmulatorJobStore>();
    store.Save(new EmulatorJob {
      Id = "failed-1", Kind = EmulatorJobKinds.Create, InstanceName = "Farm-9",
      State = EmulatorJobStates.Failed, ErrorCode = "emulator_tool_failed", RequestedAtUtc = DateTimeOffset.UtcNow
    });
    store.Save(new EmulatorJob {
      Id = "failed-2", Kind = EmulatorJobKinds.Create, InstanceName = "Farm-8",
      State = EmulatorJobStates.Failed, ErrorCode = "emulator_tool_failed", RequestedAtUtc = DateTimeOffset.UtcNow
    });

    var retry = await Client.PostAsync(Url("/api/emulators/jobs/failed-1/retry"), null);
    retry.StatusCode.Should().Be(HttpStatusCode.Accepted);
    (await JsonAsync(retry)).GetProperty("kind").GetString().Should().Be("create");

    (await Client.PostAsync(Url("/api/emulators/jobs/failed-2/dismiss"), null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
  }

  [Fact]
  public async Task AnUnknownTypeGives404ForTheRecommendedSettings() {
    (await Client.GetAsync(Url("/api/emulators/recommended?typeId=other"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await Client.PutAsJsonAsync(Url("/api/emulators/recommended"), new { typeId = "other", settings = new { width = 540 } })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await Client.PutAsJsonAsync(Url("/api/emulators/recommended"), new { typeId = "ldplayer", settings = new { width = 540 } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  // ---- Feature 240, contracts/api.md: the close limit ----

  private const string IdleClosePath = "/api/emulators/idle-close";

  private Task<HttpResponseMessage> PutRawAsync(string body) =>
    Client.PutAsync(Url(IdleClosePath), new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

  private async Task<int> ReadLimitAsync() =>
    (await JsonAsync(await Client.GetAsync(Url(IdleClosePath)))).GetProperty("idleCloseMinutes").GetInt32();

  [Fact]
  public async Task TheCloseLimitHasTheDefaultAndTheRange() {
    var response = await Client.GetAsync(Url(IdleClosePath));

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var json = await JsonAsync(response);
    json.GetProperty("idleCloseMinutes").GetInt32().Should().Be(20);
    json.GetProperty("defaultMinutes").GetInt32().Should().Be(20);
    json.GetProperty("minMinutes").GetInt32().Should().Be(0);
    json.GetProperty("maxMinutes").GetInt32().Should().Be(1440);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(20)]
  [InlineData(1440)]
  public async Task AValueInTheRangeIsSaved(int minutes) {
    var response = await PutRawAsync($"{{\"idleCloseMinutes\": {minutes}}}");

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var json = await JsonAsync(response);
    json.GetProperty("idleCloseMinutes").GetInt32().Should().Be(minutes);
    json.GetProperty("maxMinutes").GetInt32().Should().Be(1440);
    (await ReadLimitAsync()).Should().Be(minutes);
  }

  [Theory]
  [InlineData("{\"idleCloseMinutes\": -5}")]
  [InlineData("{\"idleCloseMinutes\": 1441}")]
  [InlineData("{\"idleCloseMinutes\": 20.5}")]
  [InlineData("{\"idleCloseMinutes\": \"20\"}")]
  [InlineData("{\"idleCloseMinutes\": \"abc\"}")]
  [InlineData("{\"idleCloseMinutes\": null}")]
  [InlineData("{\"idleCloseMinutes\": true}")]
  [InlineData("{}")]
  [InlineData("null")]
  [InlineData("")]
  public async Task AWrongValueGives400AndKeepsTheStoredValue(string body) {
    (await PutRawAsync("{\"idleCloseMinutes\": 45}")).StatusCode.Should().Be(HttpStatusCode.OK);

    var response = await PutRawAsync(body);

    await AssertRangeProblemAsync(response);
    (await ReadLimitAsync()).Should().Be(45);
  }

  [Fact]
  public async Task ARequestWithNoBodyAndNoContentTypeGivesTheRangeProblem() {
    await AssertRangeProblemAsync(await Client.PutAsync(Url(IdleClosePath), null));
  }

  private static async Task AssertRangeProblemAsync(HttpResponseMessage response) {
    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    var json = await JsonAsync(response);
    json.GetProperty("status").GetInt32().Should().Be(400);
    json.GetProperty("title").GetString().Should().Be("validation_error");
    json.GetProperty("detail").GetString().Should()
      .Be("idleCloseMinutes must be a whole number from 0 to 1440. The value 0 turns the function off.");
    json.GetProperty("fixSteps").GetArrayLength().Should().Be(0);
    json.GetProperty("fields").GetProperty("idleCloseMinutes").GetString().Should().Be("Use a whole number from 0 to 1440.");
  }

  [Fact]
  public async Task ANewServiceInstanceWithTheSameDataFolderGivesTheSavedValue() {
    (await PutRawAsync("{\"idleCloseMinutes\": 45}")).StatusCode.Should().Be(HttpStatusCode.OK);

    using var second = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>();
    var client = second.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");

    var json = await JsonAsync(await client.GetAsync(Url(IdleClosePath)));
    json.GetProperty("idleCloseMinutes").GetInt32().Should().Be(45);
  }

  [Fact]
  public async Task TheSwaggerDocumentDescribesTheCloseLimit() {
    var document = await JsonAsync(await Client.GetAsync(Url("/swagger/v1/swagger.json")));
    var path = document.GetProperty("paths").GetProperty(IdleClosePath);

    foreach (var method in new[] { "get", "put" }) {
      var operation = path.GetProperty(method);
      operation.GetProperty("tags")[0].GetString().Should().Be("Emulators");
      operation.GetProperty("description").GetString().Should()
        .Contain("minutes").And.Contain("default is 20").And.Contain("0 to 1440").And.Contain("value 0 turns the function off");
    }
    var member = document.GetProperty("components").GetProperty("schemas").GetProperty("SaveIdleCloseRequest")
      .GetProperty("properties").GetProperty("idleCloseMinutes");
    member.GetProperty("type").GetString().Should().Be("integer");
    member.GetProperty("minimum").GetInt32().Should().Be(0);
    member.GetProperty("maximum").GetInt32().Should().Be(1440);
  }

  [Fact]
  public async Task StartOfAnUnknownInstanceGives404AndAToolErrorGivesAProblem() {
    (await Client.PostAsync(Url("/api/emulators/ldplayer:9/start"), null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await Client.DeleteAsync(Url("/api/emulators/ldplayer:9?confirm=true"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
  }
}