using System.Globalization;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>What importing one scan marker did.</summary>
public enum ScanMarkerOutcome
{
    /// <summary>A new coordinate records the marker with its provenance.</summary>
    Added,

    /// <summary>A coordinate already records this marker of the same scan page; nothing is added again.</summary>
    AlreadyCaptured,

    /// <summary>A coordinate of the scheme at the same place already has this label, for example from a replaced scan; it is kept.</summary>
    Confirmed,

    /// <summary>A coordinate of the scheme at the same place has another label; both readings stay as they are for a person to decide.</summary>
    Conflict
}

/// <summary>One marker's import: its outcome, its placement and the coordinate that records or contradicts it.</summary>
public sealed record ScanMarkerResult( ScanMarker Marker, ScanMarkerOutcome Outcome, ScanMarkerPlacementStatus Placement, Guid Coordinate );

/// <summary>The library after an import and what happened to each marker.</summary>
public sealed record ReferenceCaptureResult( ReferenceSystemLibrary Library, ImmutableArray<ScanMarkerResult> Markers )
{
    public int Count( ScanMarkerOutcome outcome ) => Markers.Count( marker => marker.Outcome == outcome );
}

/// <summary>
/// Capture and verification of reference coordinates against a scan (#607, docs/design/reference-coordinates.md). Each operation returns
/// a new library for <see cref="ReferenceProject.ChangeReferences"/>, which commits it as one Undo step; the scan itself is only read.
/// Imported labels are observed or inferred and keep their evidence; only an explicit verification or correction makes them verified,
/// and an existing coordinate is never overwritten by a reading.
/// </summary>
public static class ReferenceCapture
{
    /// <summary>
    /// Records the markers read from the scan with identity <paramref name="scan"/> as coordinates of their scheme, placed by their context
    /// where it is unique. A marker that is already recorded, or that agrees or disagrees with a coordinate at the same place, adds
    /// nothing and is reported. <paramref name="source"/> names the edition the scan shows. The revision is read once for all markers.
    /// </summary>
    public static ReferenceCaptureResult Import( ReferenceSystemLibrary library, Book revision, IReadOnlyList<ScanMarker> markers, string scan, string? source,
        CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( markers );
        var coordinates = library.Coordinates.ToBuilder();
        var results = ImmutableArray.CreateBuilder<ScanMarkerResult>( markers.Count );

        // The revision is read once for the whole import, and only when a marker needs a place (#686).
        ScanMarkerIndex? index = null;
        foreach ( var marker in markers )
        {
            ct.ThrowIfCancellationRequested();
            if ( library.FindScheme( marker.Scheme ) is null )
            {
                throw new BookOperationRefusedException( ReferencesErrors.ReferenceSchemeNotFound );
            }

            var recorded = coordinates.FirstOrDefault( coordinate => coordinate.Side == BookSide.Revision && coordinate.Scheme == marker.Scheme &&
                Records( coordinate.Provenance, marker, scan ) );
            if ( recorded is not null )
            {
                results.Add( new( marker, ScanMarkerOutcome.AlreadyCaptured, recorded.Anchor is null ? ScanMarkerPlacementStatus.NotFound : ScanMarkerPlacementStatus.Placed, recorded.Id ) );
                continue;
            }

            index ??= new( revision, ct );
            var placement = index.Place( marker.Context, ct );
            var there = placement.Anchor is { } anchor
                ? coordinates.FirstOrDefault( coordinate => coordinate.Side == BookSide.Revision && coordinate.Scheme == marker.Scheme && SamePlace( coordinate.Anchor, anchor ) )
                : null;
            if ( there is not null )
            {
                var agrees = marker.Readings().Contains( there.Label ) || there.Readings().Contains( marker.Label );
                results.Add( new( marker, agrees ? ScanMarkerOutcome.Confirmed : ScanMarkerOutcome.Conflict, placement.Status, there.Id ) );
                continue;
            }

            ReferenceCoordinate added = new( Guid.NewGuid(), marker.Scheme, marker.Label, placement.Anchor )
            {
                Alternatives = marker.Alternatives,
                Provenance = new( marker.Certainty )
                {
                    Source = source,
                    Scan = scan,
                    PdfPage = marker.PdfPage,
                    PrintedPage = marker.PrintedPage,
                    Evidence = marker.Evidence,
                    Region = marker.Region
                }
            };
            coordinates.Add( added );
            results.Add( new( marker, ScanMarkerOutcome.Added, placement.Status, added.Id ) );
        }

        return new( library with
        {
            Coordinates = coordinates.ToImmutable()
        }, results.MoveToImmutable() );
    }

    /// <summary>Confirms the label as it stands: the coordinate becomes verified, its alternatives are dismissed and its evidence is kept.</summary>
    public static ReferenceSystemLibrary Verify( ReferenceSystemLibrary library, Guid coordinate ) => Change( library, coordinate, existing => existing with
    {
        Alternatives = [],
        Provenance = Verified( existing.Provenance )
    } );

    /// <summary>Replaces a misread or wrong label with the one a person reads in the source; the exact evidence that was read stays.</summary>
    public static ReferenceSystemLibrary Correct( ReferenceSystemLibrary library, Guid coordinate, ReferenceLabel label ) => Change( library,
        coordinate,
        existing =>
    {
        if ( !library.FindScheme( existing.Scheme )!.Accepts( label ) )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceLabelNotInScheme );
        }

