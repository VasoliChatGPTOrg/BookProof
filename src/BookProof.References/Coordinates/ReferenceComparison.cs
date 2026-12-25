using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>Which project source a witness is: the editable revision, the read-only original, or the loaded scan.</summary>
public enum ReferenceWitnessKind
{
    Revision, Original, Scan
}

/// <summary>
/// One compared source (#609): the committed book of a project side, whose coordinates of that side place labels in it, or a scan, by
/// its SHA-256 identity, whose pages hold the labels whose evidence was read there. A witness is only read.
/// </summary>
public sealed record ReferenceWitness
{
    private ReferenceWitness( ReferenceWitnessKind kind, Book? book, string? scan )
    {
        Kind = kind;
        Book = book;
        Scan = scan;
    }

    public ReferenceWitnessKind Kind { get; }

    /// <summary>The committed book of a text witness; null for a scan.</summary>
    public Book? Book { get; }

    /// <summary>The SHA-256 identity of a scan witness; null for a text.</summary>
    public string? Scan { get; }

    /// <summary>The project side of a text witness; null for a scan.</summary>
    public BookSide? Side => Kind switch
    {
        ReferenceWitnessKind.Revision => BookSide.Revision,
        ReferenceWitnessKind.Original => BookSide.Original,
        _ => null
    };

    public static ReferenceWitness Text( BookSide side, Book book )
    {
        ArgumentNullException.ThrowIfNull( book );
        return new( side == BookSide.Original ? ReferenceWitnessKind.Original : ReferenceWitnessKind.Revision, book, null );
    }

    public static ReferenceWitness OfScan( string identity )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace( identity );
        return new( ReferenceWitnessKind.Scan, null, identity );
    }
}

/// <summary>How a locator is found in one witness.</summary>
public enum ReferenceMatchStatus
{
    /// <summary>Every matching label is placed once and certainly: one span of the text, or a run of scan pages.</summary>
    Exact,

    /// <summary>A matching label is repeated or has other readings in this witness; every place is offered, none is chosen.</summary>
    Ambiguous,

    /// <summary>A range bound has no placed label in this witness, so the range's extent is not known.</summary>
    Incomplete,

    /// <summary>The witness has coordinates with the label, but none is placed.</summary>
    Unresolved,

    /// <summary>The witness has no coordinate with the label: a partial edition, a passage only in another edition, or no match.</summary>
    Missing,

    /// <summary>
    /// Found exactly, but the witness places the compared locator elsewhere: the text contradicts the confirmed correspondence that led
    /// here. Both places are kept for a person to decide.
    /// </summary>
    Conflicting
}

/// <summary>
/// A locator as one witness has it. A text witness answers with its lookup (#608); a scan witness with the scan pages whose evidence
/// holds the label, in ascending order.
/// </summary>
public sealed record ReferenceWitnessMatch( ReferenceWitness Witness, ReferenceMatchStatus Status, ReferenceLookup? Lookup = null )
{
    /// <summary>The immutable reference data used to locate this match, even if the dialog returns just one row.</summary>
    internal ReferenceSystemLibrary? ComparedLibrary { get; init; }

    public ImmutableArray<int> Pages { get; init; } = [];

    public bool Equals( ReferenceWitnessMatch? other ) =>
        ReferenceEquals( this, other ) || other is not null && Witness == other.Witness && Status == other.Status
        && Lookup == other.Lookup && ComparedLibrary == other.ComparedLibrary && ContentEquality.Same( Pages, other.Pages );

    public override int GetHashCode() => HashCode.Combine( Witness, Status, Lookup, ComparedLibrary, ContentEquality.Hash( Pages ) );

    /// <summary>The text from the first match to the end of the last, for an exact or conflicting match in a text.</summary>
    public ( ReferencePlace Start, ReferencePlace End )? Span => Status is ReferenceMatchStatus.Exact or ReferenceMatchStatus.Conflicting ? Lookup?.Span : null;

    /// <summary>Whether the match leads to one place: one span of a text or one run of scan pages.</summary>
    public bool Navigable => Status is ReferenceMatchStatus.Exact or ReferenceMatchStatus.Conflicting && ( Span is not null || !Pages.IsEmpty );
}

