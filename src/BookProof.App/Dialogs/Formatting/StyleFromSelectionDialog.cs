namespace Vipl.BookProof.App.Dialogs.Formatting;

/// <summary>The new style's name and the local properties the user checked for it.</summary>
internal sealed record StyleFromSelectionChoice( string Name, ImmutableDictionary<string, string> Properties );

/// <summary>
/// Previews the new style's selector and offers each local property of the selection; mixed values and values that
/// override the current style are named, and only checked properties enter the definition.
/// </summary>
internal sealed class StyleFromSelectionDialog( StyleSeed seed, TextBox name ) : CssPropertyDialog(
    UiText.RibbonCreateStyleFromSelection,
    UiText.Format( UiText.StyleFromSelectionHelp, seed.Selector, BookStyles.DisplayName( seed.Template ) ),
    UiText.CreateStyleAction,
    [ .. seed.Properties.Select( property => new ParagraphFormatField( property.Property, Label( property ), property.Mixed ? null : property.Values[ 0 ], property.Mixed ) ) ],
    StudioControls.Row( StudioControls.Text( UiText.StyleName ), name ) )
{
    internal StyleFromSelectionDialog( StyleSeed seed, string suggestedName ) : this( seed, new TextBox
    {
        Name = "StyleFromSelectionName",
        Text = suggestedName,
        MaxLength = BookStyles.MaximumNameLength
    } )
    {
    }

    protected override object? Result() => Candidate is { } properties
        ? new StyleFromSelectionChoice( string.IsNullOrWhiteSpace( name.Text ) ? UiText.NewStyle : name.Text.Trim(), properties )
        : null;

    private static string Label( StyleSeedProperty property ) => property switch
    {
        { Mixed: true } => UiText.Format( UiText.MixedStylePropertyValues, property.Property, string.Join( ", ", property.Values ) ),
        { Overrides: true } => UiText.Format( UiText.StyleSeedOverrides, property.Property, property.Inherited ),
        _ => property.Property
    };
}
