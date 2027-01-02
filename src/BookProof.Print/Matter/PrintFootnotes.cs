using System.Globalization;
using AngleSharp.Dom;
using PeachBrackets;
using PeachDrawing.PDF;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>A footnote set at the foot of a page, its source document, its first call and the text to find in the print.</summary>
internal sealed record PrintPlacedFootnote( string Path, string CallId, string TargetFragment, string Excerpt, string Letters );

/// <summary>
/// Sets the footnotes of the flow's documents where the profile's <see cref="PrintNoteSettings"/> say (#460, #594), in the
/// flow's copies of the documents; the book itself is never changed. A footnote is a note a document marks as one that a
/// note reference of the same document calls. At the foot of the page a note moves to just after its first call and
/// becomes a <c>float: footnote</c>, which the engine sets at the foot of the page that call lands on, without numbers of
/// its own; what that page has no room for goes on at the foot of the next pages (#418). Collected behind its chapter or behind the book, it leaves the text in the order of its first call and stands
/// in a collection of endnotes under the notes heading and, behind the book, under the title of its chapter, with a
/// backlink to its call where it has none. Numbering changes the first run of digits of each call and of the backlinks
/// that return to it. Every note keeps its IDs and source anchors; endnotes, uncalled notes and notes in other documents
/// stay where the author put them. Each flow is built with its own instance, which counts the numbers and holds the
/// notes collected behind the book.
/// </summary>
internal sealed class PrintFootnotes( IDocument flow, PrintNoteSettings settings )
{
    private const string CallParagraph = "data-bookproof-call-paragraph";

    /// <summary>The attribute that marks a note the flow places at the foot of a page.</summary>
    private const string FootnoteAttribute = "data-bookproof-footnote";

    /// <summary>
    /// The style the flow gives the notes it places: the engine's footnotes without the engine's own numbers. The engine
    /// sets a note on the page of its call's box, so the call keeps a box of no size, which shows nothing (#594): an empty
    /// call has no place, and the engine then sets every note on the first page. The page note area already supplies
    /// vertical spacing. Source block margins can push a detached body below its reserved band (#765).
    /// </summary>
    internal const string Style = "[" + CallParagraph + "] { break-inside: auto !important; page-break-inside: auto !important } "
        + "[" + FootnoteAttribute + "] { float: footnote !important; margin-top: 0 !important; margin-bottom: 0 !important } [" + FootnoteAttribute
        + "]::footnote-call { content: counter(footnote) !important; font-size: 0 !important } [" + FootnoteAttribute + "]::footnote-marker { content: \"\" !important }";

    private const string CollectionClass = "bookproof-notes", ChapterClass = "bookproof-notes-chapter", BacklinkClass = "bookproof-note-backlink";

    /// <summary>The style of collected footnotes: set apart from the text they follow, the title of each chapter kept with its first note, the backlinks as plain numbers.</summary>
    internal const string CollectedStyle = "." + CollectionClass + " { display: block !important; margin-top: 2em !important } ." + ChapterClass + " { break-after: avoid !important } ." + BacklinkClass
        + " { color: inherit; text-decoration: none }";

    private const char FragmentStart = '#';

    /// <summary>The elements that state the direction of their text.</summary>
    private const string Directed = "[" + MarkupAttributes.Direction + "]";

    /// <summary>The brackets around a call's label that its backlink leaves out, so a call [1] returns from a note that starts with 1.</summary>
    private static readonly char[] LabelBrackets = [ '[', ']', '(', ')' ];

    /// <summary>How much of the text of a footnote a finding quotes.</summary>
    private const int ExcerptLength = 60;

    /// <summary>The fewest letters of a footnote on a page after which it goes on: fewer are no evidence that it stands there.</summary>
    private const int FewestContinuedLetters = 4;

    /// <summary>How many letters at the end of a part may belong to what follows it on the page, such as a page number that reads like the note goes on.</summary>
    private const int CoincidentLetters = 4;

    private readonly List<( string? Chapter, INode[] Notes )> _endOfBook = [];

    private readonly List<PrintPlacedFootnote> _placed = [];

    private int _number;

