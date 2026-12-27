using System.Text.Json.Serialization;

namespace CleanTemplate.DataAccess.ExternalApis.OpenMeteo;

/// <summary>
/// Asks the compiler to generate the JSON parsing code for the listed types, so nothing has to
/// inspect them with reflection at runtime. Refit's generated clients need a context like this.
/// Add a [JsonSerializable] line for every new request or response type.
/// </summary>
[JsonSerializable(typeof(OpenMeteoForecastResponse))]
internal sealed partial class OpenMeteoJsonContext : JsonSerializerContext;
