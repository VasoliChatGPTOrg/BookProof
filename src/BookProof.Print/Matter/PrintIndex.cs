using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>A place an entry of the printed index names the page of: the content document and the ID of the marked index term there.</summary>
public sealed record PrintIndexLocator( string Path, string Id );

/// <summary>
/// An entry of the printed index (#595): its term, the letter group it stands in (null for a term without a letter) and the
/// marked occurrences whose pages it names, in reading order; a hand-written entry without locators names none.
/// </summary>
public sealed record PrintIndexEntry( string Term, string? Letter, ImmutableArray<PrintIndexLocator> Locators );

/// <summary>What a reading of the book's index found that the printed index cannot show as the book states it (#595).</summary>
public enum PrintIndexProblemKind
{
    /// <summary>A locator of the book's index points to no marked index term; the printed index leaves it out.</summary>
    Unresolved,

    /// <summary>Two entries name one term, or two locators one occurrence; the printed index names it once.</summary>
    Duplicated,

    /// <summary>The printed index has no place of its own in the book, or nothing to list.</summary>
    NotPlaced
}

/// <summary>A problem of the printed index with its localized explanation.</summary>
public sealed record PrintIndexProblem( PrintIndexProblemKind Kind, string Message );

/// <summary>
/// The printed index of a print output (#595), read from an immutable snapshot without changing the book: the semantic
/// index whose owner is <see cref="SourceIndex"/>, whose marked occurrences (<c>epub:type="index-term"</c> with an ID) and
/// index document (<c>index</c>, <c>index-entry</c>, <c>index-locator</c>) give the entries. The layout prints each entry
/// with the final page labels of its occurrences; the book's own locators, numbered 1, 2 and so on, are not printed.
/// <see cref="SectionPath"/> is the document whose index section the printed index takes the place of, or null where the
/// book has none and the printed index stands behind the last document under <see cref="Title"/> (<c>indexTitle</c>, the
/// owner's decision of 2026-12-09: the rule of the notes heading, none where it is empty).
/// <list type="bullet">
/// <item>Locators stay in reading order; an occurrence no entry points to is an entry of its own text.</item>
/// <item>Entries with one term, case aside, are joined, and a locator that points to no marked term, or again to an
/// occurrence already named, is left out; each is one of the <see cref="Problems"/>.</item>
/// <item>The entries are in the order of <see cref="PrintIndexCollation"/>: each script by the alphabet of its language,
/// under the first letter of each group of that alphabet.</item>
/// </list>
/// </summary>
public sealed record PrintIndex( string? SectionPath, ImmutableArray<PrintIndexEntry> Entries, ImmutableArray<PrintIndexProblem> Problems )
{
    /// <summary>The setting that heads a printed index standing behind the last document.</summary>
    public const string TitleKey = "indexTitle";

    private const string PrintIndexKey = "printIndex";

    private const char FragmentStart = '#';

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ PrintIndexKey, TitleKey ];

    public static PrintIndex None { get; } = new( null, [], [] );

    /// <summary>The heading of a printed index that stands behind the last document; empty for none.</summary>
    public string Title { get; init; } = "";

    /// <summary>The printed index the profile asks for (<c>printIndex</c>), or <see cref="None"/> where it asks for none or the book has no document to print.</summary>
    public static PrintIndex Read( BookSnapshot book, PrintProfile profile, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( profile );
        if ( !PrintProfiles.Value( profile, PrintIndexKey ).Flag )
            return None;

        var catalog = FootnoteCatalog.Capture( book );
        if ( catalog.Spine.IsEmpty )
            return None;

        var reading = SourceIndex.Read( catalog, ct );
        var problems = ImmutableArray.CreateBuilder<PrintIndexProblem>();
        problems.AddRange( reading.Unresolved.Select( locator => Problem( PrintIndexProblemKind.Unresolved, PrintText.PrintIndexLocatorUnresolved, locator ) ) );
        problems.AddRange( reading.Repeated.Select( locator => Problem( PrintIndexProblemKind.Duplicated, PrintText.PrintIndexLocatorRepeated, locator ) ) );

        var bookLanguage = book.Metadata.FirstOrDefault( item => item.Name == EpubElements.Language )?.Value;
        var collation = new PrintIndexCollation( reading.Language ?? bookLanguage );
        var order = reading.Occurrences.Select( ( target, position ) => ( target, position ) ).ToDictionary( item => item.target, item => item.position, StringComparer.Ordinal );
        var joined = Joined( reading.Entries, collation, problems ).ToArray();
        var letters = collation.Letters( joined.Select( entry => entry.Term ) );
        var entries = joined.Select( ( entry, position ) => new PrintIndexEntry( entry.Term, letters[ position ], Locators( entry.Targets ) ) ).ToImmutableArray();
        if ( entries.IsEmpty )
        {
            problems.Add( new( PrintIndexProblemKind.NotPlaced, PrintText.PrintIndexHasNoTerms ) );
        }
        else if ( !reading.HasSection )
        {
            problems.Add( new( PrintIndexProblemKind.NotPlaced, PrintText.PrintIndexSectionMissing ) );
        }

        return new( reading.HasSection ? reading.IndexPath : null, entries, problems.ToImmutable() )
        {
            Title = PrintProfiles.Value( profile, TitleKey ).Text.Trim()
        };

        ImmutableArray<PrintIndexLocator> Locators( List<string> targets ) => [ .. targets
            .OrderBy( target => order.GetValueOrDefault( target, int.MaxValue ) )
            .Select( target => Locator( reading.IndexPath, target ) )
            .OfType<PrintIndexLocator>() ];

        static PrintIndexProblem Problem( PrintIndexProblemKind kind, string format, SourceIndex.DroppedLocator locator ) => new( kind, ErrorText.Format( format, locator.Term, locator.Href ) );
    }

    /// <summary>The entries in the order of the collation, those of one term joined under the first of them, with a problem for each term listed more than once.</summary>
    private static IEnumerable<( string Term, List<string> Targets )> Joined( List<SourceIndex.PlannedEntry> entries, PrintIndexCollation collation, ImmutableArray<PrintIndexProblem>.Builder problems )
    {
        List<( string Term, List<string> Targets, int Count )> joined = [];
        foreach ( var entry in collation.Sorted( entries, entry => entry.Term, entry => entry.Language ) )
        {
            if ( joined.Count > 0 && collation.SameTerm( joined[ ^ 1 ].Term, entry.Term ) )
            {
                var last = joined[ ^ 1 ];
                joined[ ^ 1 ] = ( last.Term, [ .. last.Targets, .. entry.Targets.Where( target => !last.Targets.Contains( target, StringComparer.Ordinal ) ) ], last.Count + 1 );
                continue;
            }

            joined.Add( ( entry.Term, [ .. entry.Targets ], 1 ) );
        }

        problems.AddRange( joined
            .Where( entry => entry.Count > 1 )
            .Select( entry => new PrintIndexProblem( PrintIndexProblemKind.Duplicated, ErrorText.Format( PrintText.PrintIndexEntryDuplicated, entry.Term, entry.Count ) ) ) );
        return joined.Select( entry => ( entry.Term, entry.Targets ) );
    }

    /// <summary>The occurrence a locator link of the index document names, or null for one that leaves the book.</summary>
    private static PrintIndexLocator? Locator( string indexPath, string target )
    {
        var fragment = target.LastIndexOf( FragmentStart );
        if ( fragment < 0 )
            return null;

        try
        {
            var path = fragment == 0 ? indexPath : Book.ResolvePath( indexPath, target[ .. fragment ] );
            return new( path, target[ ( fragment + 1 ) .. ] );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
