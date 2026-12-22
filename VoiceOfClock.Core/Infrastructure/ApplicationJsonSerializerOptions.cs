using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace VoiceOfClock.Core.Infrastructure;

public static class ApplicationJsonSerializerOptions
{
    public static JsonSerializerOptions Default { get; } = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };
}