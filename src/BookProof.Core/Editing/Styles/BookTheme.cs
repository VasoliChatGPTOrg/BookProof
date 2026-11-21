namespace BookProof.Core;

/// <summary>An immutable named-style definition that can cross dialog and worker boundaries.</summary>
public sealed record BookThemeStyle( string Id, string Name, string? Tag, string ClassName, ImmutableSortedDictionary<string, string> Properties )
{
    public override string ToString() => BookStyles.DisplayName( ToStyle() );

    internal static BookThemeStyle Capture( NamedStyle style ) => new( style.Id, style.Name, style.Tag, style.ClassName,
        style.Properties.ToImmutableSortedDictionary( StringComparer.Ordinal ) );

    internal NamedStyle ToStyle() => new( Id, Name, Tag, ClassName, Properties.ToDictionary( StringComparer.Ordinal ) );
}

public sealed record BookTheme( string Id, string Name, ImmutableArray<BookThemeStyle> Styles )
{
    public override string ToString() => BookThemes.DisplayName( this );
}

public enum BookThemeOperation
{
    Apply, Save, Delete
}

public sealed record BookThemeChange( BookThemeOperation Operation, BookTheme Theme );