    /// <summary>
    /// Numbers the footnotes of a document whose references already point into the flow and, at the foot of the page, sets
    /// each one just after its first call. Per chapter, the numbers start again with each document. The notes that leave their
    /// place are shown where the source of the document hides them (#689).
    /// </summary>
    internal void Prepare( IDocument document, string path, string source, IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
    {
        if ( settings.Numbering != PrintNoteNumbering.Source )
        {
            Number( document );
        }

        if ( settings.Placement == PrintNotePlacement.AtSource )
            return;

        var called = Called( document );
        PrintHiddenNotes.Show( [ .. called.Select( call => call.Note ) ], path, source, resources );
        if ( settings.Collects )
            return;

        foreach ( var ( reference, note ) in called )
        {
            note.SetAttribute( FootnoteAttribute, "" );
            PlaceAfterCall( reference, note );
            var text = Normalized( note.TextContent );
            var targetFragment = reference.GetAttribute( MarkupAttributes.Href )![ 1 .. ];
            _placed.Add( new( path, reference.Id!, targetFragment, text.Length <= ExcerptLength ? text : text[ .. ExcerptLength ] + "…", LettersAndDigits( text ) ) );
        }
    }

    /// <summary>
    /// Move the block note outside inline formatting before the engine separates its body from its call.
    /// Keep the call styled and reopen any trailing formatting without duplicating source anchors. The paragraph
    /// can span pages because the engine reserves the note alongside the call line itself (#418).
    /// </summary>
    private static void PlaceAfterCall( IElement reference, IElement note )
    {
        var insertion = reference;
        while ( insertion.ParentElement is { } parent && HtmlGrammar.EditableInline.Contains( parent.LocalName ) )
        {
            if ( insertion.NextSibling is not null )
            {
                var continuation = ( IElement ) parent.Clone( false );
                continuation.RemoveAttribute( MarkupAttributes.Id );
                while ( insertion.NextSibling is { } next )
                {
                    continuation.Append( next );
                }

                parent.After( continuation );
            }

            insertion = parent;
        }

        if ( insertion.ParentElement is { LocalName: HtmlTags.Paragraph } paragraph )
        {
            paragraph.SetAttribute( CallParagraph, "" );
        }

        insertion.After( note );
    }

    /// <summary>The footnotes set at the foot of a page, in the order of the flow.</summary>
    internal ImmutableArray<PrintPlacedFootnote> Placed => [ .. _placed ];

    /// <summary>
    /// Reports footnotes missing from the PDF (#594) or printed on another page than their first call (#588).
    /// The PDF's text layer establishes where the note was printed: it is what a reader finds, and holds nothing but what is on the page.
    /// </summary>
    internal static IEnumerable<PrintFinding> PlacementFindings( ImmutableArray<PrintPlacedFootnote> placed, HtmlDocument document, ImmutableArray<byte> pdf )
    {
        if ( placed.IsEmpty )
            return [];

        var source = PdfPageSource.Open( [ .. pdf ] );
        var pages = Enumerable.Range( 0, source.PageCount ).Select( page => LettersAndDigits( source.GetText( page ).Text ) ).ToArray();
        var printed = string.Concat( pages );
        var links = document.Annotations.Links.ToLookup( link => link.Anchor, StringComparer.Ordinal );
        return placed
            .Select( note => Finding( note, printed, pages, LinkedPages( note ) ) )
            .OfType<PrintFinding>();

        ( int Call, int Note )? LinkedPages( PrintPlacedFootnote note )
        {
            // A link to the same note on a later page might be a repeated call. Confirm the element at the link.
            var matches = links[ note.TargetFragment ]
                .Where( link => link.Destination is not null && document.GetElementAt( link.PageIndex,
                    link.Bounds.X + link.Bounds.Width / 2, link.Bounds.Y + link.Bounds.Height / 2 )?.Id == note.CallId )
                .Select( link => ( link.PageIndex, link.Destination!.Value.PageIndex ) )
                .Distinct()
                .Take( 2 )
                .ToArray();
            return matches is [ var linked ] ? linked : null;
        }
    }

    /// <summary>
    /// A displaced footnote needs both a known first call and one unambiguous occurrence of its text on a PDF page. A footnote that goes on at the foot of the
    /// next pages (#418) stands on the page where it begins.
    /// </summary>
    internal static PrintFinding? Finding( PrintPlacedFootnote note, string printed, IReadOnlyList<string> pages, ( int Call, int Note )? linkedPages )
    {
        var isWhole = printed.Contains( note.Letters, StringComparison.Ordinal );
        var continued = isWhole ? null : FirstPageOfContinued( note.Letters, pages );
        if ( !isWhole && continued is null )
            return new( PrintFindingKind.FootnoteNotPrinted, ErrorText.Format( PrintText.PrintFootnoteNotPrinted, note.Excerpt, note.Path ), note.Path );

        if ( linkedPages is not { } linked || linked.Call == linked.Note || note.Letters.Length == 0 )
            return null;

        var printedPage = continued;
        for ( var page = 0; page < pages.Count; page ++ )
        {
            var offset = pages[ page ].IndexOf( note.Letters, StringComparison.Ordinal );
            if ( offset < 0 )
                continue;
            if ( printedPage is not null || offset != pages[ page ].LastIndexOf( note.Letters, StringComparison.Ordinal ) )
                return null;

            printedPage = page;
        }

        return printedPage == linked.Note
            ? new( PrintFindingKind.FootnoteOnDifferentPage, ErrorText.Format( PrintText.PrintFootnoteOnDifferentPage, note.Excerpt, note.Path, linked.Note + 1, linked.Call + 1 ), note.Path, linked.Note )
            : null;
    }

    /// <summary>
    /// The page on which a footnote begins that goes on over the pages after it, or null where the pages do not hold all of its letters. Every page holds the
    /// part that follows the one of the page before, so a line that is missing, repeated or out of order leaves the footnote incomplete (#418).
    /// </summary>
    internal static int? FirstPageOfContinued( string letters, IReadOnlyList<string> pages )
    {
        for ( var first = 0; first < pages.Count - 1; first ++ )
        {
            HashSet<int> reached = [ 0 ];
            foreach ( var page in pages.Skip( first ) )
            {
                if ( reached.Any( start => page.Contains( letters[ start .. ], StringComparison.Ordinal ) ) )
                    return first;

                reached = [ .. reached.SelectMany( start => EndsOfPart( letters, start, page ) ) ];
                if ( reached.Count == 0 )
                    break;
            }
        }

        return null;
    }

    /// <summary>Where the part of a footnote that begins at an offset can end on a page: with the longest text found there, or a few letters before.</summary>
    private static IEnumerable<int> EndsOfPart( string letters, int start, string page )
    {
        var ( found, missing ) = ( 0, letters.Length - start );
        while ( missing - found > 1 )
        {
            var length = ( found + missing ) / 2;
            if ( page.Contains( letters.Substring( start, length ), StringComparison.Ordinal ) )
            {
                found = length;
            }
            else
            {
                missing = length;
            }
        }

        return Enumerable.Range( 0, CoincidentLetters + 1 )
            .Select( fewer => found - fewer )
            .Where( length => length >= FewestContinuedLetters )
            .Select( length => start + length );
    }

    /// <summary>
    /// The letters and digits of a text in lower case, with ligatures and other compatibility forms decomposed, which a
    /// printed text holds whatever its line breaks, hyphens, spaces and letter case.
    /// </summary>
    internal static string LettersAndDigits( string text ) => LettersAndDigits( text, !OperatingSystem.IsBrowser() );

    /// <summary>
    /// Issue #567: the browser runtime has no compatibility normalization and throws for it, so there the Unicode ligatures are
    /// spelled out from the print's own table and the text is composed instead. A printed text and the notes it is compared with
    /// both go through the same folding.
    /// </summary>
    internal static string LettersAndDigits( string text, bool compatibilityNormalization )
    {
        var letters = new StringBuilder( text.Length );
        Span<char> utf16 = stackalloc char[ 2 ];
        var folded = compatibilityNormalization
            ? text.Normalize( NormalizationForm.FormKC )
            : PrintFontStyle.DecomposeLigatures( text ).Normalize( NormalizationForm.FormC );
        foreach ( var rune in folded.AsSpan().EnumerateRunes() )
        {
            if ( !Rune.IsLetterOrDigit( rune ) )
                continue;
            var length = Rune.ToLowerInvariant( rune ).EncodeToUtf16( utf16 );
            letters.Append( utf16[ .. length ] );
        }

        return letters.ToString();
    }

    /// <summary>
    /// Takes the collected footnotes of a document out of its text, in the order of their first calls, each with a backlink
    /// to that call. Behind the chapter, returns their collection in the flow for the end of the document's element; behind
    /// the book, keeps them for <see cref="CollectedBehindBook"/> and returns null, as it does where nothing is collected.
    /// </summary>
    internal IElement? Collect( IDocument document )
    {
        var called = settings.Collects ? Called( document ) : [];
        if ( called.Count == 0 )
            return null;

        foreach ( var ( reference, note ) in called )
        {
            AddBacklink( document, reference, note );

            // Behind the book a note stands outside its document, so it keeps the direction it has from there (#618).
            if ( note.Closest( Directed )?.GetAttribute( MarkupAttributes.Direction ) is { } direction )
            {
                note.SetAttribute( MarkupAttributes.Direction, direction );
            }

            note.Remove();
        }

        INode[] notes = [ .. called.Select( call => flow.Import( call.Note ) ) ];
        if ( settings.Placement == PrintNotePlacement.EndOfChapter )
            return Collection( HtmlTags.Heading2, notes );

        _endOfBook.Add( ( ChapterTitle( document ), notes ) );
        return null;
    }

    /// <summary>The footnotes collected behind the book, under the title of each chapter, or null where none were collected.</summary>
    internal IElement? CollectedBehindBook()
    {
        if ( _endOfBook.Count == 0 )
            return null;

        var collection = Collection( HtmlTags.Heading1, [] );
        foreach ( var ( chapter, notes ) in _endOfBook )
        {
            if ( chapter is not null )
            {
                collection.AppendChild( Heading( HtmlTags.Heading2, ChapterClass, chapter ) );
            }

            collection.Append( notes );
        }

        return collection;
    }

    /// <summary>
    /// What a reader of the printed book cannot follow (#594): each note reference whose link leads to no element of the
    /// flow, or out of it, and each one whose ID several elements of its document carry, with the document it stands in.
    /// </summary>
    internal static IEnumerable<PrintFinding> Problems( IDocument flow, string documentPathAttribute, PrintRepeatedIds repeated )
    {
        return flow.Body!.QuerySelectorAll( HtmlTags.Anchor )
            .Where( IsReference )
            .Select( InspectReference )
            .OfType<PrintFinding>();

        PrintFinding? InspectReference( IElement reference )
        {
            var href = reference.GetAttribute( MarkupAttributes.Href ) ?? "";
            var target = href.StartsWith( FragmentStart ) ? Uri.UnescapeDataString( href[ 1 .. ] ) : null;
            var carriers = target is not null && flow.GetElementById( target ) is not null ? repeated.Carriers( target ) : 0;
            if ( carriers == 1 )
                return null;

            var label = Normalized( reference.TextContent );
            var path = reference.Closest( "[" + documentPathAttribute + "]" )?.GetAttribute( documentPathAttribute ) ?? "";
            return carriers == 0
                ? new( PrintFindingKind.NoteReferenceUnresolved, ErrorText.Format( PrintText.PrintNoteReferenceUnresolved, label, path ), path )
                : new( PrintFindingKind.NoteTargetDuplicated, ErrorText.Format( PrintText.PrintNoteTargetDuplicated, label, path, carriers ), path );
        }
    }

    /// <summary>
    /// Gives each numbered call of a footnote the number of its note, in the order of the notes' first numbered calls, and
    /// the same number to the backlinks of the note that return to the call. A call without digits keeps its symbol.
    /// </summary>
    private void Number( IDocument document )
    {
        if ( settings.Numbering == PrintNoteNumbering.PerChapter )
        {
            _number = 0;
        }

        var numbers = new Dictionary<IElement, string>();
        foreach ( var ( reference, note ) in Calls( document ).Where( call => call.Reference.TextContent.Any( char.IsAsciiDigit ) ) )
        {
            if ( !numbers.TryGetValue( note, out var label ) )
            {
                label = ( ++ _number ).ToString( CultureInfo.InvariantCulture );
                numbers.Add( note, label );
            }

            ReplaceFirstNumber( reference, label );
            foreach ( var backlink in note.QuerySelectorAll( HtmlTags.Anchor ).Where( link => link.GetAttribute( MarkupAttributes.Href ) == FragmentStart + reference.Id ) )
            {
                ReplaceFirstNumber( backlink, label );
            }
        }
    }

    /// <summary>Replaces the first run of ASCII digits of an element's text, which may span no markup, with the given number.</summary>
    private static void ReplaceFirstNumber( IElement element, string number )
    {
        var text = element.Descendants<IText>().FirstOrDefault( node => node.Data.Any( char.IsAsciiDigit ) );
        if ( text is null )
            return;

        var start = text.Data.AsSpan().IndexOfAnyInRange( '0', '9' );
        var end = start;
        while ( end < text.Data.Length && char.IsAsciiDigit( text.Data[ end ] ) )
        {
            end ++;
        }

        text.Data = text.Data[ .. start ] + number + text.Data[ end .. ];
    }

    /// <summary>
    /// Starts a collected note with a link back to its call, showing the call's label, unless the note already links back
    /// to it or holds a backlink of its own. The link stands in the note's first paragraph, or in the note itself.
    /// </summary>
    private static void AddBacklink( IDocument document, IElement reference, IElement note )
    {
        var target = FragmentStart + reference.Id;
        if ( note.QuerySelectorAll( HtmlTags.Anchor ).Any( link => link.GetAttribute( MarkupAttributes.Href ) == target || IsBacklink( link ) ) )
            return;

        var backlink = document.CreateElement( HtmlTags.Anchor );
        backlink.SetAttribute( MarkupAttributes.Href, target );
        backlink.SetAttribute( MarkupAttributes.EpubType, NoteSemantics.Backlink );
        backlink.SetAttribute( MarkupAttributes.Role, NoteSemantics.BacklinkRole );
        backlink.ClassName = BacklinkClass;
        backlink.TextContent = Normalized( reference.TextContent ).Trim( LabelBrackets ) is { Length: > 0 } label ? label : NoteSemantics.BacklinkLabel;
        var holder = note.FirstElementChild is { LocalName: HtmlTags.Paragraph } paragraph ? paragraph : note;
        holder.Prepend( backlink, document.CreateTextNode( " " ) );
    }

    /// <summary>A collection of endnotes in the flow with the notes heading, where the profile names one, as its first element.</summary>
    private IElement Collection( string headingTag, IEnumerable<INode> notes )
    {
        var collection = flow.CreateElement( HtmlTags.Section );
        collection.ClassName = CollectionClass;
        collection.SetAttribute( MarkupAttributes.EpubType, NoteSemantics.EndnoteCollection );
        collection.SetAttribute( MarkupAttributes.Role, NoteSemantics.EndnoteCollectionRole );
        if ( settings.Title.Length > 0 )
        {
            collection.AppendChild( Heading( headingTag, "", settings.Title ) );
        }

        collection.Append( [ .. notes ] );
        return collection;
    }

    private IElement Heading( string tag, string className, string text )
    {
        var heading = flow.CreateElement( tag );
        heading.ClassName = className;
        heading.TextContent = text;
        return heading;
    }

    /// <summary>The text of the first heading of a document, which names its chapter among the notes behind the book, or null where it has none.</summary>
    private static string? ChapterTitle( IDocument document ) =>
        document.Body?.Descendants<IElement>().FirstOrDefault( element => HtmlGrammar.Headings.Contains( element.LocalName ) ) is { } heading
        && Normalized( heading.TextContent ) is { Length: > 0 } title
            ? title
            : null;

    /// <summary>Each footnote a reference of the document calls, once, with its first call.</summary>
    private static List<( IElement Reference, IElement Note )> Called( IDocument document ) => [ .. Calls( document ).DistinctBy( call => call.Note ) ];

    /// <summary>Every call of a footnote of the same document in document order; a note that holds its own call is left alone.</summary>
    private static IEnumerable<( IElement Reference, IElement Note )> Calls( IDocument document )
    {
        foreach ( var reference in document.QuerySelectorAll( HtmlTags.Anchor + "[" + MarkupAttributes.Href + "^='#']" ).Where( IsReference ) )
        {
            var id = Uri.UnescapeDataString( reference.GetAttribute( MarkupAttributes.Href )![ 1 .. ] );
            if ( document.GetElementById( id ) is { } note && !note.Contains( reference ) && IsFootnote( note ) )
            {
                yield return ( reference, note );
            }
        }
    }

    private static bool IsReference( IElement element ) => NoteSemantics.IsReference( element.GetAttribute( MarkupAttributes.EpubType ), element.GetAttribute( MarkupAttributes.Role ) );

    private static bool IsBacklink( IElement element ) => NoteSemantics.IsBacklink( element.GetAttribute( MarkupAttributes.EpubType ), element.GetAttribute( MarkupAttributes.Role ) );

    private static bool IsFootnote( IElement note ) =>
        NoteSemantics.HasType( note.GetAttribute( MarkupAttributes.EpubType ), NoteSemantics.Footnote ) || note.GetAttribute( MarkupAttributes.Role ) == NoteSemantics.FootnoteRole;

    private static string Normalized( string text ) => string.Join( ' ', text.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
}
