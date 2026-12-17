using System.Runtime.CompilerServices;

namespace Vipl.BookProof.Core;

/// <summary>
/// A correspondence a person confirmed between locators of two different schemes of one work (#609, docs/design/reference-coordinates.md):
/// Kant A19 is B33, a passage of one versification is a verse of another. It is symmetric, refers to locators rather than to places, so it
/// holds in every text that carries either scheme, and is never derived: BookProof records it only when a person confirms it.
/// <paramref name="Provenance"/> is verified, may name the edition consulted (Source) and records the person's stated basis, such as a
/// concordance entry, as Evidence. Two correspondences are equal when every field is equal.
/// </summary>
public sealed record ReferenceCorrespondence( Guid Id, ReferenceLocator From, ReferenceLocator To, ReferenceProvenance Provenance )
{
    /// <summary>The locator in <paramref name="scheme"/>, or null when the correspondence names no locator of that scheme.</summary>
    public ReferenceLocator? In( string scheme ) => From.Scheme == scheme ? From : To.Scheme == scheme ? To : null;

    /// <summary>The locator opposite the one in <paramref name="scheme"/>, or null when the correspondence names no locator of that scheme.</summary>
    public ReferenceLocator? Opposite( string scheme ) => From.Scheme == scheme ? To : To.Scheme == scheme ? From : null;

    /// <summary>The two locators in the ordinal order of their schemes, so that a correspondence and its reverse are one pair.</summary>
    internal ( ReferenceLocator, ReferenceLocator ) Pair => string.CompareOrdinal( From.Scheme, To.Scheme ) < 0 ? ( From, To ) : ( To, From );

    internal long HistoryBytes => Unsafe.SizeOf<Guid>() + LocatorBytes( From ) + LocatorBytes( To ) + ProvenanceBytes( Provenance );

    /// <summary>
    /// A nonempty identity; two locators that their known schemes accept, of different schemes of the same work; and well-formed verified
    /// provenance. A correspondence within one scheme would contradict its labels, and one between works is not an edition mapping.
    /// </summary>
    internal bool IsValid( Func<string, ReferenceScheme?> schemes, Func<string, bool> knownSource ) => Id != Guid.Empty &&
        AcceptsLocators( From, To, schemes ) && Provenance is { Certainty: ReferenceCertainty.Verified } && Provenance.IsValid( knownSource );

    // Deserialized input can contain nulls before the library validates it.
    private static bool AcceptsLocators( ReferenceLocator? from, ReferenceLocator? to, Func<string, ReferenceScheme?> schemes ) =>
        from is not null && to is not null && schemes( from.Scheme ) is { } first && schemes( to.Scheme ) is { } second &&
        first.Id != second.Id && first.Work == second.Work && first.Accepts( from ) && second.Accepts( to );

    private static long LocatorBytes( ReferenceLocator? locator ) => locator is null ? 0 :
        CitationLibrary.TextBytes( locator.Scheme ) + LabelBytes( locator.Start ) + LabelBytes( locator.End );

    private static long LabelBytes( ReferenceLabel? label ) => label?.HistoryBytes ?? 0;

    private static long ProvenanceBytes( ReferenceProvenance? provenance ) => provenance?.HistoryBytes ?? 0;
}

/// <summary>
/// Confirms and removes correspondences (#609). Each returns a new library for <see cref="EditingSession.ChangeReferences"/>, which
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
        string? source = null, string? basis = null )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( from );
        ArgumentNullException.ThrowIfNull( to );
        if ( library.FindScheme( from.Scheme ) is not { } first || library.FindScheme( to.Scheme ) is not { } second )
        {
            throw new BookOperationRefusedException( ErrorText.ReferenceSchemeNotFound );
        }
        if ( !first.Accepts( from ) || !second.Accepts( to ) )
        {
            throw new BookOperationRefusedException( ErrorText.ReferenceLabelNotInScheme );
        }
        if ( first.Id == second.Id )
        {
            throw new BookOperationRefusedException( ErrorText.ReferenceCorrespondenceSameScheme );
        }
        if ( first.Work != second.Work )
        {
            throw new BookOperationRefusedException( ErrorText.ReferenceCorrespondenceOtherWork );
        }

        ReferenceCorrespondence confirmed = new( Guid.NewGuid(),
            from,
            to,
            new( ReferenceCertainty.Verified )
            {
                Source = string.IsNullOrWhiteSpace( source ) ? null : source,
                Evidence = string.IsNullOrWhiteSpace( basis ) ? null : basis.Trim()
            } );
        if ( library.Correspondences.Any( existing => existing.Pair == confirmed.Pair ) )
        {
            throw new BookOperationRefusedException( ErrorText.ReferenceCorrespondenceExists );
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
        List<( ReferenceLocator From, ReferenceLocator To )> pairs = [];
        foreach ( var coordinate in library.Find( locator ).Where( Certain ) )
        {
            ReferenceLocator from = new( scheme.Id, coordinate.Label );
            foreach ( var other in library.Coordinates.Where( other => other.Scheme != scheme.Id && Certain( other ) && other.Side == coordinate.Side &&
                library.FindScheme( other.Scheme )?.Work == scheme.Work && SamePlace( other.Anchor!, coordinate.Anchor! ) ) )
            {
                ReferenceLocator to = new( other.Scheme, other.Label );
                var pair = new ReferenceCorrespondence( Guid.Empty, from, to, new( ReferenceCertainty.Verified ) ).Pair;
                if ( recorded.Add( pair ) )
                {
                    pairs.Add( ( from, to ) );
                }
            }
        }

        return [ .. pairs ];

        static bool Certain( ReferenceCoordinate coordinate ) => coordinate.Anchor is not null && coordinate.Alternatives.IsDefaultOrEmpty;

        static bool SamePlace( CitationAnchor first, CitationAnchor second ) => first.Path == second.Path && first.ElementId == second.ElementId && first.Start == second.Start;
    }

    /// <summary>Removes a recorded correspondence; one that is no longer recorded is refused as a stale library.</summary>
    public static ReferenceSystemLibrary Remove( ReferenceSystemLibrary library, Guid correspondence )
    {
        ArgumentNullException.ThrowIfNull( library );
        var existing = library.Correspondences.FirstOrDefault( candidate => candidate.Id == correspondence ) ??
            throw new BookOperationRefusedException( ErrorText.ReferenceSystemsChanged );
        return library with
        {
            Correspondences = library.Correspondences.Remove( existing )
        };
    }
}
