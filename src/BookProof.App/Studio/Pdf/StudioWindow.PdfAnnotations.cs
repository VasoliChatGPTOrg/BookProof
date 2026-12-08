using Avalonia.Automation;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private string? PdfRegionUnavailable() => State.PdfView.Continuous ? UiText.PdfRegionNeedsSinglePage : !State.ThreeWay || State.Mode != WorkMode.Compare || Session.Project.PdfContent.IsDefault ? UiText.ShowTheOriginalPDFInThreeWayCompareFirst :
        _scan.Rendering || _scan.RenderError is not null || _scan.Raster is null || _scan.RenderedPage != Session.Project.PdfPage || _scan.Identity is null ? UiText.WaitForTheSelectedPDFPageToRenderSuccessfully : null;

    private PdfReferenceRegion? DisplayedPdfRegion => Session.Project.PdfRegions.LastOrDefault( region =>
        region.Page == Session.Project.PdfPage && region.IsValid( _scan.PageCount ) && string.Equals( region.SourceHash, _scan.Identity, StringComparison.OrdinalIgnoreCase ) );

    private void UpdatePdfReferenceRegion()
    {
        UpdatePdfInspector();
        if ( _livePdfImage is not PdfReferenceImage image )
            return;
        image.Region = DisplayedPdfRegion;
        var help = UiText.Format( UiText.ReadOnlyPdfPageHelp, Session.Project.PdfPage ) + ( image.Region is null ? UiText.NoPdfRegionHelp : UiText.PdfRegionHelp );
        help += UiText.Format( UiText.PdfAppearanceHelpSuffix, State.PdfView.NightColors ? UiText.PdfNightColorsHelp : UiText.PdfOriginalColors );
        Describe( image, help, help );
    }

    private async Task EditPdfRegionAsync( bool clear )
    {
        if ( Refused( PdfRegionUnavailable() ) )
            return;
        ActivatePdfSource();
        var hash = _scan.Identity!;
        var page = Session.Project.PdfPage;
        if ( clear )
        {
            Session.ClearPdfRegion( hash, page );
            UpdatePdfReferenceRegion();
            return;
        }
        var current = Session.Project.PdfRegions.LastOrDefault( r => r.Page == page && r.SourceHash == hash && r.IsValid( _scan.PageCount ) ) ?? PdfReferenceRegion.Default( hash, page );
        var candidate = await Dialogs.PdfRegionAsync( this, current, _scan.PageCount );
        if ( candidate is null || _closed )
            return;
        if ( _scan.Identity != hash || Session.Project.PdfPage != page || candidate.SourceHash != hash || candidate.Page != page || !candidate.IsValid( _scan.PageCount ) )
        {
            GlobalStatus.Text = UiText.ThePDFChangedOrTheRectangleIsInvalidSelect;
            return;
        }
        Session.SetPdfRegion( candidate );
        UpdatePdfReferenceRegion();
        GlobalStatus.Text = UiText.ManualPDFReferenceRectangleSetNoReviewVerificationRecorded;
    }

    private PdfVerification? VerificationContext( int page )
    {
        var change = _liveChange;
        var comparison = LiveComparison;
        if ( change is null || comparison is null || _scan.Identity is null || page < 1 || page > _scan.PageCount || !_analysis.IsComparisonCurrent( Session.Project ) )
            return null;
        var marker = comparison.Before.PageAt( change.BeforeStart );
        var mapping = marker is null ? null : Session.Project.PageMapping.Describe( marker, _liveBaselinePages );
        if ( mapping?.PdfPage is { } resolved && resolved != page )
            return null;
        var signature = JsonSerializer.Serialize( new VerificationSignature( marker?.Key, marker?.Label, marker?.Order, mapping?.Basis, mapping?.Anchor, Session.Project.PageMapping.Offset ),
            SignatureJson.Default.VerificationSignature );
        var region = Session.Project.PdfRegions.LastOrDefault( r => r.IsValid( _scan.PageCount ) && r.SourceHash == _scan.Identity && r.Page == page );
        return new( change.Fingerprint,
            _scan.Identity,
            page,
            change.BeforeStart,
            change.BeforeLength,
            change.AfterStart,
            change.AfterLength,
            comparison.Before.BlockAt( change.BeforeStart )?.Document,
            comparison.After.BlockAt( change.AfterStart )?.Document,
            signature,
            region,
            DateTimeOffset.UtcNow,
            comparison.Options.Scope );
    }

    internal PdfVerification? CurrentPdfVerification()
    {
        return _liveChange is null
            ? null
            : Session.Project.PdfVerifications.LastOrDefault( v => v.Fingerprint == _liveChange.Fingerprint && VerificationContext( v.Page ) is { } context && v.Matches( context ) );
    }

    private bool HasStalePdfVerification()
    {
        if ( _liveChange is null || LiveComparison is null || CurrentPdfVerification() is not null )
            return false;
        var path = LiveComparison.Before.BlockAt( _liveChange.BeforeStart )?.Document;
        return Session.Project.PdfVerifications.Any( v => v.Fingerprint == _liveChange.Fingerprint || v.Scope == LiveComparison.Options.Scope && v.BeforeStart == _liveChange.BeforeStart && v.BeforeLength == _liveChange.BeforeLength && v.BeforePath == path );
    }

    private string? PdfVerificationUnavailable()
    {
        if ( _liveChange is null )
            return UiText.SelectACommittedChangeFirst;
        if ( CurrentPdfVerification() is not null )
            return null;
        if ( PdfRegionUnavailable() is { } unavailable )
            return unavailable;
        if ( Session.Buffers.Any( b => b is { Side: BookSide.Revision, Modified: true } ) )
            return UiText.ApplyOrDiscardRevisionDraftsBeforeRecordingPDFVerification;
        return VerificationContext( Session.Project.PdfPage ) is null ? UiText.ShowTheSelectedChangeSResolvedPhysicalPDFPage : null;
    }

    private void UpdatePdfVerificationControls()
    {
        var proof = CurrentPdfVerification();
        var label = proof is null ? UiText.VerifyAgainstPdfCaption : UiText.ClearPdfVerificationCaption;
        var reason = CommandUnavailable( "verify-pdf" );
        foreach ( var control in Commands.GetValueOrDefault( "verify-pdf" ) ?? [] )
        {
            control.IsEnabled = reason is null;
            if ( control is Button button )
            {
                button.Content = Row( Glyph( "reviewed" ), Text( label ) );
            }

            AutomationProperties.SetName( control, label );
            ToolTip.SetTip( control, reason ?? ( proof is null ? UiText.CreatePdfVerificationHelp : UiText.Format( UiText.ClearPdfVerificationHelp, proof.Page ) ) );
        }
    }

    private void TogglePdfVerification()
    {
        if ( Refused( PdfVerificationUnavailable() ) )
            return;
        if ( CurrentPdfVerification() is { } existing )
        {
            Session.ClearPdfVerification( existing.Fingerprint );
            GlobalStatus.Text = UiText.PDFVerificationCleared;
            return;
        }
        var context = VerificationContext( Session.Project.PdfPage )!;
        Session.RecordPdfVerification( context );
        GlobalStatus.Text = UiText.Format( UiText.ManualPDFVerificationRecordedForChangePhysicalPDFPage, _liveChange!.Number, context.Page );
    }

    private readonly PdfInspectorPanel _pdfInspection;

    private void UpdatePdfInspector()
    {
        var loaded = !_pdfRetired && !Session.Project.PdfContent.IsDefault && _scan.PageCount > 0;
        var ready = loaded && _scan is { Rendering: false, RenderError: null, Raster: not null } && _scan.RenderedPage == Session.Project.PdfPage;
        // Both views borrow one owned display bitmap. Collapse releases the binding, not the cache.
        var visible = ready && _pdfInspection.Root.IsExpanded;
        _pdfInspection.Image.Source = visible ? _scan.Raster : null;
        _pdfInspection.Image.IsVisible = visible;
        _pdfInspection.Preview.IsVisible = visible;
        if ( visible )
        {
            _pdfInspection.Image.Width = _scan.Raster!.Size.Width;
            _pdfInspection.Image.Height = _scan.Raster.Size.Height;
        }
        _pdfInspection.Image.Region = visible ? DisplayedPdfRegion : null;
        var appearance = State.PdfView.NightColors ? UiText.PdfNightColors : UiText.PdfOriginalColors;
        var status = !loaded ? UiText.PdfInspectorEmpty :
            _scan.Rendering ? UiText.Format( UiText.RenderingPDFPage, Session.Project.PdfPage ) : _scan.RenderError ?? UiText.Format( UiText.PdfInspectorStatus, Session.Project.PdfName, Session.Project.PdfPage, _scan.PageCount, appearance );
        _pdfInspection.Status.Text = status;
        Describe( _pdfInspection.Status, status );
        var help = loaded ? UiText.Format( UiText.PdfInspectorHelp, Session.Project.PdfPage, _scan.PageCount, appearance ) + ( _pdfInspection.Image.Region is null ? UiText.PdfInspectorNoRegion : UiText.PdfInspectorRegion ) : UiText.PdfInspectorUnavailable;
        Describe( _pdfInspection.Image, help, help );
        _pdfInspection.Previous.IsEnabled = loaded && Session.Project.PdfPage > 1;
        _pdfInspection.Next.IsEnabled = loaded && Session.Project.PdfPage < _scan.PageCount;
        _pdfInspection.Retry.IsVisible = loaded && _scan.RenderError is not null;
    }

    private readonly WorkerSlots _pdfDisplayGate = new( 1 );

    private MenuItem PdfMenuItem( string id, string label, bool check = false )
    {
        var item = new MenuItem
        {
            Header = label
        };
        if ( check )
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
        }

        Track( id, item );
        item.Click += ( _, _ ) => StartCommand( id );
        Views.Register( () => Commands[ id ].Remove( item ) );
        return item;
    }

    private async Task TogglePdfNightColorsAsync()
    {
        if ( Session.Project.PdfContent.IsDefault )
        {
            GlobalStatus.Text = UiText.OpenAPDFFirst;
            return;
        }
        CapturePdfReading();
        State.PdfView.NightColors = !State.PdfView.NightColors;
        Session.Touch();
        UpdatePdfAppearanceControls();
        _livePdfContinuous?.RenderAgain();
        await RenderLivePdfAsync();
        GlobalStatus.Text = State.PdfView.NightColors ? UiText.PDFNightColorsDisplayOnlyOriginalPDFUnchanged : UiText.PDFOriginalColorsRestoredOriginalPDFUnchanged;
    }

    private void UpdatePdfAppearanceControls()
    {
        foreach ( var item in ( Commands.GetValueOrDefault( "pdf-night-colors" ) ?? [] ).OfType<MenuItem>() )
        {
            item.IsChecked = State.PdfView.NightColors;
        }

        var appearance = State.PdfView.NightColors ? UiText.PdfNightColorsHelp : UiText.PdfOriginalColors;
        if ( _livePdfZoomLabel is not null )
        {
            var zoom = State.PdfView.FitPage ? UiText.FitPage : State.PdfView.FitWidth ? UiText.FitWidth : $"{State.PdfView.Zoom:P0}";
            _livePdfZoomLabel.Text = State.PdfView.NightColors ? UiText.Format( UiText.CombinedPositions, zoom, UiText.PdfNightColors ) : zoom;
            Explain( _livePdfZoomLabel, appearance );
        }
        UpdatePdfReferenceRegion();
    }

    /// <summary>
    /// The page mapping a PDF verification was made under, written as indented JSON with these members in this order; a
    /// saved verification is current only while the signature is the same text.
    /// </summary>
    private sealed record VerificationSignature( string? Key, string? Label, int? Order, PageMappingBasis? Basis, PageCalibration? Anchor, int Offset );

    [ JsonSourceGenerationOptions( WriteIndented = true ) ]
    [ JsonSerializable( typeof( VerificationSignature ) ) ]
    private sealed partial class SignatureJson : JsonSerializerContext;
}