/// <summary>
/// A locator that names the compared passage, with its match in each witness: the compared locator itself (no correspondence), or the
/// opposite locator of a confirmed correspondence that shares a label with it. <paramref name="Partial"/> marks a correspondence whose
/// locator covers more or less than the compared one; its opposite locator is shown as recorded, never narrowed.
/// </summary>
public sealed record ReferenceEquivalent( ReferenceLocator Locator, ReferenceCorrespondence? Correspondence, bool Partial, ImmutableArray<ReferenceWitnessMatch> Matches );

/// <summary>
/// The comparison of one locator across two or three witnesses (#609): every equivalent locator in library order, the compared one first.
/// One-to-many correspondences, missing, conflicting and ambiguous matches are reported, never resolved into one guessed place.
/// </summary>
public sealed record ReferenceComparison( ReferenceLocator Query, ImmutableArray<ReferenceWitness> Witnesses, ImmutableArray<ReferenceEquivalent> Equivalents )
{
    /// <summary>
    /// The confirmed parallels of the compared locator in other works (#686), listed apart: they lead to another work's passage, never to
    /// an equivalent of this one, so they are neither matched in the witnesses nor counted as equivalents.
    /// </summary>
    public ImmutableArray<ReferenceCorrespondence> Parallels { get; init; } = [];

    /// <summary>The schemes into which confirmed correspondences lead the compared locator more than once, as when a passage was split.</summary>
    public ImmutableArray<string> OneToMany => [ .. Equivalents
        .Where( equivalent => equivalent.Correspondence is not null )
        .GroupBy( equivalent => equivalent.Locator.Scheme, StringComparer.Ordinal )
        .Where( group => group.Count() > 1 )
        .Select( group => group.Key ) ];

    /// <summary>
    /// The one match to show in a witness: the compared locator's own exact match, otherwise the only exact match of a confirmed
    /// correspondence (several that start at one place count once). Null when there is none or several lead apart, as in a one-to-many
    /// or conflicting case: then a person chooses.
    /// </summary>
    public ReferenceWitnessMatch? Target( ReferenceWitness witness )
    {
        var matches = Equivalents
            .Select( equivalent => equivalent.Matches.First( match => match.Witness == witness ) )
            .ToArray();
        if ( matches is [ { Status: ReferenceMatchStatus.Exact, Navigable: true } own, .. ] )
            return own;

        var candidates = matches
            .Skip( 1 )
            .Where( match => match is { Status: ReferenceMatchStatus.Exact, Navigable: true } )
            .ToArray();
        return candidates.Select( Start ).Distinct().Count() == 1 ? candidates[ 0 ] : null;

        static object Start( ReferenceWitnessMatch match ) => match.Span is { } span ? span.Start : match.Pages[ 0 ];
    }
}

/// <summary>
/// Compares editions by canonical references and explicit correspondences (#609, docs/design/reference-coordinates.md). A locator is
/// matched in each witness by equal labels of its own scheme and by the confirmed correspondences that lead from it to other schemes;
/// nothing is aligned by textual similarity and no correspondence is chained or inferred. Every answer comes from the witnesses and the
/// reference systems as given; nothing is changed.
/// </summary>
public static class ReferenceComparisons
{
    /// <summary>No requirement for an arbitrary number of sources: the revision, the original and a scan at most.</summary>
    private const int MaximumWitnesses = 3;

