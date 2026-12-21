using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>One line of the edition comparison's list, as it is written, with the comparison it belongs to.</summary>
public abstract record EditionComparisonEntry( ReferenceComparison Comparison, string Text )
{
    public sealed override string ToString() => Text;
}

/// <summary>One locator equivalent to the compared one as one source has it.</summary>
public sealed record EditionComparisonRow( ReferenceComparison Comparison, ReferenceEquivalent Equivalent, ReferenceWitnessMatch Match, string Text )
    : EditionComparisonEntry( Comparison, Text );

/// <summary>
/// A confirmed parallel of the compared locator in another work (#686). It is listed after the equivalents and can be removed; it is
/// matched in no source and leads to no place.
/// </summary>
public sealed record EditionParallelRow( ReferenceComparison Comparison, ReferenceCorrespondence Parallel, string Text ) : EditionComparisonEntry( Comparison, Text );

/// <summary>Two labels of different schemes that stand at one place, offered to be confirmed as a correspondence (#686), as its schemes write it.</summary>
public sealed record EditionColocatedPair( ReferenceLocator From, ReferenceLocator To, string Text )
{
    public override string ToString() => Text;
}

/// <summary>What the edition comparison closes with: the matches to show, each in the pane of its own source, and the locator shown.</summary>
public sealed record EditionComparisonChoice( ImmutableArray<ReferenceWitnessMatch> Matches, string Label );

/// <summary>
/// The operations of the edition comparison dialog (#609) on one session: comparing a locator across the committed revision, the
/// read-only original and the loaded scan, and confirming or removing a correspondence, or a parallel between two works (#686).
/// Comparisons read the books and the reference systems as they are when asked, off the UI thread, and change nothing; each
/// confirmation or removal is one <see cref="ReferenceProject.ChangeReferences"/> transaction, so one Undo step. Each operation
/// answers with the status to show.
/// </summary>
public sealed class EditionComparisonWorkbench( EditingSession session, string? scan )
{
    public ImmutableArray<ReferenceScheme> Schemes => Library.Schemes;

    /// <summary>The sources this project can compare: the revision, the original when one is loaded, and the scan when one is loaded.</summary>
    public ImmutableArray<ReferenceWitnessKind> Available => [ .. Enum.GetValues<ReferenceWitnessKind>().Where( kind => Witness( kind ) is not null ) ];

    public ReferenceSystemLibrary Library => session.Project.References;

    /// <summary>
    /// Compares the text in the scheme, or in every scheme that reads it, across the chosen sources; the rows, one per equivalent locator
    /// and source, and the summary to show.
    /// </summary>
    public async Task<( ImmutableArray<EditionComparisonRow> Rows, string Summary )> CompareAsync( string text, string? scheme, IEnumerable<ReferenceWitnessKind> chosen,
        CancellationToken ct = default )
    {
        ReferenceWitness[] witnesses = [ .. chosen.Distinct().Select( Witness ).OfType<ReferenceWitness>() ];
        if ( witnesses.Length == 0 )
            return ( [], ReferenceUiText.EditionComparisonNoSources );

        var library = Library;
        var written = text.Trim();
        ReferenceLocator[] queries = [ .. library.Schemes
            .Where( candidate => scheme is null || candidate.Id == scheme )
            .Select( candidate => written.Length == 0 ? null : candidate.ParseLocator( written ) )
            .OfType<ReferenceLocator>() ];
        if ( queries.Length == 0 )
            return ( [], ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorNoScheme, written ) );

        var comparisons = await Task.Run( () => queries.Select( query => ReferenceComparisons.Compare( library, query, witnesses, ct ) ).ToArray(), ct );
        ImmutableArray<EditionComparisonRow> rows = [ .. comparisons.SelectMany( comparison => comparison.Equivalents.SelectMany( equivalent => equivalent.Matches
            .Select( match => new EditionComparisonRow( comparison, equivalent, match, Describe( library, equivalent, match ) ) ) ) ) ];
        var summary = ReferenceUiText.Format( ReferenceUiText.EditionComparisonSummary,
            Count( ReferenceMatchStatus.Exact ),
            Count( ReferenceMatchStatus.Ambiguous ),
            Count( ReferenceMatchStatus.Incomplete ),
            Count( ReferenceMatchStatus.Unresolved ),
            Count( ReferenceMatchStatus.Missing ),
            Count( ReferenceMatchStatus.Conflicting ) );
        string[] split = [ .. comparisons
            .SelectMany( comparison => comparison.OneToMany )
            .Distinct( StringComparer.Ordinal )
            .Select( id => library.FindScheme( id )?.Name ?? id ) ];
        return ( rows, split.Length == 0 ? summary : summary + " " + ReferenceUiText.Format( ReferenceUiText.EditionComparisonOneToMany, string.Join( ", ", split ) ) );

