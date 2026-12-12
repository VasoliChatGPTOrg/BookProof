using AngleSharp.Dom;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Markup;

namespace Vipl.BookProof.Ribbon;

/// <summary>Contextual tabs for one editor. Keep only the matching identities, never a selected document node.</summary>
public sealed class RibbonContext
{
    private readonly HashSet<StudioRibbonTab> _available = [];

    public static bool Supports( StudioRibbonTab tab ) =>
        tab is StudioRibbonTab.Table or StudioRibbonTab.Image or StudioRibbonTab.Link or StudioRibbonTab.Footnote or StudioRibbonTab.Source;

    public bool Contains( StudioRibbonTab tab ) => _available.Contains( tab );

    /// <summary>Include surrounding objects as well as the selection itself, for example a note link in a table cell.</summary>
    public void Update( IElement? selected, bool editingSource )
    {
        _available.Clear();
        if ( editingSource )
        {
            _available.Add( StudioRibbonTab.Source );
        }
        for ( var element = selected; element is not null; element = element.ParentElement )
        {
            var types = element.GetAttribute( MarkupAttributes.EpubType );
            var role = element.GetAttribute( MarkupAttributes.Role );
            if ( NoteSemantics.IsNote( types, role ) || NoteSemantics.IsReference( types, role ) )
            {
                _available.Add( StudioRibbonTab.Footnote );
            }
            switch ( element.LocalName )
            {
                case HtmlTags.Table:
                    _available.Add( StudioRibbonTab.Table );
                    break;
                case HtmlTags.Image or HtmlTags.Figure:
                    _available.Add( StudioRibbonTab.Image );
                    break;
                case HtmlTags.Anchor when element.HasAttribute( MarkupAttributes.Href ):
                    _available.Add( StudioRibbonTab.Link );
                    break;
            }
        }
    }
}
