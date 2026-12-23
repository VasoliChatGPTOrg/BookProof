using System.Globalization;
using AngleSharp.Dom;
using PeachBrackets;
using PeachBrackets.Text;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>An entry of the printed index in the flow: its term, the letter group it stands in and the flow elements of the occurrences whose pages it names.</summary>
internal sealed record PrintIndexTarget( string Term, string? Letter, ImmutableArray<string> ElementIds );

/// <summary>
/// The printed index in the flow: its entries, the occurrence each element of an occurrence belongs to (the occurrence
/// and every element inside it, by ID) and the IDs of the elements that hold an occurrence, whose lines are searched for it.
/// </summary>
internal sealed record PrintIndexFlow( ImmutableArray<PrintIndexTarget> Entries, FrozenDictionary<string, string> OccurrenceOf, FrozenSet<string> Holders )
{
    public static PrintIndexFlow None { get; } = new( [], FrozenDictionary<string, string>.Empty, FrozenSet<string>.Empty );
}

/// <summary>
/// The printed index of a print output in the flow (#595). It takes the place of the entry lists of the book's index
/// section in the flow's copy of that document, so the section's own heading and notes stay; a book without an index
/// section gets it as a document of its own behind the last one, under the index heading of the profile. Either section
/// is an index for assistive technology (<c>epub:type="index"</c>, <c>role="doc-index"</c>) and the printed list an Index
/// element of a tagged PDF. The entries of each letter follow a heading of that letter. Each entry is its term followed by
/// a link to every occurrence, which shows the page of the occurrence: the engine's page number while the final labels
/// are not known, then the label of the final page, each label once for an entry. The book itself is never changed.
/// </summary>
internal static class PrintIndexPages
{
    private const string IndexClass = "bookproof-index", EntryClass = "bookproof-index-entry", PageClass = "bookproof-index-page", LetterClass = "bookproof-index-letter";

    /// <summary>The separator of the tokens of a <c>role</c> attribute.</summary>
    private const char RoleSeparator = ' ';

    /// <summary>What stands between an entry's term and its first page, and between its pages.</summary>
    private const string LocatorSeparator = ", ";

    /// <summary>How far the lines after the first of a long entry are indented, in ems.</summary>
    private const double HangingIndentEms = 1.5;

    /// <summary>
    /// The style of the printed index: one entry for each paragraph, its further lines indented from the side its language starts
    /// at (#618), the pages as plain text, a bold letter heading kept with the entry after it, and the list an Index structure
    /// element of a tagged PDF.
    /// </summary>
    internal static readonly string Style = string.Create( CultureInfo.InvariantCulture,
        $".{EntryClass} {{ text-indent: -{HangingIndentEms}em !important; margin: 0 0 0.2em !important; margin-inline-start: {HangingIndentEms}em !important; text-align: start !important; hyphens: none !important }} "
        + $".{EntryClass} a {{ color: inherit; text-decoration: none }} .{LetterClass} {{ font-weight: bold; text-indent: 0 !important; text-align: start !important; margin: 0.8em 0 0.2em 0 !important; "
        + $"break-after: avoid !important }} .{IndexClass} {{ -peachpdf-pdf-tag-type: Index }} " )
        + PrintContentsPages.PageNumberStyle( PageClass, "" );

