using System.Globalization;
using System.Net;
using System.Security;
using System.Text;
using Vipl.BookProof.Notes.Localization;

namespace Vipl.BookProof.Notes;

/// <summary>What regenerating the index would do, for a preview before anything is written.</summary>
public sealed record IndexPlan( string IndexPath, IReadOnlyList<IndexPlanEntry> Entries, int AddedOccurrences, int RemovedLocators );

/// <summary>One entry of the planned index: its term and the marked places it points to, in the order of its locators.</summary>
public sealed record IndexPlanEntry( string Term, ImmutableArray<IndexPlace> Places );

/// <summary>A place where a term is marked: its document, the ID of the mark and the words around it.</summary>
public sealed record IndexPlace( string Path, string Id, string Context );

public static partial class SourceIndex
{
    /// <summary>How many words before a marked term, and how many from it on, tell its places apart in a list.</summary>
    private const int ContextWords = 8;

    /// <summary>An entry of the index as regeneration reads it: its term, the links of its occurrences, the markup of a hand-written entry kept as it is, and the language its term is written in.</summary>
    public sealed record PlannedEntry( string Term, List<string> Targets, string? Verbatim, string? Language );

    /// <summary>A locator of the book's index that regeneration drops: the term of its entry and the link it states.</summary>
    public sealed record DroppedLocator( string Term, string Href );

    /// <summary>
    /// The book's index as its marked occurrences and its index document state it (#595 reads it for print): the entries in
    /// the order the index lists them, then the occurrences no entry points to; how many such occurrences were added; the
    /// locators that point to no marked occurrence; and those that point again to an occurrence an earlier locator names.
    /// <see cref="Occurrences"/> holds the link of every marked occurrence in reading order, <see cref="Language"/> the
    /// language of the index section, if it has one and states or inherits one.
    /// </summary>
    public sealed record IndexReading( string IndexPath, bool HasSection, List<PlannedEntry> Entries, int Added, List<DroppedLocator> Unresolved, List<DroppedLocator> Repeated )
    {
        public ImmutableArray<string> Occurrences { get; init; } = [];

        /// <summary>Every marked occurrence by its link, which is what the targets of the entries are.</summary>
        internal IReadOnlyDictionary<string, IndexPlace> Places { get; init; } = ImmutableDictionary<string, IndexPlace>.Empty;

        public string? Language { get; init; }
    }

    /// <summary>The index of a committed book as it would read after regeneration, sorted for the language of the book.</summary>
    public static IndexPlan Plan( Book book, CancellationToken ct = default ) =>
        Plan( FootnoteCatalog.Capture( book ), book.Metadata.FirstOrDefault( entry => entry.Name == EpubElements.Language )?.Value, ct );

    /// <summary>The index as it would read after regeneration, without changing the book.</summary>
    public static IndexPlan Plan( FootnoteCatalog catalog, string? language, CancellationToken ct = default )
    {
        var reading = Read( catalog, ct );
        return new( reading.IndexPath,
            [ .. Sorted( reading.Entries, language ).Select( entry => new IndexPlanEntry( entry.Term, [ .. entry.Targets.Select( target => reading.Places[ target ] ) ] ) ) ],
            reading.Added,
            reading.Unresolved.Count + reading.Repeated.Count );
    }

