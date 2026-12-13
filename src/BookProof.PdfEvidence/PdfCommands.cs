using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PdfEvidence;

internal enum PdfAnchorAction
{
    Set, Remove, Reset
}

public sealed record PdfAlignmentActions( Func<PageMarker?> Marker, Func<PageCalibration?> Selected, Action ClearSelection,
    Action CancelSync, Func<Task> Follow );

public sealed record PdfRemoval( Func<string?, Task<bool>> Confirm, Action Release, Func<Task> Refresh );

public sealed record PdfViewActions( Func<int, Task> Move, Action ApplyFit, Action<bool> StepZoom,
    Func<Task> Retry, Func<Task> Night, Func<Task> Continuous );

public sealed record PdfReviewActions( Func<bool> Ready, Func<bool> HasChange, Func<bool> Verified, Func<bool> Resolved,
    Func<bool, Task> EditRegion, Action Verify );

/// <summary>The shared router resolves the current project at dispatch. Page rendering and dialogs belong to the host.</summary>
public sealed class PdfCommands( Func<PdfEvidenceSession?> current, Func<bool> writing, Func<string, string> text )
{
    private const string Night = "pdf-night-colors";
    private const string Verify = "verify-pdf";
    private const string Region = "pdf-reference-region";
    private const string ClearRegion = "pdf-clear-region";
    private const string Detach = "remove-pdf-source";
    private const string Previous = "pdf-previous";
    private const string Next = "pdf-next";
    private const string FitWidth = "pdf-fit";
    private const string FitPage = "pdf-fit-page";
    private const string Continuous = "pdf-continuous";
    private const string ZoomIn = "pdf-zoom-in";
    private const string ZoomOut = "pdf-zoom-out";
    private const string Retry = "pdf-retry";
    private const string SetAnchor = "set-anchor";
    private const string RemoveAnchor = "remove-anchor";
    private const string ResetAnchors = "reset-anchors";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Appearance { get; } = [
        ( Night, "TogglePDFNightColorsDisplayOnly", "pdf-source" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Verification { get; } = [
        ( Verify, "ToggleManualVerificationOfSelectedChangeAgainstPDF", "reviewed" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Reference { get; } = [
        ( Region, "SetPDFReferenceRectangle", "page-anchor" )
    ];

    public static ImmutableArray<( string Id, string TitleKey )> Clear { get; } = [
        ( ClearRegion, "ClearPDFReferenceRectangle" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Sources { get; } = [
        ( Detach, "RibbonRemoveScannedPdf", "trash" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Pages { get; } = [
        ( Previous, "PreviousPDFPage", "previous" ),
        ( Next, "NextPDFPage", "next" ),
        ( FitWidth, "FitPDFWidth", "fit-width" ),
        ( FitPage, "FitPDFPage", "pages" ),
        ( Continuous, "ContinuousPdfView", "continuous" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Tools { get; } = [
        ( ZoomIn, "ZoomInPDF", "zoom-in" ),
        ( ZoomOut, "ZoomOutPDF", "zoom-out" ),
        ( Retry, "RenderThisPDFPageAgain", "redo" ),
        ( SetAnchor, "CalibratePDFPageAnchor", "page-anchor" )
    ];

    public static ImmutableArray<( string Id, string TitleKey )> RemoveAnchors { get; } = [
        ( RemoveAnchor, "RemovePDFPageAnchor" ),
        ( ResetAnchors, "ResetPDFPageAnchors" )
    ];

    public void Register<T>( CommandRegistry<T> router, PdfViewActions view, PdfAlignmentActions alignment, PdfRemoval removal,
        PdfReviewActions review ) where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            router.Register( Previous, () => view.Move( - 1 ), ScanUnavailable );
            router.Register( Next, () => view.Move( 1 ), ScanUnavailable );
            router.Register( FitWidth, () => current()?.Fit( false, view.ApplyFit ), ScanUnavailable );
            router.Register( FitPage, () => current()?.Fit( true, view.ApplyFit ), ScanUnavailable );
            router.Register( Continuous, view.Continuous, ScanUnavailable );
            router.Register( ZoomIn, () => view.StepZoom( true ), ScanUnavailable );
            router.Register( ZoomOut, () => view.StepZoom( false ), ScanUnavailable );
            router.Register( Retry, view.Retry, ScanUnavailable );
            router.Register( Night, view.Night, ScanUnavailable );
            router.Register( Detach, () => current()?.RemoveAsync( removal, writing, text ) ?? Task.CompletedTask, RemovalUnavailable );
            router.Register( Verify, review.Verify, () => VerificationUnavailable( review ) );
            router.Register( Region, () => review.EditRegion( false ), () => RegionUnavailable( review ) );
            router.Register( ClearRegion, () => review.EditRegion( true ), () => RegionUnavailable( review ) );
            router.Register( SetAnchor, () => Align( PdfAnchorAction.Set ), () => AnchorUnavailable( alignment, PdfAnchorAction.Set ) );
            router.Register( RemoveAnchor, () => Align( PdfAnchorAction.Remove ), () => AnchorUnavailable( alignment, PdfAnchorAction.Remove ) );
            router.Register( ResetAnchors, () => Align( PdfAnchorAction.Reset ), () => AnchorUnavailable( alignment, PdfAnchorAction.Reset ) );
        } );
        return;

        Task Align( PdfAnchorAction action ) => current()?.AlignAsync( alignment, action, text ) ?? Task.CompletedTask;
    }

    private string? ScanUnavailable() => Unavailable( current(), text );

    public static string? Unavailable( PdfEvidenceSession? session, Func<string, string> text ) =>
        session?.Loaded == true ? null : text( "OpenAnOriginalPDFFirst" );

    private string? RemovalUnavailable() => current()?.Loaded != true ? text( "NoPDFLoaded2" ) :
        writing() ? text( "WaitForTheCurrentFileWriteToFinish" ) : null;

    private string? AnchorUnavailable( PdfAlignmentActions alignment, PdfAnchorAction action )
    {
        if ( writing() )
            return text( "WaitForTheCurrentFileWriteToFinish" );
        if ( current() is not { Loaded: true } scan )
            return text( "OpenAnOriginalPDFFirst" );
        switch ( action )
        {
            case PdfAnchorAction.Reset:
                return scan.HasAnchors ? null : text( "NoExplicitAnchorsToReset" );
            case PdfAnchorAction.Remove when alignment.Selected() is not null:
                return null;
            case PdfAnchorAction.Set:
            case PdfAnchorAction.Remove:
                if ( alignment.Marker() is not { } marker )
                    return text( "SelectAnUnambiguousOriginalPageMarkerFirst" );
                return action == PdfAnchorAction.Remove && !scan.HasAnchor( marker.Key ) ? text( "ThisMarkerHasNoExplicitAnchor" ) : null;
            default:
                throw new ArgumentOutOfRangeException( nameof( action ) );
        }
    }

    private string? RegionUnavailable( PdfReviewActions review )
    {
        var scan = current();
        if ( scan?.Continuous == true )
            return text( "PdfRegionNeedsSinglePage" );
        if ( scan is not { Loaded: true, ThreeWay: true } )
            return text( "ShowTheOriginalPDFInThreeWayCompareFirst" );
        return review.Ready() ? null : text( "WaitForTheSelectedPDFPageToRenderSuccessfully" );
    }

    private string? VerificationUnavailable( PdfReviewActions review )
    {
        if ( !review.HasChange() || current() is not { } scan )
            return text( "SelectACommittedChangeFirst" );
        if ( review.Verified() )
            return null;
        if ( RegionUnavailable( review ) is { } unavailable )
            return unavailable;
        if ( scan.HasRevisionDraft )
            return text( "ApplyOrDiscardRevisionDraftsBeforeRecordingPDFVerification" );
        return review.Resolved() ? null : text( "ShowTheSelectedChangeSResolvedPhysicalPDFPage" );
    }
}
