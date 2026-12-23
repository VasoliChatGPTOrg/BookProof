using System.Globalization;
using System.Net;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Vipl.BookProof.Notes.Localization;

namespace Vipl.BookProof.Notes;

/// <summary>Where an index entry goes: the index document, whether the term already has an entry and how many locators it has.</summary>
public sealed record SourceIndexTarget( string IndexPath, string Term, bool ExistingEntry, int Locators );

/// <summary>
/// Marks a selected term as an index occurrence and links it from the book's index. Each occurrence gets its own stable ID, so repeated
/// occurrences of a term become separate numbered locators of one entry; the visible text of the occurrence does not change.
/// </summary>
public static partial class SourceIndex
{
    private const string IndexType = NoteSemantics.Index;
    private const string TermType = NoteSemantics.IndexTerm;
    private const string EntryType = NoteSemantics.IndexEntry;
    private const string EntryListType = NoteSemantics.IndexEntryList;
    private const string LocatorType = NoteSemantics.IndexLocator;
    private const string OccurrenceIdStem = "bookproof-index";
    private const string EpubNamespace = $"{MarkupAttributes.XmlnsEpub}=\"{XmlNamespaces.Epub}\"";

    [ GeneratedRegex( "<[^>]*>" ) ]
    private static partial Regex Tags();

    /// <summary>The term the selection names and where its entry would go, refusing an empty selection.</summary>
    public static SourceIndexTarget Describe( FootnoteCatalog catalog, string path, int anchor, int active, CancellationToken ct = default )
    {
        var source = catalog.Sources[ path ];
        var term = Clean( source[ Math.Min( anchor, active ) .. Math.Max( anchor, active ) ] );
        if ( term.Length == 0 )
        {
            throw new InvalidDataException( NotesErrors.SelectAnIndexTerm );
        }

        var indexPath = IndexDocument( catalog, ct );
        var entry = Entry( catalog.Sources[ indexPath ], term, ct );
        return new( indexPath, term, entry is not null, entry?.Locators ?? 0 );
    }

    /// <summary>The first document in reading order with an index section, otherwise the last spine document.</summary>
    private static string IndexDocument( FootnoteCatalog catalog, CancellationToken ct = default ) => catalog.ReadingOrder.FirstOrDefault( path =>
        SourceXml.Read( catalog.Sources[ path ], ct ).Any( element => element.InBody && NoteSemantics.HasType( element.Types, IndexType ) ) )
        ?? catalog.Spine.LastOrDefault() ?? throw new InvalidDataException( NotesErrors.SelectAnIndexTerm );

    internal static FootnoteChanges Apply( FootnoteCatalog catalog, string path, int anchor, int active, string term, ValidationProfile profile, CancellationToken ct )
    {
        profile.ValidateConfiguration();
        term = Clean( term );
        if ( term.Length == 0 )
        {
            throw new InvalidDataException( NotesErrors.SelectAnIndexTerm );
        }

        if ( new[]
        {
            HtmlTags.Span, HtmlTags.Anchor, HtmlTags.Section, HtmlTags.UnorderedList, HtmlTags.ListItem
        }.Any( tag => !profile.AllowedElements.Contains( tag ) ) )
        {
            throw new InvalidDataException( NotesErrors.ActiveProfileDisallowsIndexEntries );
        }

        var indexPath = IndexDocument( catalog, ct );
        var ids = catalog.Sources.Values.SelectMany( source => SourceXml.Read( source, ct ).Select( element => element.Id ).OfType<string>() ).ToHashSet( StringComparer.Ordinal );
        var id = Enumerable.Range( 1, int.MaxValue ).Select( number => OccurrenceIdStem + "-" + number.ToString( CultureInfo.InvariantCulture ) ).First( candidate => !ids.Contains( candidate ) );
        var ( marked, start ) = Mark( catalog.Sources[ path ], anchor, active, id, ct );
        var indexSource = indexPath == path ? marked : catalog.Sources[ indexPath ];
        var entry = Entry( indexSource, term, ct );
        var locator = Locator( ( indexPath == path ? "" : SourceNavigation.Relative( indexPath, path ) ) + "#" + id, ( entry?.Locators ?? 0 ) + 1 );
        var indexed = entry is not null
            ? Insert( indexSource, entry.Item.CloseStart, ", " + locator )
            : Insert( indexSource,
                Container( indexSource, ct ),
                $"<li {EpubNamespace} epub:type=\"{EntryType}\"><span epub:type=\"{TermType}\">{SecurityElement.Escape( term )}</span> {locator}</li>",
                !SourceXml.Read( indexSource, ct ).Any( element => element.InBody && NoteSemantics.HasType( element.Types, IndexType ) ) );
        List<TextResourceEdit> documents = indexPath == path ? [ new( path, indexed ) ] : [ new( path, marked ), new( indexPath, indexed ) ];
        var end = start + Math.Abs( active - anchor );
        return new( documents, new( documents[ 0 ].Source, start, end ) );
    }