    /// <summary>
    /// Rebuilds the entry list of the book's index from the marked occurrences: a locator whose occurrence no longer exists
    /// is dropped, an occurrence no entry points to gets an entry under its own text, entries are sorted for the book's
    /// language and locators are renumbered. Hand-written entries without locators are kept as they are.
    /// </summary>
    internal static FootnoteChanges Regenerate( FootnoteCatalog catalog, string path, int anchor, int active, string? language, ValidationProfile profile, CancellationToken ct )
    {
        profile.ValidateConfiguration();
        var reading = Read( catalog, ct );
        var indexPath = reading.IndexPath;
        var entries = Sorted( reading.Entries, language );
        if ( entries.Count == 0 )
        {
            throw new InvalidDataException( NotesErrors.TheBookHasNoIndexTerms );
        }

        var markup = new StringBuilder();
        foreach ( var entry in entries )
        {
            if ( entry.Verbatim is not null )
            {
                markup.Append( entry.Verbatim );
                continue;
            }
            markup.Append( "<li " ).Append( EpubNamespace ).Append( " epub:type=\"" ).Append( EntryType ).Append( "\"><span epub:type=\"" ).Append( TermType ).Append( "\">" )
                .Append( SecurityElement.Escape( entry.Term ) ).Append( "</span> " )
                .Append( string.Join( ", ", entry.Targets.Select( ( target, index ) => Locator( target, index + 1 ) ) ) ).Append( "</li>" );
        }

        var source = catalog.Sources[ indexPath ];
        var ( section, list ) = IndexParts( source, ct );
        string updated;
        if ( list is not null )
        {
            updated = source[ .. list.OpenEnd ] + markup + source[ list.CloseStart .. ];
            SourceText.ValidateXhtml( updated );
        }
        else
        {
            updated = Insert( source, Container( source, ct ), section is null ? markup.ToString() : $"<ul epub:type=\"{EntryListType}\">{markup}</ul>", section is null );
        }

        List<TextResourceEdit> documents = indexPath == path ? [ new( path, updated ) ] : [ new( path, catalog.Sources[ path ] ), new( indexPath, updated ) ];
        return new( documents,
            new( documents[ 0 ].Source, Math.Min( anchor, documents[ 0 ].Source.Length ), Math.Min( active, documents[ 0 ].Source.Length ) ) );
    }

