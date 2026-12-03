namespace Vipl.BookProof.App.Dialogs.Formatting;

internal sealed class StyleUpdateDialog( StyleUpdatePreview preview ) : CssPropertyDialog(
    UiText.Format( UiText.UpdateStyleToMatchSelection, preview.Name ),
    UiText.Format( UiText.StyleUpdateHelp, preview.Name, preview.Selector, preview.Paragraphs, preview.Consumers ),
    UiText.UpdateNamedStyle,
    [ .. preview.Properties.Select( property => new ParagraphFormatField( property.Property,
        property.Mixed ? UiText.Format( UiText.MixedStylePropertyValues, property.Property,
            string.Join( ", ", property.Values.Select( value => value ?? UiText.Inherited ) ) ) : property.Property,
        property.Mixed ? null : property.Values[ 0 ],
        property.Mixed ) ) ] )
{
}
