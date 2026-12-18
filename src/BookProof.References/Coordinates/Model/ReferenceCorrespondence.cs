using System.Runtime.CompilerServices;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>
/// What a correspondence between two works records (#686, runner decision of 2026-12-18). It exists only for a cross-work correspondence;
/// a correspondence without one is an edition mapping between two schemes of one work (#609).
/// </summary>
public enum ReferenceRelation
{
    /// <summary>A passage of one work that a person confirmed runs parallel to a passage of another: a commentary and its text, a translation of a different work.</summary>
    Parallel = 1
}

/// <summary>
/// A correspondence a person confirmed between locators of two different schemes of one work (#609, docs/design/reference-coordinates.md):
/// Kant A19 is B33, a passage of one versification is a verse of another. It is symmetric, refers to locators rather than to places, so it
/// holds in every text that carries either scheme, and is never derived: BookProof records it only when a person confirms it.
/// <paramref name="Provenance"/> is verified, may name the edition consulted (Source) and records the person's stated basis, such as a
/// concordance entry, as Evidence. Two correspondences are equal when every field is equal. A correspondence whose <see cref="Relation"/>
/// is <see cref="ReferenceRelation.Parallel"/> (#686, version 4) links schemes of two different works instead: it is recorded only on an
/// explicit confirmation, never maps one work's locators into the other and is listed apart from edition equivalents.
/// </summary>
public sealed record ReferenceCorrespondence( Guid Id, ReferenceLocator From, ReferenceLocator To, ReferenceProvenance Provenance )
{
    public ReferenceRelation? Relation { get; init; }

    /// <summary>Whether the correspondence maps between editions of one work, as opposed to a parallel between two works.</summary>
    internal bool MapsEditions => Relation is null;

    /// <summary>The locator in <paramref name="scheme"/>, or null when the correspondence names no locator of that scheme.</summary>
    public ReferenceLocator? In( string scheme ) => From.Scheme == scheme ? From : To.Scheme == scheme ? To : null;

    /// <summary>The locator opposite the one in <paramref name="scheme"/>, or null when the correspondence names no locator of that scheme.</summary>
    public ReferenceLocator? Opposite( string scheme ) => From.Scheme == scheme ? To : To.Scheme == scheme ? From : null;

    /// <summary>The two locators in the ordinal order of their schemes, so that a correspondence and its reverse are one pair.</summary>
    internal ( ReferenceLocator, ReferenceLocator ) Pair => string.CompareOrdinal( From.Scheme, To.Scheme ) < 0 ? ( From, To ) : ( To, From );

    internal long HistoryBytes => Unsafe.SizeOf<Guid>() + LocatorBytes( From ) + LocatorBytes( To ) + ProvenanceBytes( Provenance );

    /// <summary>
    /// A nonempty identity; two locators that their known schemes accept, of different schemes of the same work, or of two works for a
    /// parallel; and well-formed verified provenance. A correspondence within one scheme would contradict its labels, one between works
    /// without the parallel relation is not an edition mapping, and a parallel within one work would be an edition mapping.
    /// </summary>
    internal bool IsValid( Func<string, ReferenceScheme?> schemes, Func<string, bool> knownSource ) => Id != Guid.Empty &&
        Relation is null or ReferenceRelation.Parallel && AcceptsLocators( From, To, schemes, Relation is ReferenceRelation.Parallel ) &&
        Provenance is { Certainty: ReferenceCertainty.Verified } && Provenance.IsValid( knownSource );

    // Deserialized input can contain nulls before the library validates it.
    private static bool AcceptsLocators( ReferenceLocator? from, ReferenceLocator? to, Func<string, ReferenceScheme?> schemes, bool parallel ) =>
        from is not null && to is not null && schemes( from.Scheme ) is { } first && schemes( to.Scheme ) is { } second &&
        first.Id != second.Id && ( first.Work == second.Work ) != parallel && first.Accepts( from ) && second.Accepts( to );

    private static long LocatorBytes( ReferenceLocator? locator ) => locator is null ? 0 :
        CitationLibrary.TextBytes( locator.Scheme ) + LabelBytes( locator.Start ) + LabelBytes( locator.End );

    private static long LabelBytes( ReferenceLabel? label ) => label?.HistoryBytes ?? 0;

    private static long ProvenanceBytes( ReferenceProvenance? provenance ) => provenance?.HistoryBytes ?? 0;
}

/// <summary>
/// Confirms and removes correspondences (#609). Each returns a new library for <see cref="ReferenceProject.ChangeReferences"/>, which
/// commits it as one Undo step; nothing is inferred, and a confirmation that contradicts the texts is kept and reported by
/// the optional edition comparison workflow rather than refused.
/// </summary>
public static class ReferenceCorrespondences
{
    /// <summary>
    /// Records that <paramref name="from"/> and <paramref name="to"/> name the same passage, as a person confirmed it, with the edition
    /// consulted and the stated basis when given. Locators of one scheme, of two works, a label a scheme does not accept and a pair
    /// already recorded in either direction are refused.
    /// </summary>
    public static ( ReferenceSystemLibrary Library, Guid Correspondence ) Confirm( ReferenceSystemLibrary library, ReferenceLocator from, ReferenceLocator to,
        string? source = null, string? basis = null ) => Record( library, from, to, null, source, basis );

