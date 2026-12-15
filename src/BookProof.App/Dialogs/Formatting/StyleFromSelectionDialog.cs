using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs.Formatting;

/// <summary>The new style's name and the local properties the user checked for it.</summary>
internal sealed record StyleFromSelectionChoice( string Name, ImmutableDictionary<string, string> Properties );

/// <summary>
/// Previews the new style's selector and offers each local property of the selection; mixed values and values that
/// override the current style are named, and only checked properties enter the definition.
/// </summary>
internal sealed class StyleFromSelectionDialog( StyleSeed seed, TextBox name ) : CssPropertyDialog(
    FormattingText.RibbonCreateStyleFromSelection,
    UiText.Format( FormattingText.StyleFromSelectionHelp, seed.Selector, BookStyles.DisplayName( seed.Template ) ),
    FormattingText.CreateStyleAction,
    [ .. seed.Properties.Select( property => new ParagraphFormatField( property.Property, Label( property ), property.Mixed ? null : property.Values[ 0 ], property.Mixed ) ) ],
    Row( Text( FormattingText.StyleName ), name ) )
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
        ? new StyleFromSelectionChoice( string.IsNullOrWhiteSpace( name.Text ) ? FormattingText.NewStyle : name.Text.Trim(), properties )
        : null;

    private static string Label( StyleSeedProperty property ) => property switch
    {
        { Mixed: true } => UiText.Format( FormattingText.MixedStylePropertyValues, property.Property, string.Join( ", ", property.Values ) ),
        { Overrides: true } => UiText.Format( FormattingText.StyleSeedOverrides, property.Property, property.Inherited ),
        _ => property.Property
    };
}