    public static ReferenceComparison Compare( ReferenceSystemLibrary library, ReferenceLocator query, IReadOnlyList<ReferenceWitness> witnesses, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( query );
        ArgumentNullException.ThrowIfNull( witnesses );
        if ( witnesses.Count is 0 or > MaximumWitnesses || witnesses.Select( witness => witness.Kind ).Distinct().Count() != witnesses.Count )
        {
            throw new ArgumentException( ErrorText.Format( ReferencesErrors.ReferenceComparisonWitnessCount, MaximumWitnesses ), nameof( witnesses ) );
        }
        if ( library.FindScheme( query.Scheme ) is not { } scheme )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceSchemeNotFound );
        }
        if ( !scheme.Accepts( query ) )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceLabelNotInScheme );
        }

        Dictionary<BookSide, ReferenceMap.Builder> maps = [];
        var own = new ReferenceEquivalent( query, null, false, [ .. witnesses.Select( witness => Match( witness, query ) ) ] );
        List<ReferenceEquivalent> equivalents = [ own ];
        List<ReferenceCorrespondence> parallels = [];
        foreach ( var correspondence in library.Correspondences )
        {
            ct.ThrowIfCancellationRequested();
            if ( correspondence.In( query.Scheme ) is not { } near || !ReferenceSystemLibrary.Overlap( scheme, near, query ) )
                continue;
            if ( !correspondence.MapsEditions )
            {
                parallels.Add( correspondence );
                continue;
            }

            var opposite = correspondence.Opposite( query.Scheme )!;
            ImmutableArray<ReferenceWitnessMatch> matches = [ .. witnesses.Select( ( witness, index ) => Contradicted( Match( witness, opposite ), own.Matches[ index ] ) ) ];
            equivalents.Add( new( opposite, correspondence, near != query, matches ) );
        }

        return new( query, [ .. witnesses ], [ .. equivalents ] )
        {
            Parallels = [ .. parallels ]
        };

        ReferenceWitnessMatch Match( ReferenceWitness witness, ReferenceLocator locator )
        {
            if ( witness is not { Side: { } side, Book: { } book } )
                return ScanMatch( library, witness, locator );

            if ( !maps.TryGetValue( side, out var builder ) )
            {
                builder = new( book, side, library, ct );
                maps.Add( side, builder );
            }

            var lookup = builder.ForScheme( locator.Scheme ).Locate( library, locator );
            return new( witness,
                lookup.Status switch
                {
                    ReferenceLookupStatus.Found => ReferenceMatchStatus.Exact,
                    ReferenceLookupStatus.Ambiguous => ReferenceMatchStatus.Ambiguous,
                    ReferenceLookupStatus.Incomplete => ReferenceMatchStatus.Incomplete,
                    ReferenceLookupStatus.Unresolved => ReferenceMatchStatus.Unresolved,
                    _ => ReferenceMatchStatus.Missing
                },
                lookup )
            {
                ComparedLibrary = library
            };
        }
    }

    /// <summary>
    /// An exact match of a correspondence's opposite locator that does not meet the compared locator's own exact match in the same witness:
    /// the witness places the two apart, so it contradicts the correspondence.
    /// </summary>
    private static ReferenceWitnessMatch Contradicted( ReferenceWitnessMatch opposite, ReferenceWitnessMatch own )
    {
        if ( opposite.Status != ReferenceMatchStatus.Exact || own.Status != ReferenceMatchStatus.Exact )
            return opposite;

        var apart = opposite.Span is { } there && own.Span is { } here ? !( there.Start.Before( here.End ) && here.Start.Before( there.End ) ) :
            !opposite.Pages.IsEmpty && !own.Pages.IsEmpty && ( opposite.Pages[ ^ 1 ] < own.Pages[ 0 ] || own.Pages[ ^ 1 ] < opposite.Pages[ 0 ] );
        return apart ? opposite with
        {
            Status = ReferenceMatchStatus.Conflicting
        } : opposite;
    }

    /// <summary>
    /// The scan pages whose evidence holds the locator: the pages of the coordinates, on either side, that match it and were read on this
    /// scan. A label read on two pages or with other readings is ambiguous; a range whose bound was not read there is incomplete.
    /// </summary>
    private static ReferenceWitnessMatch ScanMatch( ReferenceSystemLibrary library, ReferenceWitness witness, ReferenceLocator locator )
    {
        var read = library.Find( locator )
            .Where( coordinate => coordinate.Provenance is { PdfPage: not null } provenance && provenance.ScanOf( witness.Scan ) == ReferenceEvidenceScan.Current )
            .Select( coordinate => ( Coordinate: coordinate, Page: coordinate.Provenance!.PdfPage!.Value ) )
            .ToArray();
        if ( read.Length == 0 )
            return new( witness, ReferenceMatchStatus.Missing );

        ImmutableArray<int> pages = [ .. read
            .Select( entry => entry.Page )
            .Distinct()
            .Order() ];
        var ambiguous = read.Any( entry => !entry.Coordinate.Alternatives.IsDefaultOrEmpty ) ||
            read.GroupBy( entry => entry.Coordinate.Label ).Any( group => group.Select( entry => entry.Page ).Distinct().Count() > 1 );
        var incomplete = locator.End is { } end && !( Read( locator.Start ) && Read( end ) );
        var status = ambiguous ? ReferenceMatchStatus.Ambiguous : incomplete ? ReferenceMatchStatus.Incomplete : ReferenceMatchStatus.Exact;
        return new( witness, status )
        {
            ComparedLibrary = library,
            Pages = pages
        };

        bool Read( ReferenceLabel bound ) => read.Any( entry => entry.Coordinate.Readings().Any( bound.Contains ) );
    }
}
