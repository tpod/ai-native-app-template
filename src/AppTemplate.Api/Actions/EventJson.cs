using System.Text.Json;
using System.Text.Json.Serialization;
using AppTemplate.Domain.Common;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions;

/// <summary>
/// Writes event payloads as history keeps them: the app's own JSON, with every moment in UTC. The app's options do not
/// get this converter themselves, because the OpenAPI document would then lose the format of every moment.
/// </summary>
public sealed class EventJson(IOptions<JsonOptions> json)
{
    /// <summary>For <see cref="IDomainEvent"/> payloads only.</summary>
    public JsonSerializerOptions Options { get; } = new(json.Value.SerializerOptions) { Converters = { new UtcMoment() } };

    private sealed class UtcMoment : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.GetDateTimeOffset();

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.UtcDateTime);
    }
}
