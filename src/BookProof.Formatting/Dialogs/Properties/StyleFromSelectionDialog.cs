namespace Vipl.BookProof.Formatting;

/// <summary>The new style's name and the local properties the user checked for it.</summary>
public sealed record StyleFromSelectionChoice( string Name, ImmutableDictionary<string, string> Properties );

/// <summary>
/// Previews the new style's selector and offers each local property of the selection; mixed values and values that
/// override the current style are named, and only checked properties enter the definition.
/// </summary>
public sealed class StyleFromSelectionDialog( StyleSeed seed, TextBox name ) : CssPropertyDialog(
    FormattingText.RibbonCreateStyleFromSelection,
    FormattingText.Format( FormattingText.StyleFromSelectionHelp, seed.Selector, BookStyles.DisplayName( seed.Template ) ),
    FormattingText.CreateStyleAction,
    [ .. seed.Properties.Select( property => new ParagraphFormatField( property.Property, Label( property ), property.Mixed ? null : property.Values[ 0 ], property.Mixed ) ) ],
    Row( Text( FormattingText.StyleName ), name ) )
{
    public StyleFromSelectionDialog( StyleSeed seed, string suggestedName ) : this( seed, new TextBox
    {
        Name = "StyleFromSelectionName",
        Text = suggestedName,
        MaxLength = BookStyles.MaximumNameLength
    } )
    {
    }

    protected override object? Result() => Candidate is { } properties
        ? new StyleFromSelectionChoice( string.IsNullOrWhiteSpace( name.Text ) ? FormattingText.NewStyle : name.Text.Trim(), properties )
        : null;

    private static string Label( StyleSeedProperty property ) => property switch
    {
        { Mixed: true } => FormattingText.Format( FormattingText.MixedStylePropertyValues, property.Property, string.Join( ", ", property.Values ) ),
        { Overrides: true } => FormattingText.Format( FormattingText.StyleSeedOverrides, property.Property, property.Inherited ),
        _ => property.Property
    };
}