    /// <summary>
    /// Empties the index section of a document for the printed index: its entry lists and groups are taken out and an
    /// empty holder with the given ID takes the place of the first of them, or ends the section where it has none.
    /// Returns false where the document has no index section.
    /// </summary>
    internal static bool MakeRoom( IDocument document, string holderId )
    {
        var section = document.Body?.Descendants<IElement>().FirstOrDefault( element => NoteSemantics.HasType( element.GetAttribute( MarkupAttributes.EpubType ), NoteSemantics.Index ) );
        if ( section is null )
            return false;

        MarkAsIndex( section );
        var holder = Holder( document, holderId );
        var lists = section.Descendants<IElement>()
            .Where( element => IsEntryList( element ) && !element.Ancestors<IElement>().Any( ancestor => section.Contains( ancestor ) && ancestor != section && IsEntryList( ancestor ) ) )
            .ToArray();
        if ( lists is [ var first, .. ] )
        {
            first.Before( holder );
        }
        else
        {
            section.AppendChild( holder );
        }

        foreach ( var list in lists )
        {
            list.Remove();
        }

        return true;

        static bool IsEntryList( IElement element ) =>
            NoteSemantics.HasType( element.GetAttribute( MarkupAttributes.EpubType ), NoteSemantics.IndexEntryList ) || NoteSemantics.HasType( element.GetAttribute( MarkupAttributes.EpubType ), NoteSemantics.IndexGroup );
    }

    /// <summary>
    /// The section of a printed index the book has no section for: an index (<c>epub:type="index"</c>,
    /// <c>role="doc-index"</c>) with the heading, where one is given, and an empty holder with the given ID.
    /// </summary>
    internal static IElement Section( IDocument document, string title, string holderId )
    {
        var section = document.CreateElement( HtmlTags.Section );
        section.SetAttribute( MarkupAttributes.EpubType, NoteSemantics.Index );
        MarkAsIndex( section );
        if ( title.Length > 0 )
        {
            var heading = document.CreateElement( HtmlTags.Heading1 );
            heading.TextContent = title;
            section.AppendChild( heading );
        }

        section.AppendChild( Holder( document, holderId ) );
        return section;
    }

    /// <summary>Gives a section of the flow the role of an index where it does not state it, keeping the roles it states.</summary>
    private static void MarkAsIndex( IElement section )
    {
        var roles = section.GetAttribute( MarkupAttributes.Role );
        if ( NoteSemantics.HasType( roles, NoteSemantics.IndexRole ) )
            return;

        section.SetAttribute( MarkupAttributes.Role, string.IsNullOrWhiteSpace( roles ) ? NoteSemantics.IndexRole : roles.Trim() + RoleSeparator + NoteSemantics.IndexRole );
    }

    /// <summary>An empty holder of the printed index with the given ID, in the given document.</summary>
    private static IElement Holder( IDocument document, string id )
    {
        var holder = document.CreateElement( HtmlTags.Div );
        holder.Id = id;
        holder.ClassName = IndexClass;
        return holder;
    }

    /// <summary>The entries with the flow elements of their occurrences; an occurrence the flow does not hold is a finding and named by no page.</summary>
    internal static ImmutableArray<PrintIndexTarget> Resolve( PrintIndex index, PrintAnchors anchors, ImmutableArray<PrintFinding>.Builder findings ) => [ .. index.Entries.Select( entry =>
    {
        var ids = entry.Locators.Select( locator => anchors.Find( locator.Path, locator.Id ) ).ToArray();
        if ( ids.Any( id => id is null ) )
        {
            findings.Add( new( PrintFindingKind.IndexEntryUnresolved, ErrorText.Format( PrintText.PrintIndexLocatorLeadsNowhere, entry.Term ) ) );
        }

        return new PrintIndexTarget( entry.Term, entry.Letter, [ .. ids.OfType<string>() ] );
    } ) ];

    /// <summary>The entries with what the layout needs to find their occurrences: the elements inside each occurrence and the elements around it.</summary>
    internal static PrintIndexFlow Map( IDocument flow, ImmutableArray<PrintIndexTarget> targets )
    {
        var occurrenceOf = new Dictionary<string, string>( StringComparer.Ordinal );
        var holders = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var id in targets.SelectMany( target => target.ElementIds ) )
        {
            if ( flow.GetElementById( id ) is not { } occurrence )
                continue;

            foreach ( var element in occurrence.Descendants<IElement>().Prepend( occurrence ).Where( element => !string.IsNullOrEmpty( element.Id ) ) )
            {
                occurrenceOf.TryAdd( element.Id!, id );
            }

            holders.UnionWith( occurrence.Ancestors<IElement>().Select( element => element.Id ).OfType<string>().Where( ancestor => ancestor.Length > 0 ) );
        }

