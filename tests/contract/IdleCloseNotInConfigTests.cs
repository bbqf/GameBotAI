using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.ContractTests.Gamepacks;
using Xunit;

#pragma warning disable CA2007, CA2000

namespace GameBot.ContractTests;

/// <summary>Feature 240 (FR-023): the configuration answers do not contain the close limit.</summary>
public sealed class IdleCloseNotInConfigTests : IDisposable {
  private readonly GamepackContractHost _host = new();

  public void Dispose() => _host.Dispose();

  [Fact]
  public async Task TheConfigurationAnswersDoNotContainTheCloseLimit() {
    using var body = new StringContent("{\"idleCloseMinutes\": 1234}", Encoding.UTF8, "application/json");
    var saved = await _host.Client.PutAsync(new Uri("/api/emulators/idle-close", UriKind.Relative), body);
    saved.StatusCode.Should().Be(HttpStatusCode.OK);

    foreach (var path in new[] { "/api/config", "/api/config/files" }) {
      var response = await _host.Client.GetAsync(new Uri(path, UriKind.Relative));
      var text = await response.Content.ReadAsStringAsync();

      response.StatusCode.Should().Be(HttpStatusCode.OK, path);
      text.Should().NotContainEquivalentOf("idleClose").And.NotContainEquivalentOf("idle-close").And.NotContain("1234", path);
    }
  }
}
