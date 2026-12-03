using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

/// <summary>An immutable named-style definition shared by themes and optimization suggestions.</summary>
public sealed record NamedStyleSnapshot( string Id, string Name, string? Tag, string ClassName, ImmutableSortedDictionary<string, string> Properties )
{
    public override string ToString() => BookStyles.DisplayName( ToStyle() );

    [ JsonIgnore ] public string Css => ToStyle().Css;

    internal static NamedStyleSnapshot Capture( NamedStyle style ) => new( style.Id, style.Name, style.Tag, style.ClassName,
        style.Properties.ToImmutableSortedDictionary( StringComparer.Ordinal ) );

    internal NamedStyle ToStyle() => new( Id, Name, Tag, ClassName, Properties.ToDictionary( StringComparer.Ordinal ) );
}
