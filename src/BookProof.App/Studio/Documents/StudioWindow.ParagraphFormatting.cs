using AngleSharp.Dom;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private int UpdateParagraphFormatting( DesignDocument model, ParagraphSelection selection, IElement inspected )
    {
        var formatting = ParagraphFormatting.Read( model, State.ViewFor( selection.Side, selection.Path ).Selection, selection.Index );
        var characters = formatting.Count == 1 ? WithAuthoredFontSize( model, inspected, selection.Path ) : null;
        _inspectedCharacters = characters;
        string? Shown( string property ) => characters is not null ? characters.GetValueOrDefault( property ) : formatting.Count > 1 && formatting.Values[ property ] is { Mixed: false } value ? value.Value : null;
        ShowSelectionCharacters( Session.BookFor( selection.Side ), Shown( CssProperties.FontFamily ), Shown( CssProperties.FontSize ) );
        foreach ( var ( property, control ) in _inspector.Formatting )
        {
            if ( formatting.Count == 0 )
            {
                control.Text = InspectorPanel.NoValue;
                continue;
            }
            var value = formatting.Values[ property ];
            control.Text = value.Mixed ? UiText.MixedFormattingValues : value.Value ?? UiText.Inherited;
        }
        return formatting.Count;
    }

    /// <summary>
    /// The inspected element's formatting with its font size as authored. A size the element declares itself keeps its
    /// unit, so the size choice shows 1.1em instead of the pixels it computes to and a step continues on that unit's
    /// ladder; an inherited size stays computed.
    /// </summary>
    private static IReadOnlyDictionary<string, string> WithAuthoredFontSize( DesignDocument model, IElement inspected, string path )
    {
        var computed = model.Formatting( inspected );
        var size = CssInspection.Inspect( model, inspected, path ).FirstOrDefault( property => property.Property == CssProperties.FontSize );
        if ( size is not { InheritedFrom: null, Specified: { Length: > 0 } authored } )
            return computed;
        return new Dictionary<string, string>( computed, StringComparer.Ordinal )
        {
            [ CssProperties.FontSize ] = authored
        };
    }

    private static ( string Property, string Label, string Name )[] ParagraphFormattingFields =>
    [
        ( CssProperties.FontFamily, UiText.FontFamily, "StudioParagraphFont" ),
        ( CssProperties.FontSize, UiText.FontSize, "StudioParagraphSize" ),
        ( CssProperties.LineHeight, UiText.LineHeight, "StudioParagraphSpacing" ),
        ( CssProperties.TextAlign, UiText.Alignment, "StudioParagraphAlignment" ),
        ( CssProperties.MarginLeft, UiText.LeftIndent, "StudioParagraphLeftIndent" ),
        ( CssProperties.MarginRight, UiText.RightIndent, "StudioParagraphRightIndent" ),
        ( CssProperties.TextIndent, UiText.FirstLineIndent, "StudioParagraphFirstLineIndent" ),
        ( CssProperties.MarginTop, UiText.SpaceBefore, "StudioParagraphSpaceBefore" ),
        ( CssProperties.MarginBottom, UiText.SpaceAfter, "StudioParagraphSpaceAfter" )
    ];
}
