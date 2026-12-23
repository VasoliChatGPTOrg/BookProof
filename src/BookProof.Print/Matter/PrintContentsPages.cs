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
    private const string PageClass = "bookproof-contents", EntryClass = "bookproof-contents-entry", PageNumberClass = "bookproof-contents-page";

    /// <summary>The attribute of an entry's page element that names the place the entry leads to, which its page number is counted for.</summary>
    private const string TargetAttribute = "data-bookproof-target";

    /// <summary>The attribute that holds the page label an entry prints where the labels are not the page numbers (#589).</summary>
    private const string PageLabelAttribute = "data-bookproof-page";

    /// <summary>How far an entry is indented for each level below the first, in ems.</summary>
    private const double LevelIndentEms = 1.5;

    /// <summary>
    /// The style of the printed contents: one line for each entry, leader dots to its page at the end of the line (#589), which
    /// is the left edge in a language written from right to left (#618). The page is the engine's own page number of the place,
    /// or the label the entry states, and nothing where that is empty. The page stands in an element of its own behind the
    /// entry's link, so the layout reads the label and the page as two texts rather than one word across the leader.
    /// </summary>
    internal static readonly string Style = "." + PageClass + " h1 { break-after: avoid !important } ." + EntryClass
        + " { text-indent: 0 !important; text-align: start !important; margin-top: 0 !important; margin-bottom: 0.2em !important; hyphens: none !important } ."
        + EntryClass + " a { color: inherit; text-decoration: none } " + PageNumberStyle( PageNumberClass, "leader(dotted) \" \" " );

    /// <summary>
    /// The rules of a page element of the given class: the engine's page number of the place the element names, after
    /// <paramref name="lead"/>, or the label the element states, and nothing where that is empty (#589, #595).
    /// </summary>
    internal static string PageNumberStyle( string pageClass, string lead ) =>
        "." + pageClass + "::before { content: " + lead + "target-counter(attr(" + TargetAttribute + "), page) } ."
        + pageClass + "[" + PageLabelAttribute + "]::before { content: " + lead + "attr(" + PageLabelAttribute + ") } ."
        + pageClass + "[" + PageLabelAttribute + "=\"\"]::before { content: none }";

    /// <summary>The page element of an entry that leads to <paramref name="elementId"/>: its page number, or <paramref name="pageLabel"/> where one is given.</summary>
    internal static IElement PageNumber( IDocument flow, string pageClass, string elementId, string? pageLabel )
    {
        var pageNumber = flow.CreateElement( HtmlTags.Span );
        pageNumber.ClassName = pageClass;
        pageNumber.SetAttribute( TargetAttribute, "#" + elementId );
        if ( pageLabel is not null )
        {
            pageNumber.SetAttribute( PageLabelAttribute, pageLabel );
        }

        return pageNumber;
    }

    /// <summary>The entries with the flow elements they lead to.</summary>
    internal static ImmutableArray<PrintContentsTarget> Resolve( PrintContents contents, PrintAnchors anchors, IReadOnlyDictionary<string, string> sectionIds ) => [ .. contents.Entries
        .Select( entry => new PrintContentsTarget( entry.Label, entry.Level, entry.Fragment is null ? sectionIds.GetValueOrDefault( entry.Path ) : anchors.Find( entry.Path, entry.Fragment ) ) ) ];

    /// <summary>
    /// The printed contents as a document of the flow: a heading with the title, where the profile gives one, and a line
    /// for each entry. <paramref name="pageLabels"/> holds the label each entry prints, in the order of the entries; empty,
    /// the entries print the engine's page numbers.
    /// </summary>
    internal static IElement Page( IDocument flow, string title, ImmutableArray<PrintContentsTarget> targets, ImmutableArray<string> pageLabels, string id )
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

        foreach ( var ( target, index ) in targets.Select( ( target, index ) => ( target, index ) ) )
        {
            var line = flow.CreateElement( HtmlTags.Paragraph );
            line.ClassName = EntryClass;
            line.SetAttribute( MarkupAttributes.Style, string.Create( CultureInfo.InvariantCulture, $"margin-inline-start: {( target.Level - 1 ) * LevelIndentEms}em !important" ) );
            if ( target.ElementId is not { } elementId )
            {
                line.AppendChild( flow.CreateTextNode( target.Label ) );
                page.AppendChild( line );
                continue;
            }

            var link = flow.CreateElement( HtmlTags.Anchor );
            link.SetAttribute( MarkupAttributes.Href, "#" + elementId );
            link.TextContent = target.Label;
            line.AppendChild( link );
            line.AppendChild( PageNumber( flow, PageNumberClass, elementId, index < pageLabels.Length ? pageLabels[ index ] : null ) );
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
