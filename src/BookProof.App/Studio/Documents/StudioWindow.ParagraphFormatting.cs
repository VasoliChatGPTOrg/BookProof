using AngleSharp.Dom;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private int UpdateParagraphFormatting( DesignDocument model, ParagraphSelection selection, IElement inspected )
    {
        var formatting = ParagraphFormatting.Read( model, State.ViewFor( selection.Side, selection.Path ).Selection, selection.Index );
        var characters = formatting.Count == 1 ? model.Formatting( inspected ) : null;
        string? Shown( string property ) => characters is not null ? characters.GetValueOrDefault( property ) : formatting.Count > 1 && formatting.Values[ property ] is { Mixed: false } value ? value.Value : null;
        ShowSelectionCharacters( Session.BookFor( selection.Side ), Shown( CssProperties.FontFamily ), Shown( CssProperties.FontSize ) );
        foreach ( var ( property, control ) in _paragraphFormattingControls )
        {
            if ( formatting.Count == 0 )
            {
                control.Text = NoInspectorValue;
                continue;
            }
            var value = formatting.Values[ property ];
            control.Text = value.Mixed ? UiText.MixedFormattingValues : value.Value ?? UiText.Inherited;
        }
        return formatting.Count;
    }

    private static ( string Property, string Label, string Name )[] ParagraphFormattingFields =>
    [
        ( CssProperties.FontFamily, UiText.Font, "StudioParagraphFont" ),
        ( CssProperties.FontSize, UiText.Size, "StudioParagraphSize" ),
        ( CssProperties.LineHeight, UiText.LineSpacing, "StudioParagraphSpacing" ),
        ( CssProperties.TextAlign, UiText.Alignment, "StudioParagraphAlignment" ),
        ( CssProperties.MarginLeft, UiText.LeftIndent, "StudioParagraphLeftIndent" ),
        ( CssProperties.MarginRight, UiText.RightIndent, "StudioParagraphRightIndent" ),
        ( CssProperties.TextIndent, UiText.FirstLineIndent, "StudioParagraphFirstLineIndent" ),
        ( CssProperties.MarginTop, UiText.SpaceBefore, "StudioParagraphSpaceBefore" ),
        ( CssProperties.MarginBottom, UiText.SpaceAfter, "StudioParagraphSpaceAfter" )
    ];
}
