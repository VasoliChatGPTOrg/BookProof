using AngleSharp.Css.Dom;
using AngleSharp.Dom;

namespace Vipl.BookProof.Print;

/// <summary>
/// The notes a book hides because reading systems open them in a window of their own (#689). A print has no such window, so a note the
/// print moves to the foot of a page or into a collection is shown; one that stays at its source stays as the book has it. A note the
/// book shows keeps the display its author gave it. Rules inside a media query are not looked at.
/// </summary>
internal static class PrintHiddenNotes
{
    private const string ShownAttribute = "data-bookproof-shown-note";

    /// <summary>The style of a note the book hides: a block, or an item where it is one of a list.</summary>
    internal const string Style = "[" + ShownAttribute + "] { display: block !important } " + HtmlTags.ListItem + "[" + ShownAttribute + "] { display: list-item !important }";

    /// <summary>Marks each note of a document of the flow that the book hides, found by its place in the source.</summary>
    internal static void Show( IReadOnlyCollection<IElement> notes, string path, string source, IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
    {
        if ( notes.Count == 0 )
            return;

        using var model = DesignDocument.WithResources( source, path, resources );
        var cascade = CssInspection.StylesheetCascade( model, path );
        var places = notes.ToLookup( DesignDocument.SourceStart );
        foreach ( var element in model.Body?.Descendants<IElement>() ?? [] )
        {
            if ( DesignDocument.SourceStart( element ) is not { } start || !places.Contains( start ) || !Hides( element ) )
                continue;

            foreach ( var note in places[ start ] )
            {
                note.SetAttribute( ShownAttribute, "" );
            }
        }

        return;

        bool Hides( IElement element )
        {
            var stated = cascade( element, CssProperties.Display );
            var own = element.GetStyle()?.GetPropertyValue( CssProperties.Display );
            var display = stated is { Important: true } || string.IsNullOrEmpty( own ) ? stated?.Value : own;
            return display is null ? element.HasAttribute( MarkupAttributes.Hidden ) : CssProperties.HidesContent( display, null );
        }
    }
}