    private sealed record IndexEntry( SourceElement Item, int Locators );

    /// <summary>Wraps the selection in an index-term span with the occurrence ID; returns the text and where the selected text now starts.</summary>
    private static ( string Text, int Start ) Mark( string source, int anchor, int active, string id, CancellationToken ct )
    {
        var start = Math.Min( anchor, active );
        var wrapped = SourceTags.Wrap( source, anchor, active, HtmlTags.Span ).Text;
        var span = SourceXml.Read( wrapped, ct ).Single( element => element.Start == start && element is { Local: HtmlTags.Span, AttributeCount: 0 } );
        var attributes = $" {MarkupAttributes.Id}=\"{id}\" {EpubNamespace} epub:type=\"{TermType}\"";
        var text = wrapped[ .. ( span.OpenEnd - 1 ) ] + attributes + wrapped[ ( span.OpenEnd - 1 ) .. ];
        SourceText.ValidateXhtml( text );
        return ( text, span.OpenEnd + attributes.Length );
    }

    private static IndexEntry? Entry( string source, string term, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).Where( element => element.InBody ).OrderBy( element => element.Start ).ToArray();
        var key = term.Normalize( NormalizationForm.FormC );
        return elements
            .Where( element => NoteSemantics.HasType( element.Types, EntryType ) )
            .Where( item => Within( item, TermType ).FirstOrDefault() is { } termElement &&
                string.Equals( Clean( source[ termElement.OpenEnd .. termElement.CloseStart ] ).Normalize( NormalizationForm.FormC ), key, StringComparison.OrdinalIgnoreCase ) )
            .Select( item => new IndexEntry( item, Within( item, LocatorType ).Count() ) )
            .FirstOrDefault();

        IEnumerable<SourceElement> Within( SourceElement item, string type ) =>
            elements.Where( element => element.Start > item.Start && element.End <= item.End && NoteSemantics.HasType( element.Types, type ) );
    }

    /// <summary>The index section of a document and its entry list, either of which may be absent.</summary>
    private static ( SourceElement? Section, SourceElement? List ) IndexParts( string source, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).Where( element => element.InBody ).ToArray();
        var section = elements.FirstOrDefault( element => NoteSemantics.HasType( element.Types, IndexType ) && !element.Empty );
        var list = section is null ? null : elements.FirstOrDefault( element => element.Start > section.Start && element.End <= section.End && NoteSemantics.HasType( element.Types, EntryListType ) && !element.Empty );
        return ( section, list );
    }

    /// <summary>Where a new entry goes: the end of the index's entry list, else the end of the index section, else the end of the body.</summary>
    private static int Container( string source, CancellationToken ct )
    {
        var ( section, list ) = IndexParts( source, ct );
        return list?.CloseStart ?? section?.CloseStart ?? SourceXml.Read( source, ct ).Single( element => element is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml } ).CloseStart;
    }

    private static string Insert( string source, int offset, string markup, bool newIndex = false )
    {
        var text = newIndex ? $"<section {EpubNamespace} epub:type=\"{IndexType}\"><ul epub:type=\"{EntryListType}\">{markup}</ul></section>" : markup;
        var result = source[ .. offset ] + text + source[ offset .. ];
        SourceText.ValidateXhtml( result );
        return result;
    }

    private static string Locator( string href, int number ) =>
        $"<a {EpubNamespace} epub:type=\"{LocatorType}\" href=\"{SecurityElement.Escape( href )}\">{number.ToString( CultureInfo.InvariantCulture )}</a>";

    private static string Clean( string text ) => string.Join( ' ', Words( text ) );

    private static string[] Words( string text ) => WebUtility.HtmlDecode( Tags().Replace( text, "" ) ).Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries );
}