        return new( targets, occurrenceOf.ToFrozenDictionary( StringComparer.Ordinal ), holders.ToFrozenSet( StringComparer.Ordinal ) );
    }

    /// <summary>
    /// Where each occurrence of the printed index landed, in the order of the entries and their occurrences: the page and
    /// top of the first line that holds a character of it, found through the element each character of a line of its
    /// holders was written in. An occurrence the layout holds no character of has no page.
    /// </summary>
    internal static ImmutableArray<PrintContentsLine> Locate( HtmlDocument document, PrintIndexFlow index )
    {
        if ( index.OccurrenceOf.Count == 0 )
            return [ .. index.Entries.SelectMany( entry => entry.ElementIds.Select( _ => new PrintContentsLine( entry.Term, 1, null, 0 ) ) ) ];

        var found = new Dictionary<string, ( int Page, double Top )>( StringComparer.Ordinal );
        var runs = document.TextRuns;
        for ( var runIndex = 0; runIndex < runs.Count; runIndex ++ )
        {
            var run = runs[ runIndex ];
            if ( run.ElementId is null || !index.Holders.Contains( run.ElementId ) )
                continue;

            for ( var character = 0; character < run.Text.Length; character ++ )
            {
                if ( document.GetElementAt( new TextPosition( runIndex, character ) )?.Id is { } id && index.OccurrenceOf.TryGetValue( id, out var occurrence ) )
                {
                    found.TryAdd( occurrence, ( run.PageIndex, run.Bounds.Y ) );
                }
            }
        }

        return [ .. index.Entries.SelectMany( entry => entry.ElementIds.Select( id => found.TryGetValue( id, out var place )
            ? new PrintContentsLine( entry.Term, 1, place.Page, place.Top )
            : new PrintContentsLine( entry.Term, 1, null, 0 ) ) ) ];
    }

    /// <summary>
    /// Fills the holder with a line for each entry, the first entry of each letter after a heading of that letter.
    /// <paramref name="pageLabels"/> holds the label of every occurrence in the order of the entries and their
    /// occurrences; empty, the pages show the engine's page numbers.
    /// </summary>
    internal static void Fill( IElement holder, ImmutableArray<PrintIndexTarget> targets, ImmutableArray<string> pageLabels )
    {
        var flow = holder.Owner!;
        var position = 0;
        string? letter = null;
        foreach ( var target in targets )
        {
            if ( target.Letter is { } heading && heading != letter )
            {
                var letterLine = flow.CreateElement( HtmlTags.Paragraph );
                letterLine.ClassName = LetterClass;
                letterLine.TextContent = heading;
                holder.AppendChild( letterLine );
            }

            letter = target.Letter ?? letter;
            var line = flow.CreateElement( HtmlTags.Paragraph );
            line.ClassName = EntryClass;
            line.AppendChild( flow.CreateTextNode( target.Term ) );
            var shown = new HashSet<string>( StringComparer.Ordinal );
            foreach ( var elementId in target.ElementIds )
            {
                var label = position < pageLabels.Length ? pageLabels[ position ] : null;
                position ++;

                // A page is named once for an entry, and a page without a label is not named.
                if ( label is not null && ( label.Length == 0 || !shown.Add( label ) ) )
                    continue;

                var link = flow.CreateElement( HtmlTags.Anchor );
                link.SetAttribute( MarkupAttributes.Href, "#" + elementId );
                link.AppendChild( PrintContentsPages.PageNumber( flow, PageClass, elementId, label ) );
                line.AppendChild( flow.CreateTextNode( LocatorSeparator ) );
                line.AppendChild( link );
            }

            holder.AppendChild( line );
        }
    }
}
