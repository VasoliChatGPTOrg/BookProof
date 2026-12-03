using System.Globalization;
using System.Net;
using System.Security;
using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>What regenerating the index would do, for a preview before anything is written.</summary>
public sealed record IndexPlan( string IndexPath, IReadOnlyList<IndexPlanEntry> Entries, int AddedOccurrences, int RemovedLocators );

/// <summary>One entry of the planned index: its term and how many places it points to.</summary>
public sealed record IndexPlanEntry( string Term, int Locators );

public static partial class SourceIndex
{
    private sealed record PlannedEntry( string Term, List<string> Targets, string? Verbatim );

    /// <summary>The index as it would read after regeneration, without changing the book.</summary>
    public static IndexPlan Plan( FootnoteCatalog catalog, string? language, CancellationToken ct = default )
    {
        var indexPath = IndexDocument( catalog, ct );
        var entries = PlanEntries( catalog, indexPath, language, out var added, out var removed, ct );
        return new( indexPath, [ .. entries.Select( entry => new IndexPlanEntry( entry.Term, entry.Targets.Count ) ) ], added, removed );
    }

    /// <summary>
    /// Rebuilds the entry list of the book's index from the marked occurrences: a locator whose occurrence no longer exists
    /// is dropped, an occurrence no entry points to gets an entry under its own text, entries are sorted for the book's
    /// language and locators are renumbered. Hand-written entries without locators are kept as they are.
    /// </summary>
    internal static FootnoteChanges Regenerate( FootnoteCatalog catalog, string path, int anchor, int active, string? language, ValidationProfile profile, CancellationToken ct )
    {
        profile.ValidateConfiguration();
        var indexPath = IndexDocument( catalog, ct );
        var entries = PlanEntries( catalog, indexPath, language, out _, out _, ct );
        if ( entries.Count == 0 )
        {
            throw new InvalidDataException( ErrorText.TheBookHasNoIndexTerms );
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
            SourceBuffer.ValidateXhtml( updated );
        }
        else
        {
            updated = Insert( source, Container( source, ct ), section is null ? markup.ToString() : $"<ul epub:type=\"{EntryListType}\">{markup}</ul>", section is null );
        }

        List<TextResourceEdit> documents = indexPath == path ? [ new( path, updated ) ] : [ new( path, catalog.Sources[ path ] ), new( indexPath, updated ) ];
        return new( documents,
            new( documents[ 0 ].Source, Math.Min( anchor, documents[ 0 ].Source.Length ), Math.Min( active, documents[ 0 ].Source.Length ) ) );
    }

    private static List<PlannedEntry> PlanEntries( FootnoteCatalog catalog, string indexPath, string? language, out int added, out int removed, CancellationToken ct )
    {
        // Every marked occurrence in the book, by the link an index locator would use for it.
        var occurrences = new Dictionary<string, string>( StringComparer.Ordinal );
        var indexSource = catalog.Sources[ indexPath ];
        var indexElements = SourceXml.Read( indexSource, ct ).Where( element => element.InBody ).ToArray();
        var section = indexElements.FirstOrDefault( element => NoteSemantics.HasType( element.Types, IndexType ) && !element.Empty );
        foreach ( var documentPath in catalog.ReadingOrder )
        {
            ct.ThrowIfCancellationRequested();
            var text = catalog.Sources[ documentPath ];
            foreach ( var element in SourceXml.Read( text, ct ) )
            {
                var insideIndex = documentPath == indexPath && section is not null && element.Start >= section.Start && element.End <= section.End;
                if ( !element.InBody || insideIndex || element.Empty || element.Id is not { Length: > 0 } id || !NoteSemantics.HasType( element.Types, TermType ) )
                    continue;
                var target = ( documentPath == indexPath ? "" : SourceNavigation.Relative( indexPath, documentPath ) ) + "#" + id;
                occurrences[ target ] = Clean( text[ element.OpenEnd .. element.CloseStart ] );
            }
        }

        var planned = new List<PlannedEntry>();
        var referenced = new HashSet<string>( StringComparer.Ordinal );
        removed = 0;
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
                    planned.Add( new( term, [], indexSource[ item.Start .. item.End ] ) );
                    continue;
                }
                var targets = new List<string>();
                foreach ( var href in locators.Select( locator => locator.Attributes.FirstOrDefault( attribute => attribute.Local == MarkupAttributes.Href )?.Value ).OfType<string>() )
                {
                    var target = WebUtility.HtmlDecode( href );
                    if ( occurrences.ContainsKey( target ) && referenced.Add( target ) )
                    {
                        targets.Add( target );
                    }
                    else
                    {
                        removed ++;
                    }
                }
                if ( targets.Count > 0 )
                {
                    planned.Add( new( term, targets, null ) );
                }
            }
        }

        added = 0;
        foreach ( var ( target, text ) in occurrences.Where( occurrence => !referenced.Contains( occurrence.Key ) && occurrence.Value.Length > 0 ) )
        {
            added ++;
            if ( planned.FirstOrDefault( entry => entry.Verbatim is null && entry.Term == text ) is { } existing )
            {
                existing.Targets.Add( target );
            }
            else
            {
                planned.Add( new( text, [ target ], null ) );
            }
        }

        var comparer = StringComparer.Create( Culture( language ), ignoreCase: true );
        return [ .. planned.OrderBy( entry => entry.Term, comparer ).ThenBy( entry => entry.Term, StringComparer.Ordinal ) ];
    }

    /// <summary>The collation of the book's declared language; an unknown tag sorts invariantly.</summary>
    private static CultureInfo Culture( string? language )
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
