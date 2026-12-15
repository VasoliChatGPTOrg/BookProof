namespace Vipl.BookProof.Formatting;

public sealed record BookTheme( string Id, string Name, ImmutableArray<NamedStyleSnapshot> Styles )
{
    public override string ToString() => BookThemes.DisplayName( this );
}

public enum BookThemeOperation
{
    Apply, Save, Delete
}

public sealed record BookThemeChange( BookThemeOperation Operation, BookTheme Theme );