    /// <summary>Reads the book's index and its marked occurrences without changing anything.</summary>
    public static IndexReading Read( FootnoteCatalog catalog, CancellationToken ct )
    {
        // Every marked occurrence in the book, by the link an index locator would use for it, with its text and language.
        var indexPath = IndexDocument( catalog, ct );
        var occurrences = new Dictionary<string, ( string Text, string? Language )>( StringComparer.Ordinal );
        var places = new Dictionary<string, IndexPlace>( StringComparer.Ordinal );
        List<string> readingOrder = [];
        var indexSource = catalog.Sources[ indexPath ];
        var indexElements = SourceXml.Read( indexSource, ct ).Where( element => element.InBody ).ToArray();
        var section = indexElements.FirstOrDefault( element => NoteSemantics.HasType( element.Types, IndexType ) && !element.Empty );
        foreach ( var documentPath in catalog.ReadingOrder )
        {
            ct.ThrowIfCancellationRequested();
            var text = catalog.Sources[ documentPath ];
            var elements = SourceXml.Read( text, ct ).ToArray();
            foreach ( var element in elements )
            {
                var insideIndex = documentPath == indexPath && section is not null && element.Start >= section.Start && element.End <= section.End;
                if ( !element.InBody || insideIndex || element.Empty || element.Id is not { Length: > 0 } id || !NoteSemantics.HasType( element.Types, TermType ) )
                    continue;
                var target = ( documentPath == indexPath ? "" : SourceNavigation.Relative( indexPath, documentPath ) ) + "#" + id;
                if ( !occurrences.ContainsKey( target ) )
                {
                    readingOrder.Add( target );
                }

                occurrences[ target ] = ( Clean( text[ element.OpenEnd .. element.CloseStart ] ), element.Effective );
                places[ target ] = new( documentPath, id, Context( text, elements, element ) );
            }
        }

        var planned = new List<PlannedEntry>();
        var referenced = new HashSet<string>( StringComparer.Ordinal );
        List<DroppedLocator> unresolved = [];
        List<DroppedLocator> repeated = [];
        if ( section is not null )
        {
            foreach ( var item in indexElements.Where( element => element.Local == HtmlTags.ListItem && element.Start > section.Start && element.End <= section.End && NoteSemantics.HasType( element.Types, EntryType ) ) )
            {
                var inside = indexElements.Where( element => element.Start > item.Start && element.End <= item.End ).ToArray();
                var locators = inside.Where( element => NoteSemantics.HasType( element.Types, LocatorType ) ).ToArray();
                var termElement = inside.FirstOrDefault( element => NoteSemantics.HasType( element.Types, TermType ) );
                var term = Clean( termElement is null ? indexSource[ item.OpenEnd .. item.CloseStart ] : indexSource[ termElement.OpenEnd .. termElement.CloseStart ] );
                if ( locators.Length == 0 )
                {
                    planned.Add( new( term, [], indexSource[ item.Start .. item.End ], item.Effective ) );
                    continue;
                }
                var targets = new List<string>();
                foreach ( var href in locators.Select( locator => locator.Attributes.FirstOrDefault( attribute => attribute.Local == MarkupAttributes.Href )?.Value ).OfType<string>() )
                {
                    var target = WebUtility.HtmlDecode( href );
                    if ( !occurrences.ContainsKey( target ) )
                    {
                        unresolved.Add( new( term, target ) );
                    }
                    else if ( !referenced.Add( target ) )
                    {
                        repeated.Add( new( term, target ) );
                    }
                    else
                    {
                        targets.Add( target );
                    }
                }
                if ( targets.Count > 0 )
                {
                    planned.Add( new( term, targets, null, item.Effective ) );
                }
            }
        }

        var added = 0;
        foreach ( var ( target, ( text, language ) ) in occurrences.Where( occurrence => !referenced.Contains( occurrence.Key ) && occurrence.Value.Text.Length > 0 ) )
        {
            added ++;
            if ( planned.FirstOrDefault( entry => entry.Verbatim is null && entry.Term == text ) is { } existing )
            {
                existing.Targets.Add( target );
            }
            else
            {
                planned.Add( new( text, [ target ], null, language ) );
            }
        }

        return new( indexPath, section is not null, planned, added, unresolved, repeated )
        {
            Occurrences = [ .. readingOrder ],
            Places = places,
            Language = section?.Effective
        };
    }

    /// <summary>The words of its paragraph around a marked term.</summary>
    private static string Context( string text, SourceElement[] elements, SourceElement term )
    {
        var paragraph = elements
            .Where( element => element.Start < term.Start && element.End > term.End && HtmlGrammar.ProjectionBlocks.Contains( element.Local ) )
            .MaxBy( element => element.Start ) ?? term;
        var words = Words( text[ paragraph.OpenEnd .. paragraph.CloseStart ] );
        var position = paragraph == term ? 0 : Words( text[ paragraph.OpenEnd .. term.Start ] ).Length;
        var ( from, to ) = ( Math.Max( 0, position - ContextWords ), Math.Min( words.Length, position + ContextWords ) );
        return ( from > 0 ? "… " : "" ) + string.Join( ' ', words[ from .. to ] ) + ( to < words.Length ? " …" : "" );
    }

    /// <summary>The entries sorted for the book's language, case aside, then by their exact text.</summary>
    private static List<PlannedEntry> Sorted( List<PlannedEntry> entries, string? language )
    {
        var comparer = StringComparer.Create( Culture( language ), ignoreCase: true );
        return [ .. entries.OrderBy( entry => entry.Term, comparer ).ThenBy( entry => entry.Term, StringComparer.Ordinal ) ];
    }

    /// <summary>The collation of the book's declared language; an unknown tag sorts invariantly.</summary>
    public static CultureInfo Culture( string? language )
    {
        try
        {
            return string.IsNullOrWhiteSpace( language ) ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo( language );
        }
        catch ( CultureNotFoundException )
        {
            return CultureInfo.InvariantCulture;
        }
    }
}
