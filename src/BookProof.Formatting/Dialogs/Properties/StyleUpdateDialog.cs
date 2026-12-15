namespace Vipl.BookProof.Formatting;

public sealed class StyleUpdateDialog( StyleUpdatePreview preview ) : CssPropertyDialog(
    FormattingText.Format( FormattingText.UpdateStyleToMatchSelection, preview.Name ),
    FormattingText.Format( FormattingText.StyleUpdateHelp, preview.Name, preview.Selector, preview.Paragraphs, preview.Consumers ),
    FormattingText.UpdateNamedStyle,
    [ .. preview.Properties.Select( property => new ParagraphFormatField( property.Property,
        property.Mixed ? FormattingText.Format( FormattingText.MixedStylePropertyValues, property.Property,
            string.Join( ", ", property.Values.Select( value => value ?? ControlsText.Inherited ) ) ) : property.Property,
        property.Mixed ? null : property.Values[ 0 ],
        property.Mixed ) ) ] );
