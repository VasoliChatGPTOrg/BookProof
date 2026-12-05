using System.Globalization;
using AngleSharp.Dom;
using PeachBrackets;

namespace Vipl.BookProof.Print;

/// <summary>An entry of the contents in the flow: its label, its level and the ID of the flow element it leads to, or null when it leads nowhere.</summary>
internal sealed record PrintContentsTarget( string Label, int Level, string? ElementId );

/// <summary>
/// The contents of a print output in the flow (#458): the pages that list the entries with the page each leads to, and
/// where each entry landed once the flow is laid out. The engine writes the page numbers itself and lays the flow out
/// again until they stand, so a contents list that moves the pages after it still names the pages of the final layout.
/// </summary>
internal static class PrintContentsPages
{
    private const string PageClass = "bookproof-contents", EntryClass = "bookproof-contents-entry";

    /// <summary>How far an entry is indented for each level below the first, in ems.</summary>
    private const double LevelIndentEms = 1.5;

    /// <summary>The style of the printed contents: one line for each entry, its page at the right edge.</summary>
    internal const string Style = "." + PageClass + " h1 { break-after: avoid } ." + EntryClass + " { text-indent: 0; text-align: left; margin-top: 0; margin-bottom: 0.2em; hyphens: none } ."
        + EntryClass + " a { color: inherit; text-decoration: none } ." + EntryClass + " a::after { content: target-counter(attr(href), page); float: right }";

    /// <summary>The entries with the flow elements they lead to.</summary>
    internal static ImmutableArray<PrintContentsTarget> Resolve( PrintContents contents, PrintAnchors anchors, IReadOnlyDictionary<string, string> sectionIds ) => [ .. contents.Entries
        .Select( entry => new PrintContentsTarget( entry.Label, entry.Level, entry.Fragment is null ? sectionIds.GetValueOrDefault( entry.Path ) : anchors.Find( entry.Path, entry.Fragment ) ) ) ];

    /// <summary>The printed contents as a document of the flow: a heading with the title, where the profile gives one, and a line for each entry.</summary>
    internal static IElement Page( IDocument flow, string title, ImmutableArray<PrintContentsTarget> targets, string id )
    {
        var page = flow.CreateElement( PrintFlow.DocumentElement );
        page.Id = id;
        page.ClassName = PageClass;
        if ( title.Length > 0 )
        {
            var heading = flow.CreateElement( HtmlTags.Heading1 );
            heading.TextContent = title;
            page.AppendChild( heading );
        }

        foreach ( var target in targets )
        {
            var line = flow.CreateElement( HtmlTags.Paragraph );
            line.ClassName = EntryClass;
            line.SetAttribute( MarkupAttributes.Style, string.Create( CultureInfo.InvariantCulture, $"margin-left: {( target.Level - 1 ) * LevelIndentEms}em" ) );
            INode label = flow.CreateTextNode( target.Label );
            if ( target.ElementId is { } elementId )
            {
                var link = flow.CreateElement( HtmlTags.Anchor );
                link.SetAttribute( MarkupAttributes.Href, "#" + elementId );
                link.AppendChild( label );
                label = link;
            }

            line.AppendChild( label );
            page.AppendChild( line );
        }

        return page;
    }

    /// <summary>
    /// Where each entry landed: the first line of text in the laid-out flow that belongs to the element the entry leads
    /// to or to anything after it in the flow, because an element without text of its own, such as a document that
    /// opens with a picture, starts where the text after it starts or, without any, on the last page.
    /// </summary>
    /// <param name="document">The laid-out flow.</param>
    /// <param name="targets">The entries with the flow elements they lead to.</param>
    /// <param name="order">The position of every flow element ID in the flow.</param>
    internal static ImmutableArray<PrintContentsLine> Locate( HtmlDocument document, ImmutableArray<PrintContentsTarget> targets, IReadOnlyDictionary<string, int> order )
    {
        if ( targets.IsEmpty )
            return [];

        // For every position in the flow, the earliest place on the pages of a line at or after it.
        var lines = document.Pages
            .SelectMany( page => document.GetTextRuns( page.Index ).Select( run => ( Page: page.Index, Top: run.Bounds.Y, run.ElementId ) ) )
            .Where( line => line.ElementId is not null && order.ContainsKey( line.ElementId ) )
            .Select( line => ( Position: order[ line.ElementId! ], line.Page, line.Top ) )
            .OrderByDescending( line => line.Position )
            .ToArray();
        var earliest = new ( int Position, int Page, double Top )[ lines.Length ];
        for ( var index = 0; index < lines.Length; index ++ )
        {
            var line = lines[ index ];
            earliest[ index ] = index > 0 && ( earliest[ index - 1 ].Page, earliest[ index - 1 ].Top ).CompareTo( ( line.Page, line.Top ) ) < 0
                ? ( line.Position, earliest[ index - 1 ].Page, earliest[ index - 1 ].Top )
                : line;
        }

        var lastPage = document.Pages.Count - 1;
        return [ .. targets.Select( target =>
        {
            if ( target.ElementId is null || !order.TryGetValue( target.ElementId, out var position ) )
                return new PrintContentsLine( target.Label, target.Level, null, 0 );

            // The lines are ordered from the end of the flow, so the last of them at or after the position holds the earliest place.
            var found = Array.FindLastIndex( earliest, line => line.Position >= position );
            return found < 0 ? new( target.Label, target.Level, lastPage, 0 ) : new PrintContentsLine( target.Label, target.Level, earliest[ found ].Page, earliest[ found ].Top );
        } ) ];
    }
}
