using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs.Formatting;

internal sealed class StyleUpdateDialog( StyleUpdatePreview preview ) : CssPropertyDialog(
    UiText.Format( FormattingText.UpdateStyleToMatchSelection, preview.Name ),
    UiText.Format( FormattingText.StyleUpdateHelp, preview.Name, preview.Selector, preview.Paragraphs, preview.Consumers ),
    FormattingText.UpdateNamedStyle,
    [ .. preview.Properties.Select( property => new ParagraphFormatField( property.Property,
        property.Mixed ? UiText.Format( FormattingText.MixedStylePropertyValues, property.Property,
            string.Join( ", ", property.Values.Select( value => value ?? UiText.Inherited ) ) ) : property.Property,
        property.Mixed ? null : property.Values[ 0 ],
        property.Mixed ) ) ] );