    /// <summary>
    /// Records that <paramref name="from"/> and <paramref name="to"/>, locators of two different works, run parallel, as a person confirmed
    /// it (#686), with the edition consulted and the stated basis when given. It maps no locator of one work into the other. Locators of
    /// one work, a label a scheme does not accept and a pair already recorded in either direction are refused.
    /// </summary>
    public static ( ReferenceSystemLibrary Library, Guid Correspondence ) ConfirmParallel( ReferenceSystemLibrary library, ReferenceLocator from, ReferenceLocator to,
        string? source = null, string? basis = null ) => Record( library, from, to, ReferenceRelation.Parallel, source, basis );

    private static ( ReferenceSystemLibrary Library, Guid Correspondence ) Record( ReferenceSystemLibrary library, ReferenceLocator from, ReferenceLocator to,
        ReferenceRelation? relation, string? source, string? basis )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( from );
        ArgumentNullException.ThrowIfNull( to );
        if ( library.FindScheme( from.Scheme ) is not { } first || library.FindScheme( to.Scheme ) is not { } second )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceSchemeNotFound );
        }
        if ( !first.Accepts( from ) || !second.Accepts( to ) )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceLabelNotInScheme );
        }
        if ( first.Id == second.Id )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceCorrespondenceSameScheme );
        }
        if ( first.Work != second.Work && relation is null )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceCorrespondenceOtherWork );
        }
        if ( first.Work == second.Work && relation is ReferenceRelation.Parallel )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceParallelSameWork );
        }

        ReferenceCorrespondence confirmed = new( Guid.NewGuid(),
            from,
            to,
            new( ReferenceCertainty.Verified )
            {
                Source = string.IsNullOrWhiteSpace( source ) ? null : source,
                Evidence = string.IsNullOrWhiteSpace( basis ) ? null : basis.Trim()
            } )
        {
            Relation = relation
        };
        if ( library.Correspondences.Any( existing => existing.Pair == confirmed.Pair ) )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceCorrespondenceExists );
        }

        return ( library with
        {
            Correspondences = library.Correspondences.Add( confirmed )
        }, confirmed.Id );
    }

    /// <summary>
    /// The pairs a person may confirm in one action (#686): for each coordinate of the locator's scheme whose label lies in the locator,
    /// the label of every coordinate of another scheme of the same work anchored at the same place of the same text, as A19 and B33 at the
    /// start of one paragraph. They are offered, never recorded on their own (#609 decision: no co-location inference); uncertain labels,
    /// unplaced coordinates and pairs already recorded in either direction are left out. In library order, each pair once.
    /// </summary>
    public static ImmutableArray<( ReferenceLocator From, ReferenceLocator To )> Colocated( ReferenceSystemLibrary library, ReferenceLocator locator )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( locator );
        if ( library.FindScheme( locator.Scheme ) is not { } scheme )
            return [];

        HashSet<( ReferenceLocator, ReferenceLocator )> recorded = [ .. library.Correspondences.Select( existing => existing.Pair ) ];
        var candidates = library.Coordinates.Where( other => other.Scheme != scheme.Id && Certain( other )
            && library.FindScheme( other.Scheme )?.Work == scheme.Work );
        var pairs = library.Find( locator ).Where( Certain ).Join( candidates,
            Place,
            Place,
            ( coordinate, other ) => ( From: new ReferenceLocator( scheme.Id, coordinate.Label ), To: new ReferenceLocator( other.Scheme, other.Label ) ) );
        return [ .. pairs.Where( pair => recorded.Add( new ReferenceCorrespondence( Guid.Empty, pair.From, pair.To, new( ReferenceCertainty.Verified ) ).Pair ) ) ];

        static bool Certain( ReferenceCoordinate coordinate ) => coordinate.Anchor is not null && coordinate.Alternatives.IsDefaultOrEmpty;

        static ( BookSide Side, string Path, string ElementId, int Start ) Place( ReferenceCoordinate coordinate ) =>
            ( coordinate.Side, coordinate.Anchor!.Path, coordinate.Anchor.ElementId, coordinate.Anchor.Start );
    }

    /// <summary>Removes a recorded correspondence; one that is no longer recorded is refused as a stale library.</summary>
    public static ReferenceSystemLibrary Remove( ReferenceSystemLibrary library, Guid correspondence )
    {
        ArgumentNullException.ThrowIfNull( library );
        var existing = library.Correspondences.FirstOrDefault( candidate => candidate.Id == correspondence ) ??
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceSystemsChanged );
        return library with
        {
            Correspondences = library.Correspondences.Remove( existing )
        };
    }
}
