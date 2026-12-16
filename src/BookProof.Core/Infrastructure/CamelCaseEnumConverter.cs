using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

/// <summary>Writes an enum value by its camel-case member name; a generated JSON contract names its converters by type.</summary>
public sealed class CamelCaseEnumConverter<TEnum>() : JsonStringEnumConverter<TEnum>( JsonNamingPolicy.CamelCase ) where TEnum : struct, Enum;
