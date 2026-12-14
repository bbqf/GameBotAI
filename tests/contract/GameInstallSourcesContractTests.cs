using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.ContractTests.Gamepacks;
using GameBot.Domain.Games;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.GameInstall;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1849, CA1861

namespace GameBot.ContractTests;

/// <summary>Feature 230, contracts/game-install-api.md: the package folder and the saved sources (Advanced).</summary>
public sealed class GameInstallSourcesContractTests : IDisposable {
  private readonly FakeLocator _locator = new();
  private readonly FakeShellFactory _shells = new();
  private readonly FakeGames _games = new();
  private readonly GamepackContractHost _host;
  private string _root = string.Empty;

  public GameInstallSourcesContractTests() {
    _games.Add(new GameArtifact { Id = "game-1", Name = "Puzzles", PackageName = "com.example.game" });
    _host = NewHost(null);
  }

  private GamepackContractHost NewHost(string? packagesFolder) => new(configure: (services, root) => {
    _root = root;
    services.RemoveAll<GameInstallOptions>();
    services.AddSingleton(new GameInstallOptions { StorageRoot = root, IsSupported = true });
    services.RemoveAll<IInstallEmulatorLocator>();
    services.AddSingleton<IInstallEmulatorLocator>(_locator);
    services.RemoveAll<IDeviceInstallShellFactory>();
    services.AddSingleton<IDeviceInstallShellFactory>(_shells);
    services.RemoveAll<IGameRepository>();
    services.AddSingleton<IGameRepository>(_games);
    services.RemoveAll<PackageFolderService>();
    services.AddSingleton(new PackageFolderService(root, packagesFolder));
  });

  public void Dispose() => _host.Dispose();

  private HttpClient Client => _host.Client;

  private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
    JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

  private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string title) {
    response.StatusCode.Should().Be(status);
    response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    var body = await JsonAsync(response);
    body.GetProperty("title").GetString().Should().Be(title);
    body.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();
    body.GetProperty("fixSteps").ValueKind.Should().Be(JsonValueKind.Array);
    body.GetProperty("actions").ValueKind.Should().Be(JsonValueKind.Array);
  }

  private static object Body(string name = "Mirror", string downloadUrl = "https://example.org/game.apk") =>
    new { name, downloadUrl, packageName = "com.example.game", certificateSha256 = (string?)null };

  [Fact]
  public async Task PackageFilesGivesTheFolderAndTheFiles() {
    var response = await Client.GetAsync(new Uri("/api/installs/package-files", UriKind.Relative));

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var body = await JsonAsync(response);
    body.GetProperty("folder").GetString().Should().Be(Path.Combine(_root, "packages"));
    body.GetProperty("files").ValueKind.Should().Be(JsonValueKind.Array);
  }

  [Fact]
  public async Task AMissingConfiguredFolderGivesPackagesFolderMissing() {
    using var host = NewHost(Path.Combine(Path.GetTempPath(), "gb-no-folder-" + Guid.NewGuid().ToString("N")));

    await AssertProblemAsync(await host.Client.GetAsync(new Uri("/api/installs/package-files", UriKind.Relative)), HttpStatusCode.Conflict, "packages_folder_missing");
  }

  [Fact]
  public async Task SourcesFollowTheContract() {
    var created = await Client.PostAsJsonAsync("/api/installs/sources", Body("B mirror"));
    created.StatusCode.Should().Be(HttpStatusCode.Created);
    var source = await JsonAsync(created);
    var id = source.GetProperty("id").GetString()!;
    created.Headers.Location!.ToString().Should().Be("/api/installs/sources/" + id);
    source.GetProperty("downloadUrl").GetString().Should().Be("https://example.org/game.apk");
    (await Client.PostAsJsonAsync("/api/installs/sources", Body("A mirror"))).StatusCode.Should().Be(HttpStatusCode.Created);

    var list = await JsonAsync(await Client.GetAsync(new Uri("/api/installs/sources", UriKind.Relative)));
    list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()).Should().Equal("A mirror", "B mirror");

    await AssertProblemAsync(await Client.PostAsJsonAsync("/api/installs/sources", Body("b MIRROR")), HttpStatusCode.Conflict, "source_name_exists");
    await AssertProblemAsync(await Client.PostAsJsonAsync("/api/installs/sources", Body(downloadUrl: "http://example.org/a.apk")), HttpStatusCode.BadRequest, "validation_error");

    var changed = await Client.PutAsJsonAsync($"/api/installs/sources/{id}", Body("C mirror"));
    changed.StatusCode.Should().Be(HttpStatusCode.OK);
    (await JsonAsync(changed)).GetProperty("name").GetString().Should().Be("C mirror");
    await AssertProblemAsync(await Client.PutAsJsonAsync("/api/installs/sources/none", Body("X")), HttpStatusCode.NotFound, "saved_source_missing");
    await AssertProblemAsync(await Client.PutAsJsonAsync($"/api/installs/sources/{id}", Body("A mirror")), HttpStatusCode.Conflict, "source_name_exists");

    (await Client.DeleteAsync(new Uri($"/api/installs/sources/{id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    await AssertProblemAsync(await Client.DeleteAsync(new Uri($"/api/installs/sources/{id}", UriKind.Relative)), HttpStatusCode.NotFound, "saved_source_missing");
  }

  [Fact]
  public async Task AnInstallFromAMissingSavedSourceGives404() {
    var response = await Client.PostAsJsonAsync("/api/installs", new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "savedSource", savedSourceId = "none" });

    await AssertProblemAsync(response, HttpStatusCode.NotFound, "saved_source_missing");
  }

  [Fact]
  public async Task AnInstallWithANameOutsideTheFolderGives400() {
    var response = await Client.PostAsJsonAsync("/api/installs", new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "local", fileNames = new[] { "../x.apk" } });

    await AssertProblemAsync(response, HttpStatusCode.BadRequest, "file_outside_folder");
  }
}
