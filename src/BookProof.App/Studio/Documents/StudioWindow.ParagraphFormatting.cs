using AngleSharp.Dom;
using Vipl.BookProof.Formatting;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private int UpdateParagraphFormatting( DesignDocument model, ParagraphSelection selection, IElement inspected )
    {
        var formatting = ParagraphFormatting.Read( model, State.ViewFor( selection.Side, selection.Path ).Selection, selection.Index );
        // One paragraph has one cascade to explain; several only say where their values differ.
        var cascade = formatting.Count == 1 ? CssInspection.Inspect( model, inspected, selection.Path ) : [];
        var characters = formatting.Count == 1 ? WithAuthoredFontSize( inspected, cascade ) : null;
        _inspectedCharacters = characters;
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
            control.Text = value.Mixed ? FormattingText.MixedFormattingValues : value.Value ?? UiText.Inherited;
            ShowValueSource( control, cascade.FirstOrDefault( entry => entry.Property == property ), value.Mixed );
        }
        return formatting.Count;
        string? Shown( string property ) => characters is not null ? characters.GetValueOrDefault( property ) : formatting.Count > 1 && formatting.Values[ property ] is { Mixed: false } value ? value.Value : null;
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
        control.Classes.Set( StudioClasses.PropertyInherited, inherited );
        control.Classes.Set( StudioClasses.PropertyLocal, local );
        control.Classes.Set( StudioClasses.PropertyMixed, mixed );
        ToolTip.SetTip( control,
            property switch
            {
                { InheritedFrom: { } ancestor } => UiText.Format( FormattingText.PropertySourceInherited, ancestor, property.Specified ),
                _ when local => UiText.Format( FormattingText.PropertySourceLocal, applied!.Value ),
                _ when applied is not null => UiText.Format( FormattingText.PropertySourceRule, applied.Selector, applied.Origin, applied.Line, applied.Value ),
                _ => UiText.ParagraphFormattingValuesHelp
            } );
    }

    /// <summary>
    /// The inspected element's formatting with its font size as authored. A size the element declares itself keeps its
    /// unit, so the size choice shows 1.1em instead of the pixels it computes to and a step continues on that unit's
    /// ladder; an inherited size stays computed.
    /// </summary>
    private static IReadOnlyDictionary<string, string> WithAuthoredFontSize( IElement inspected, ImmutableArray<CssPropertyInspection> cascade )
    {
        var computed = DesignDocument.Formatting( inspected );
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
        ( CssProperties.FontFamily, FormattingText.FontFamily, "StudioParagraphFont" ),
        ( CssProperties.FontSize, UiText.FontSize, "StudioParagraphSize" ),
        ( CssProperties.LineHeight, UiText.LineHeight, "StudioParagraphSpacing" ),
        ( CssProperties.TextAlign, UiText.Alignment, "StudioParagraphAlignment" ),
        ( CssProperties.MarginLeft, FormattingText.LeftIndent, "StudioParagraphLeftIndent" ),
        ( CssProperties.MarginRight, FormattingText.RightIndent, "StudioParagraphRightIndent" ),
        ( CssProperties.TextIndent, FormattingText.FirstLineIndent, "StudioParagraphFirstLineIndent" ),
        ( CssProperties.MarginTop, FormattingText.SpaceBefore, "StudioParagraphSpaceBefore" ),
        ( CssProperties.MarginBottom, FormattingText.SpaceAfter, "StudioParagraphSpaceAfter" )
    ];
}