        int Count( ReferenceMatchStatus status ) => rows.Count( row => row.Match.Status == status );
    }

    /// <summary>
    /// The confirmed parallels of the compared locators in other works (#686), one line each, to list after the rows; each names the
    /// other work's locator, the locator it was recorded for, the other work and the stated basis.
    /// </summary>
    public ImmutableArray<EditionParallelRow> Parallels( ImmutableArray<EditionComparisonRow> rows )
    {
        var library = Library;
        // The rows of one comparison share its instance, so each comparison is taken once by identity.
        return [ .. rows
            .Select( row => row.Comparison )
            .Distinct<ReferenceComparison>( ReferenceEqualityComparer.Instance )
            .SelectMany( comparison => comparison.Parallels.Select( parallel => new EditionParallelRow( comparison, parallel, Describe( library, comparison.Query, parallel ) ) ) ) ];
    }

    /// <summary>The matches to show for a comparison: in each source the one place it leads to, when there is exactly one.</summary>
    public static EditionComparisonChoice? Targets( ReferenceComparison comparison, ReferenceSystemLibrary library )
    {
        ImmutableArray<ReferenceWitnessMatch> matches = [ .. comparison.Witnesses
            .Select( comparison.Target )
            .OfType<ReferenceWitnessMatch>() ];
        return matches.IsEmpty ? null : new( matches, Format( library, comparison.Query ) );
    }

    /// <summary>
    /// Whether the target scheme belongs to another work than the compared locator's, so that confirming records a parallel between the
    /// two works (#686) instead of a correspondence between editions of one.
    /// </summary>
    public bool IsParallel( ReferenceLocator query, string? targetScheme )
    {
        var current = Library;
        return targetScheme is not null && current.FindScheme( targetScheme ) is { } target && current.FindScheme( query.Scheme ) is { } compared &&
            target.Work != compared.Work;
    }

    /// <summary>
    /// Records, as confirmed now by the reader, that the compared locator and the one written in the target scheme name the same passage
    /// or, when the target scheme belongs to another work, that the two passages run parallel (#686).
    /// </summary>
    public string Confirm( ReferenceLocator query, string? targetScheme, string target, string basis )
    {
        var current = Library;
        if ( targetScheme is null || current.FindScheme( targetScheme ) is not { } scheme || scheme.ParseLocator( target.Trim() ) is not { } locator )
            return ReferenceUiText.Format( ReferenceUiText.EditionComparisonUnreadable, target.Trim() );

        var parallel = IsParallel( query, targetScheme );
        return Commit( current,
            () => ( parallel
                ? ReferenceCorrespondences.ConfirmParallel( current, query, locator, null, basis )
                : ReferenceCorrespondences.Confirm( current, query, locator, null, basis ) ).Library,
            ReferenceUiText.Format( parallel ? ReferenceUiText.EditionComparisonParallelStatus : ReferenceUiText.EditionComparisonConfirmedStatus,
                Format( current, query ),
                scheme.Format( locator ) ) );
    }

    /// <summary>
    /// The labels of other schemes standing at the same place as a label of the compared locator, offered to be confirmed in one action
    /// (#686); each is "A19 = B33" written by its schemes. Nothing is recorded until the reader confirms one.
    /// </summary>
    public ImmutableArray<EditionColocatedPair> Colocated( ReferenceLocator query )
    {
        var library = Library;
        return [ .. ReferenceCorrespondences.Colocated( library, query )
            .Select( pair => new EditionColocatedPair( pair.From, pair.To, ReferenceUiText.Format( ReferenceUiText.EditionComparisonColocatedPair, Format( library, pair.From ), Format( library, pair.To ) ) ) ) ];
    }

    /// <summary>
    /// Confirms an offered co-located pair as a correspondence with the reader's basis, or the localized basis that the labels stand at one
    /// place; a pair that is no longer offered (the labels moved or it was recorded meanwhile) is refused.
    /// </summary>
    public string ConfirmColocated( ReferenceLocator from, ReferenceLocator to, string basis )
    {
        var current = Library;
        if ( !ReferenceCorrespondences.Colocated( current, from ).Contains( ( from, to ) ) )
            return ReferenceUiText.EditionComparisonNotColocated;

        var stated = string.IsNullOrWhiteSpace( basis ) ? ReferenceUiText.EditionComparisonColocatedBasis : basis;
        return Commit( current,
            () => ReferenceCorrespondences.Confirm( current, from, to, null, stated ).Library,
            ReferenceUiText.Format( ReferenceUiText.EditionComparisonConfirmedStatus, Format( current, from ), Format( current, to ) ) );
    }

    /// <summary>Removes a recorded correspondence or parallel as one Undo step.</summary>
    public string Remove( ReferenceCorrespondence correspondence )
    {
        var current = Library;
        if ( !current.Correspondences.Contains( correspondence ) )
            return ReferencesErrors.ReferenceSystemsChanged;
        return Commit( current,
            () => ReferenceCorrespondences.Remove( current, correspondence.Id ),
            ReferenceUiText.Format( correspondence.MapsEditions ? ReferenceUiText.EditionComparisonRemovedStatus : ReferenceUiText.EditionComparisonParallelRemovedStatus,
                Format( current, correspondence.From ),
                Format( current, correspondence.To ) ) );
    }

    public static string Format( ReferenceSystemLibrary library, ReferenceLocator locator ) => library.FindScheme( locator.Scheme )?.Format( locator ) ?? locator.Scheme;

    private string Commit( ReferenceSystemLibrary current, Func<ReferenceSystemLibrary> change, string done )
    {
        try
        {
            session.ChangeReferences( current, change() );
            return done;
        }
        catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
        {
            return error.Message;
        }
    }

    private ReferenceWitness? Witness( ReferenceWitnessKind kind ) => kind switch
    {
        ReferenceWitnessKind.Revision => session.Project.After is { } revision ? ReferenceWitness.Text( BookSide.Revision, revision ) : null,
        ReferenceWitnessKind.Original => session.Project.Before is { } original ? ReferenceWitness.Text( BookSide.Original, original ) : null,
        _ => scan is null ? null : ReferenceWitness.OfScan( scan )
    };

    public static string SourceName( ReferenceWitnessKind kind ) => kind switch
    {
        ReferenceWitnessKind.Revision => ReferenceUiText.EditionComparisonRevision,
        ReferenceWitnessKind.Original => ReferenceUiText.EditionComparisonOriginal,
        _ => ReferenceUiText.EditionComparisonScan
    };

    /// <summary>
    /// The locator with its scheme, how it was reached (the same label, or a confirmed correspondence with its basis and whether it covers
    /// more or less than the compared locator), the source and what the source has there.
    /// </summary>
    private static string Describe( ReferenceSystemLibrary library, ReferenceEquivalent equivalent, ReferenceWitnessMatch match )
    {
        var scheme = library.FindScheme( equivalent.Locator.Scheme );
        var locator = ReferenceUiText.Format( ReferenceUiText.EditionComparisonLocator, Format( library, equivalent.Locator ), scheme?.Name ?? equivalent.Locator.Scheme );
        var basis = equivalent.Correspondence is not { } correspondence ? ReferenceUiText.EditionComparisonSameLabel
            : ReferenceUiText.Format( ReferenceUiText.EditionComparisonByCorrespondence, correspondence.Provenance.Evidence ?? ReferenceUiText.EditionComparisonNoBasis );
        if ( equivalent.Partial )
        {
            basis += " " + ReferenceUiText.EditionComparisonPartial;
        }

        var place = match switch
        {
            { Span: { } span, Lookup: { } lookup } => ReferenceUiText.Format( ReferenceUiText.EditionComparisonAt,
                lookup.Places.First( extent => extent.Start == span.Start ).Coordinate.Anchor!.Text,
                span.Start.Path ),
            { Pages: [ var first, .., var last ] } when first != last => ReferenceUiText.Format( ReferenceUiText.EditionComparisonPages, first, last ),
            { Pages: [ var page, .. ] } => ReferenceUiText.Format( ReferenceUiText.EditionComparisonPage, page ),
            _ => ""
        };
        var status = match.Status switch
        {
            ReferenceMatchStatus.Exact => ReferenceUiText.Format( ReferenceUiText.EditionComparisonExact, place ),
            ReferenceMatchStatus.Conflicting => ReferenceUiText.Format( ReferenceUiText.EditionComparisonConflicting, place ),
            ReferenceMatchStatus.Ambiguous => ReferenceUiText.Format( ReferenceUiText.EditionComparisonAmbiguous, Math.Max( match.Lookup?.Places.Length ?? 0, match.Pages.Length ) ),
            ReferenceMatchStatus.Incomplete => ReferenceUiText.EditionComparisonIncomplete,
            ReferenceMatchStatus.Unresolved => ReferenceUiText.EditionComparisonUnresolved,
            _ => ReferenceUiText.EditionComparisonMissing
        };
        return ReferenceUiText.Format( ReferenceUiText.EditionComparisonRow, locator, basis, SourceName( match.Witness.Kind ), status );
    }

    /// <summary>The other work's locator with its scheme, the locator the parallel was recorded for, the other work's title and the basis.</summary>
    private static string Describe( ReferenceSystemLibrary library, ReferenceLocator query, ReferenceCorrespondence parallel )
    {
        var other = parallel.Opposite( query.Scheme )!;
        var scheme = library.FindScheme( other.Scheme );
        var work = library.Works.FirstOrDefault( work => work.Id == scheme?.Work )?.Title ?? scheme?.Work ?? other.Scheme;
        return ReferenceUiText.Format( ReferenceUiText.EditionComparisonParallelRow,
            ReferenceUiText.Format( ReferenceUiText.EditionComparisonLocator, Format( library, other ), scheme?.Name ?? other.Scheme ),
            Format( library, parallel.In( query.Scheme )! ),
            work,
            parallel.Provenance.Evidence ?? ReferenceUiText.EditionComparisonNoBasis );
    }
}