        return existing with
        {
            Label = label,
            Alternatives = [],
            Provenance = Verified( existing.Provenance )
        };
    } );

    /// <summary>
    /// Assigns a label by hand, as a verified coordinate without read evidence: at <paramref name="anchor"/> when given, otherwise as a
    /// label known on scan page <paramref name="pdfPage"/> whose place in the revision is not known yet. <paramref name="side"/> (#609)
    /// is the text the anchor belongs to; the read-only original takes labels without a byte changing.
    /// </summary>
    public static ( ReferenceSystemLibrary Library, Guid Coordinate ) Assign( ReferenceSystemLibrary library, string scheme, ReferenceLabel label, CitationAnchor? anchor,
        string? scan, int? pdfPage, string? source, BookSide side = BookSide.Revision )
    {
        if ( library.FindScheme( scheme ) is not { } definition )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceSchemeNotFound );
        }
        if ( !definition.Accepts( label ) )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceLabelNotInScheme );
        }

        ReferenceCoordinate assigned = new( Guid.NewGuid(), scheme, label, anchor )
        {
            Side = side,
            Provenance = new( ReferenceCertainty.Verified )
            {
                Source = source,
                Scan = scan,
                PdfPage = scan is null ? null : pdfPage
            }
        };
        return ( library with
        {
            Coordinates = library.Coordinates.Add( assigned )
        }, assigned.Id );
    }

    /// <summary>
    /// Defines a scheme to capture from a scan: with an empty <paramref name="prefix"/> the page numbers printed in a source edition
    /// (a free-text level of the scan's source), otherwise numbers written after the prefix, as Kant's A and B. The library's first work
    /// is used, or one named <paramref name="workTitle"/> is defined; the scan's source is the one titled <paramref name="sourceTitle"/>
    /// for that work, defined when missing. A definition whose labels could not be read back is refused.
    /// </summary>
    public static ( ReferenceSystemLibrary Library, string Scheme ) DefineScanScheme( ReferenceSystemLibrary library, string name, string prefix, string workTitle,
        string sourceTitle )
    {
        name = name.Trim();
        prefix = prefix.Trim();
        var works = library.Works;
        var work = works.FirstOrDefault();
        if ( work is null )
        {
            work = new( FreeIdentifier( "work", works.Select( existing => existing.Id ) ), workTitle.Trim() );
            works = works.Add( work );
        }

        var sources = library.Sources;
        var source = sources.FirstOrDefault( existing => existing.Work == work.Id && existing.Title == sourceTitle.Trim() );
        if ( source is null )
        {
            source = new( FreeIdentifier( "source", sources.Select( existing => existing.Id ) ), work.Id, sourceTitle.Trim() );
            sources = sources.Add( source );
        }

        var id = FreeIdentifier( "scheme", library.Schemes.Select( existing => existing.Id ) );
        ReferenceScheme scheme = prefix.Length == 0
            ? new( id, 1, name, work.Id, [ new( "page", ReferenceLevelKind.Text ) ], source.Id )
            : new( id, 1, name, work.Id, [ new( "page", ReferenceLevelKind.Number, prefix ) ] );
        var defined = library with
        {
            Works = works,
            Sources = sources,
            Schemes = library.Schemes.Add( scheme )
        };
        try
        {
            defined.Validate();
        }
        catch ( InvalidDataException )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceSchemeNotDefinable );
        }

        return ( defined, id );
    }

    /// <summary>The library's source titled <paramref name="title"/>, by which a scan's evidence names its edition.</summary>
    public static string? SourceTitled( ReferenceSystemLibrary library, string? title ) => title is null ? null : library.Sources.FirstOrDefault( source => source.Title == title.Trim() )?.Id;

    private static ReferenceSystemLibrary Change( ReferenceSystemLibrary library, Guid coordinate, Func<ReferenceCoordinate, ReferenceCoordinate> change )
    {
        var existing = library.Coordinates.FirstOrDefault( candidate => candidate.Id == coordinate ) ?? throw new BookOperationRefusedException( ReferencesErrors.ReferenceSystemsChanged );
        return library with
        {
            Coordinates = library.Coordinates.Replace( existing, change( existing ) )
        };
    }

    private static ReferenceProvenance Verified( ReferenceProvenance? provenance ) => ( provenance ?? new( ReferenceCertainty.Verified ) ) with
    {
        Certainty = ReferenceCertainty.Verified
    };

    /// <summary>
    /// Whether the provenance records this marker: the same scan, physical page and evidence; an inferred marker has no evidence and is
    /// recorded by any label of that page without evidence, inferred, verified or assigned.
    /// </summary>
    private static bool Records( ReferenceProvenance? provenance, ScanMarker marker, string scan ) => provenance is { PdfPage: { } page } &&
        page == marker.PdfPage && string.Equals( provenance.Scan, scan, StringComparison.OrdinalIgnoreCase ) &&
        provenance.Evidence == marker.Evidence;

    internal static bool SamePlace( CitationAnchor? existing, CitationAnchor anchor ) => existing is not null && existing.Path == anchor.Path &&
        existing.ElementId == anchor.ElementId && existing.Start == anchor.Start;

    private static string FreeIdentifier( string stem, IEnumerable<string> taken )
    {
        var used = taken.ToHashSet( StringComparer.Ordinal );
        var number = 1;
        while ( used.Contains( stem + "-" + number.ToString( CultureInfo.InvariantCulture ) ) )
        {
            number ++;
        }

        return stem + "-" + number.ToString( CultureInfo.InvariantCulture );
    }
}
