using System.Net;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Logging;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace GameBot.ContractTests.ExecutionLogs;

/// <summary>Feature 228: the contract of GET /api/execution-logs/standard and of the verbose log setting.</summary>
public sealed class StandardLogApiContractTests : IDisposable {
  private readonly string? _prevUseAdb;
  private readonly string? _prevDynPort;
  private readonly string? _prevToken;
  private readonly string? _prevDataDir;
  private readonly string? _prevRoot;
  private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "GameBot.ContractTests", Guid.NewGuid().ToString("N"));

  public StandardLogApiContractTests() {
    _prevUseAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
    _prevDynPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");
    _prevToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    _prevDataDir = Environment.GetEnvironmentVariable("GAMEBOT_DATA_DIR");
    _prevRoot = Environment.GetEnvironmentVariable("Service__Storage__Root");
    Directory.CreateDirectory(_dataDir);
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    Environment.SetEnvironmentVariable("GAMEBOT_DATA_DIR", _dataDir);
    Environment.SetEnvironmentVariable("Service__Storage__Root", _dataDir);
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevUseAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevDynPort);
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevToken);
    Environment.SetEnvironmentVariable("GAMEBOT_DATA_DIR", _prevDataDir);
    Environment.SetEnvironmentVariable("Service__Storage__Root", _prevRoot);
    try {
      Directory.Delete(_dataDir, true);
    }
    catch (IOException) {
      // A temp folder that stays is not a test failure.
    }

    GC.SuppressFinalize(this);
  }

  private static HttpClient Client(WebApplicationFactory<Program> app, bool signedIn = true) {
    var client = app.CreateClient();
    if (signedIn) client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    return client;
  }

  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

  private void Seed(StandardLogEntry entry) {
    var dir = Path.Combine(_dataDir, "standard-logs");
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, entry.Id + ".json"), JsonSerializer.Serialize(entry, JsonOptions));
  }

  private static StandardLogEntry Entry(string id, DateTimeOffset started, string kind = StandardLogKinds.Sequence, string result = StandardLogResults.Success, string sequence = "Collect", string? queue = "Farm") => new() {
    Id = id,
    Kind = kind,
    QueueId = queue is null ? null : "q-farm",
    QueueName = queue,
    SequenceId = kind == StandardLogKinds.Sequence ? "s-collect" : null,
    SequenceName = kind == StandardLogKinds.Sequence ? sequence : null,
    StartedAtUtc = started,
    EndedAtUtc = result == StandardLogResults.Running ? null : started.AddSeconds(42),
    Result = result,
    Message = result == StandardLogResults.Failure ? "Image 'reward-button' was not found in 5000 ms." : null,
    HasVerboseEntry = true,
    VerboseRootId = "root-1"
  };

  [Fact]
  public async Task ListGivesTheShapeOfTheContractNewestFirstAndHidesTheQueueKind() {
    var now = DateTimeOffset.UtcNow;
    Seed(Entry("old", now.AddMinutes(-2), result: StandardLogResults.Failure));
    Seed(Entry("new", now.AddMinutes(-1)));
    Seed(Entry("queue-entry", now, StandardLogKinds.Queue));
    using var app = new WebApplicationFactory<Program>();
    var client = Client(app);

    var response = await client.GetAsync(new Uri("/api/execution-logs/standard", UriKind.Relative)).ConfigureAwait(false);

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    var items = doc.RootElement.GetProperty("items");
    items.GetArrayLength().Should().Be(2);
    doc.RootElement.TryGetProperty("nextCursor", out var cursor).Should().BeTrue();
    cursor.ValueKind.Should().Be(JsonValueKind.Null);
    items[0].GetProperty("id").GetString().Should().Be("new");
    items[1].GetProperty("id").GetString().Should().Be("old");
    var item = items[1];
    item.GetProperty("queueId").GetString().Should().Be("q-farm");
    item.GetProperty("queueName").GetString().Should().Be("Farm");
    item.GetProperty("sequenceId").GetString().Should().Be("s-collect");
    item.GetProperty("sequenceName").GetString().Should().Be("Collect");
    item.GetProperty("startedAtUtc").ValueKind.Should().Be(JsonValueKind.String);
    item.GetProperty("endedAtUtc").ValueKind.Should().Be(JsonValueKind.String);
    item.GetProperty("result").GetString().Should().Be("failure");
    item.GetProperty("goalReached").ValueKind.Should().Be(JsonValueKind.False);
    item.GetProperty("message").GetString().Should().Contain("reward-button");
    item.TryGetProperty("origin", out _).Should().BeTrue();
    item.GetProperty("hasVerboseEntry").GetBoolean().Should().BeTrue();
    item.GetProperty("verboseRootId").GetString().Should().Be("root-1");
  }

  [Fact]
  public async Task ListAppliesTheFilterAndPagingParameters() {
    var now = DateTimeOffset.UtcNow;
    Seed(Entry("a", now.AddMinutes(-1), sequence: "Collect", queue: "Farm"));
    Seed(Entry("b", now.AddMinutes(-2), sequence: "Fight boss", queue: null, result: StandardLogResults.Failure));
    Seed(Entry("c", now.AddMinutes(-3), sequence: "Fight boss", queue: null));
    using var app = new WebApplicationFactory<Program>();
    var client = Client(app);

    async Task<JsonElement> Get(string query) {
      var response = await client.GetAsync(new Uri("/api/execution-logs/standard" + query, UriKind.Relative)).ConfigureAwait(false);
      response.StatusCode.Should().Be(HttpStatusCode.OK);
      return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false)).RootElement.Clone();
    }

    (await Get("?filterObjectName=farm").ConfigureAwait(false)).GetProperty("items").GetArrayLength().Should().Be(1);
    (await Get("?filterObjectName=boss&filterStatus=failure").ConfigureAwait(false)).GetProperty("items").GetArrayLength().Should().Be(1);
    var page = await Get("?pageSize=2").ConfigureAwait(false);
    page.GetProperty("items").GetArrayLength().Should().Be(2);
    page.GetProperty("nextCursor").GetString().Should().Be("2");
    (await Get("?pageSize=2&cursor=2").ConfigureAwait(false)).GetProperty("items").GetArrayLength().Should().Be(1);
    (await Get("?origin=step-through").ConfigureAwait(false)).GetProperty("items").GetArrayLength().Should().Be(0);
  }

  [Fact]
  public async Task KindInstallListsOnlyTheInstallsAndTheNameFilterReadsTheMessage() {
    var now = DateTimeOffset.UtcNow;
    Seed(Entry("seq", now.AddMinutes(-1)));
    Seed(new StandardLogEntry {
      Id = "install-1",
      Kind = StandardLogKinds.Install,
      StartedAtUtc = now,
      EndedAtUtc = now.AddSeconds(42),
      Result = StandardLogResults.Success,
      Message = "Puzzles on emulator-5554 (apkPure): installed 7.0.315; risk accepted by anna, check missing"
    });
    using var app = new WebApplicationFactory<Program>();
    var client = Client(app);

    var response = await client.GetAsync(new Uri("/api/execution-logs/standard?kind=install&filterObjectName=puzzles", UriKind.Relative)).ConfigureAwait(false);

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    var items = doc.RootElement.GetProperty("items");
    items.GetArrayLength().Should().Be(1);
    items[0].GetProperty("kind").GetString().Should().Be("install");
    items[0].GetProperty("message").GetString().Should().Contain("risk accepted by anna");

    var sequences = await client.GetAsync(new Uri("/api/execution-logs/standard", UriKind.Relative)).ConfigureAwait(false);
    using var seqDoc = JsonDocument.Parse(await sequences.Content.ReadAsStringAsync().ConfigureAwait(false));
    seqDoc.RootElement.GetProperty("items")[0].GetProperty("kind").GetString().Should().Be("sequence");
    seqDoc.RootElement.GetProperty("items").GetArrayLength().Should().Be(1);
  }

  [Theory]
  [InlineData("queue")]
  [InlineData("other")]
  public async Task AnUnknownKindGives400(string kind) {
    using var app = new WebApplicationFactory<Program>();
    var client = Client(app);

    var response = await client.GetAsync(new Uri("/api/execution-logs/standard?kind=" + kind, UriKind.Relative)).ConfigureAwait(false);

    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task ListGives401WithNoToken() {
    using var app = new WebApplicationFactory<Program>();
    var client = Client(app, signedIn: false);

    var response = await client.GetAsync(new Uri("/api/execution-logs/standard", UriKind.Relative)).ConfigureAwait(false);

    response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task SettingsGetAndPutFollowTheContract() {
    using var app = new WebApplicationFactory<Program>();
    var client = Client(app);

    var get = await client.GetAsync(new Uri("/api/execution-logs/settings", UriKind.Relative)).ConfigureAwait(false);
    get.StatusCode.Should().Be(HttpStatusCode.OK);
    using var first = JsonDocument.Parse(await get.Content.ReadAsStringAsync().ConfigureAwait(false));
    first.RootElement.TryGetProperty("verboseEnabled", out _).Should().BeTrue();
    first.RootElement.TryGetProperty("updatedAtUtc", out _).Should().BeTrue();

    var put = await client.PutAsync(new Uri("/api/execution-logs/settings", UriKind.Relative),
      new StringContent("{\"verboseEnabled\": false}", System.Text.Encoding.UTF8, "application/json")).ConfigureAwait(false);
    put.StatusCode.Should().Be(HttpStatusCode.OK);
    using var written = JsonDocument.Parse(await put.Content.ReadAsStringAsync().ConfigureAwait(false));
    written.RootElement.GetProperty("verboseEnabled").GetBoolean().Should().BeFalse();
    written.RootElement.GetProperty("updatedAtUtc").ValueKind.Should().Be(JsonValueKind.String);

    var again = await client.GetAsync(new Uri("/api/execution-logs/settings", UriKind.Relative)).ConfigureAwait(false);
    using var second = JsonDocument.Parse(await again.Content.ReadAsStringAsync().ConfigureAwait(false));
    second.RootElement.GetProperty("verboseEnabled").GetBoolean().Should().BeFalse();
  }

  [Theory]
  [InlineData("{}")]
  [InlineData("{\"verboseEnabled\": null}")]
  [InlineData("{\"verboseEnabled\": \"yes\"}")]
  public async Task SettingsPutWithABodyThatIsNotValidGives400(string body) {
    using var app = new WebApplicationFactory<Program>();
    var client = Client(app);

    var put = await client.PutAsync(new Uri("/api/execution-logs/settings", UriKind.Relative),
      new StringContent(body, System.Text.Encoding.UTF8, "application/json")).ConfigureAwait(false);

    put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task SettingsGive401WithNoToken() {
    using var app = new WebApplicationFactory<Program>();
    var client = Client(app, signedIn: false);

    (await client.GetAsync(new Uri("/api/execution-logs/settings", UriKind.Relative)).ConfigureAwait(false)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    var put = await client.PutAsync(new Uri("/api/execution-logs/settings", UriKind.Relative),
      new StringContent("{\"verboseEnabled\": true}", System.Text.Encoding.UTF8, "application/json")).ConfigureAwait(false);
    put.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }
}
