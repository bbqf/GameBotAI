using GameBot.Domain.Emulators;
using GameBot.Service.Services.Emulators;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace GameBot.Service.Swagger;

/// <summary>
/// Feature 240: the request member of the close limit is a JSON value in the code, so this filter publishes its type and
/// its range.
/// </summary>
internal sealed class IdleCloseSchemaFilter : ISchemaFilter {
  public void Apply(OpenApiSchema schema, SchemaFilterContext context) {
    if (context.Type != typeof(SaveIdleCloseRequest) || schema.Properties is null) return;
    if (!schema.Properties.ContainsKey("idleCloseMinutes")) return;

    schema.Properties["idleCloseMinutes"] = new OpenApiSchema {
      Type = "integer",
      Format = "int32",
      Minimum = IdleCloseSettings.MinMinutes,
      Maximum = IdleCloseSettings.MaxMinutes,
      Description = "The close limit in minutes. The default is 20. The value 0 turns the function off."
    };
  }
}
