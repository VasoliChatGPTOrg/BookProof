using System.Collections.Immutable;
using System.Security;
using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>One captioned figure of the book. A figure without a unique identifier in its document has no link target.</summary>
public sealed record FigureEntry( string Path, string? Id, string Label );

/// <summary>
/// The generated list of figures: every captioned figure in spine order, with the author's own caption as label. The list
/// is one marked section of one document; generating it again replaces that section only and leaves handwritten text alone.
/// </summary>
public static class FigureList
{
    public const string SectionId = "bp-list-of-figures";

    /// <summary>Captioned figures of the whole book in reading order, nested figures included with their own captions.</summary>
    public static ImmutableArray<FigureEntry> Discover( Book book, CancellationToken ct = default )
    {
        var entries = ImmutableArray.CreateBuilder<FigureEntry>();
        foreach ( var document in book.Documents )
        {
            ct.ThrowIfCancellationRequested();
            var ids = document.Dom.All
                .Select( element => element.Id )
                .Where( id => !string.IsNullOrEmpty( id ) )
                .GroupBy( id => id!, StringComparer.Ordinal )
                .ToDictionary( group => group.Key, group => group.Count(), StringComparer.Ordinal );
            foreach ( var figure in document.Dom.QuerySelectorAll( HtmlTags.Figure ) )
            {
                var caption = figure.Children.FirstOrDefault( child => child.LocalName == HtmlTags.FigureCaption );
                var label = string.Join( ' ', ( caption?.TextContent ?? "" ).Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
                if ( label.Length == 0 )
                    continue;
                var id = figure.Id is { Length: > 0 } declared && ids[ declared ] == 1 ? declared : null;
                entries.Add( new( document.Path, id, label ) );
            }
        }
        return entries.ToImmutable();
    }

    /// <summary>
    /// Writes the list into <paramref name="source"/>: over the existing generated section, or after the body-level block
    /// that holds the caret. Links are relative to <paramref name="path"/>; a figure without a target is listed as text.
    /// </summary>
    public static SourceStructureResult Apply( string source, string path, int anchor, int active, string heading, IReadOnlyList<FigureEntry> figures, CancellationToken ct = default )
    {
        if ( figures.Count == 0 )
        {
            throw new InvalidDataException( ErrorText.TheBookHasNoCaptionedFigures );
        }
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        var markup = Markup( path, heading, figures );
        if ( elements.FirstOrDefault( element => element.InBody && element.Id == SectionId ) is { } existing )
        {
            var replaced = SourceText.ApplyEdits( source, [ ( existing.Start, existing.End - existing.Start, markup ) ], ct );
            return new( replaced, existing.Start, existing.Start + markup.Length );
        }

        var body = elements.FirstOrDefault( element => element.Local == HtmlTags.Body && element.Namespace == XmlNamespaces.Xhtml )
            ?? throw new InvalidDataException( ErrorText.PlaceTheCaretInsideAnXHTMLElementOrSelect );
        var caret = Math.Max( anchor, active );
        var block = elements
            .Where( element => element.InBody && element.Depth == body.Depth + 1 && element.Start <= caret && element.End >= caret )
            .LastOrDefault();
        var at = block?.End ?? body.CloseStart;
        var inserted = SourceText.ApplyEdits( source, [ ( at, 0, markup ) ], ct );
        return new( inserted, at, at + markup.Length );
    }

    private static string Markup( string path, string heading, IReadOnlyList<FigureEntry> figures )
    {
        var markup = new StringBuilder();
        // The identifier alone marks the section: validation profiles refuse classes they do not list.
        markup.Append( "<section id=\"" ).Append( SectionId ).Append( "\">" );
        markup.Append( "<h2>" ).Append( SecurityElement.Escape( heading ) ).Append( "</h2><ol>" );
        foreach ( var figure in figures )
        {
            var label = SecurityElement.Escape( figure.Label );
            if ( figure.Id is null )
            {
                markup.Append( "<li>" ).Append( label ).Append( "</li>" );
                continue;
            }
            var target = figure.Path == path ? "" : SourceNavigation.Relative( path, figure.Path );
            markup.Append( "<li><a href=\"" ).Append( SecurityElement.Escape( target + "#" + Uri.EscapeDataString( figure.Id ) ) ).Append( "\">" ).Append( label ).Append( "</a></li>" );
        }
        return markup.Append( "</ol></section>" ).ToString();
    }
}
