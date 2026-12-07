using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameBot.IntegrationTests.Queues;

/// <summary>
/// Feature 226 (T020): the delete of a queue also deletes its saved resume state.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class QueueDeleteResumeStateTests {
  public QueueDeleteResumeStateTests() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    TestEnvironment.PrepareCleanDataDir();
  }

  [Fact]
  public async Task DeletingAQueueDeletesItsResumeStateFile() {
    using var app = new WebApplicationFactory<Program>();
    using var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    var created = await client.PostAsJsonAsync(new Uri("/api/queues", UriKind.Relative), new { name = "Farm", emulatorSerial = "emu-1" }).ConfigureAwait(true);
    created.StatusCode.Should().Be(HttpStatusCode.Created);
    var id = JsonDocument.Parse(await created.Content.ReadAsStringAsync().ConfigureAwait(true)).RootElement.GetProperty("id").GetString()!;

    var store = (FileQueueResumeStateStore)app.Services.GetRequiredService<IQueueResumeStateStore>();
    await store.SaveAsync(new QueueResumeState { QueueId = id, TemplateId = "t1" }).ConfigureAwait(true);
    var file = Path.Combine(store.FolderPath, id + ".json");
    File.Exists(file).Should().BeTrue();

    (await client.DeleteAsync(new Uri($"/api/queues/{id}", UriKind.Relative)).ConfigureAwait(true)).StatusCode.Should().Be(HttpStatusCode.NoContent);

    File.Exists(file).Should().BeFalse();
  }
}
