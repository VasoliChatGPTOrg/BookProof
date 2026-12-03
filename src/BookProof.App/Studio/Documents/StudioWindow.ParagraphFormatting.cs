using AngleSharp.Dom;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private int UpdateParagraphFormatting( DesignDocument model, ParagraphSelection selection, IElement inspected )
    {
        var formatting = ParagraphFormatting.Read( model, State.ViewFor( selection.Side, selection.Path ).Selection, selection.Index );
        // One paragraph has one cascade to explain; several only say where their values differ.
        ImmutableArray<CssPropertyInspection> cascade = formatting.Count == 1 ? CssInspection.Inspect( model, inspected, selection.Path ) : [];
        var characters = formatting.Count == 1 ? WithAuthoredFontSize( model, inspected, cascade ) : null;
        _inspectedCharacters = characters;
        string? Shown( string property ) => characters is not null ? characters.GetValueOrDefault( property ) : formatting.Count > 1 && formatting.Values[ property ] is { Mixed: false } value ? value.Value : null;
        ShowSelectionCharacters( Session.BookFor( selection.Side ), Shown( CssProperties.FontFamily ), Shown( CssProperties.FontSize ) );
        foreach ( var ( property, control ) in _inspector.Formatting )
        {
            if ( formatting.Count == 0 )
            {
                control.Text = InspectorPanel.NoValue;
                ShowValueSource( control, null, false );
                continue;
            }
            var value = formatting.Values[ property ];
            control.Text = value.Mixed ? UiText.MixedFormattingValues : value.Value ?? UiText.Inherited;
            ShowValueSource( control, cascade.FirstOrDefault( entry => entry.Property == property ), value.Mixed );
        }
        return formatting.Count;
    }

    /// <summary>
    /// Marks where a shown value comes from and says so in its tip: an ancestor it is inherited from, the rule that
    /// declares it, or the element's own style attribute, which is a local override of its styles.
    /// </summary>
    private static void ShowValueSource( TextBlock control, CssPropertyInspection? property, bool mixed )
    {
        var applied = property?.Declarations.FirstOrDefault( declaration => declaration.Applied );
        var inherited = property?.InheritedFrom is not null;
        var local = !inherited && applied?.Selector == MarkupAttributes.Style;
        control.Classes.Set( "studio-property-inherited", inherited );
        control.Classes.Set( "studio-property-local", local );
        control.Classes.Set( "studio-property-mixed", mixed );
        ToolTip.SetTip( control,
            property switch
            {
                { InheritedFrom: { } ancestor } => UiText.Format( UiText.PropertySourceInherited, ancestor, property.Specified ),
                _ when local => UiText.Format( UiText.PropertySourceLocal, applied!.Value ),
                _ when applied is not null => UiText.Format( UiText.PropertySourceRule, applied.Selector, applied.Origin, applied.Line, applied.Value ),
                _ => UiText.ParagraphFormattingValuesHelp
            } );
    }

    /// <summary>
    /// The inspected element's formatting with its font size as authored. A size the element declares itself keeps its
    /// unit, so the size choice shows 1.1em instead of the pixels it computes to and a step continues on that unit's
    /// ladder; an inherited size stays computed.
    /// </summary>
    private static IReadOnlyDictionary<string, string> WithAuthoredFontSize( DesignDocument model, IElement inspected, ImmutableArray<CssPropertyInspection> cascade )
    {
        var computed = model.Formatting( inspected );
        var size = cascade.FirstOrDefault( property => property.Property == CssProperties.FontSize );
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
