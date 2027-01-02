using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Automation;

namespace Vipl.BookProof.PdfEvidence;

public sealed partial class PdfPagePresenter
{
    /// <summary>The preview of the displayed page in the window's inspector.</summary>
    public PdfInspectorPanel Inspector => field ??= CreateInspector();

    private PdfInspectorPanel CreateInspector()
    {
        PdfInspectorPanel inspector = new( names,
            PdfIconButton( "pdf-previous", PdfEvidenceText.PreviousPDFPage, "previous" ),
            PdfIconButton( "pdf-next", PdfEvidenceText.NextPDFPage, "next" ),
            host.Command( "pdf-retry", PdfEvidenceText.RetryPage, "redo" ),
            host.Command( "open-pdf", PdfEvidenceText.OpenPDF, "pdf-source" ),
            host.ThreeWayCommand() );
        inspector.Image.Bind( PdfReferenceImage.RegionBrushProperty, inspector.Image.GetResourceObservable( "Studio.Accent" ) );
        inspector.Root.PropertyChanged += ( _, e ) =>
        {
            if ( e.Property == Expander.IsExpandedProperty )
            {
                UpdatePdfInspector();
            }
        };
        return inspector;
    }

    private bool PdfPageReady() => Scan is { Rendering: false, CanRetry: false, Raster: not null, Identity: not null }
        && Scan.RenderedPage == Session.Project.PdfPage;

    private PdfReferenceRegion? DisplayedPdfRegion => Session.Project.PdfRegions.LastOrDefault( region =>
        region.Page == Session.Project.PdfPage && region.IsValid( Scan.PageCount ) && string.Equals( region.SourceHash, Scan.Identity, StringComparison.OrdinalIgnoreCase ) );

    /// <summary>The rectangle of a scan page where a reference label was read, shown while that page of that scan is displayed.</summary>
    private ( string Scan, int Page, Rect Fractions )? _labelEvidence;

    /// <summary>
    /// Shows <paramref name="page"/> with the rectangle where a reference label was read on it, given as fractions of the page (0 at the
    /// left and top, 1 at the right and bottom); null, or a rectangle that is empty or not inside the page, shows the page without one.
    /// The rectangle is only shown: nothing is stored, and it goes when another page or scan is displayed.
    /// </summary>
    public async Task ShowLabelEvidenceAsync( int page, Rect? fractions )
    {
        _labelEvidence = null;
        await SetLivePdfPageAsync( page, synchronize: false );
        if ( fractions is { Width: > 0, Height: > 0 } rectangle && new Rect( 0, 0, 1, 1 ).Contains( rectangle ) && Scan.Identity is { } identity && Session.Project.PdfPage == page )
        {
            _labelEvidence = ( identity, page, rectangle );
        }

        UpdatePdfReferenceRegion();
    }

    private void UpdatePdfReferenceRegion()
    {
        UpdatePdfInspector();
        if ( _labelEvidence is { } evidence && ( evidence.Page != Session.Project.PdfPage || evidence.Scan != Scan.Identity ) )
        {
            _labelEvidence = null;
        }

        ForgetWordBeside( Session.Project.PdfPage );
        if ( DisplayedImage is not PdfReferenceImage image )
            return;
        image.Region = DisplayedPdfRegion;
        image.LabelEvidence = _labelEvidence?.Fractions;
        ShowPassage();
        var help = ControlsText.Format( PdfEvidenceText.ReadOnlyPdfPageHelp, Session.Project.PdfPage ) + ( image.Region is null ? PdfEvidenceText.NoPdfRegionHelp : PdfEvidenceText.PdfRegionHelp );
        help += image.LabelEvidence is null ? "" : PdfEvidenceText.PdfLabelEvidenceHelp;
        help += image.Passage.IsEmpty ? "" : PdfEvidenceText.PdfPassageHelp;
        help += ControlsText.Format( PdfEvidenceText.PdfAppearanceHelpSuffix, State.PdfView.NightColors ? PdfEvidenceText.PdfNightColorsHelp : PdfEvidenceText.PdfOriginalColors );
        Describe( image, help, help );
    }

    private async Task EditPdfRegionAsync( bool clear )
    {
        ActivatePdfSource();
        var session = host.Evidence;
        var bytes = Session.Project.PdfContent;
        var hash = Scan.Identity!;
        var page = Session.Project.PdfPage;
        if ( clear )
        {
            Session.ClearPdfRegion( hash, page );
            UpdatePdfReferenceRegion();
            return;
        }
        var current = Session.Project.PdfRegions.LastOrDefault( r => r.Page == page && r.SourceHash == hash && r.IsValid( Scan.PageCount ) ) ?? PdfReferenceRegion.Default( hash, page );
        var candidate = await host.EditRegionAsync( current, Scan.PageCount );
        if ( candidate is null || host.Closed )
            return;
        if ( !ReferenceEquals( session, host.Evidence ) || bytes != Session.Project.PdfContent || Scan.Identity != hash ||
            Session.Project.PdfPage != page || candidate.SourceHash != hash || candidate.Page != page || !candidate.IsValid( Scan.PageCount )
            || host.CommandUnavailable( "pdf-reference-region" ) is not null )
        {
            host.ShowStatus( PdfEvidenceText.ThePDFChangedOrTheRectangleIsInvalidSelect );
            return;
        }
        Session.SetPdfRegion( candidate );
        UpdatePdfReferenceRegion();
        host.ShowStatus( PdfEvidenceText.ManualPDFReferenceRectangleSetNoReviewVerificationRecorded );
    }

    private PdfVerification? VerificationContext( int page )
    {
        var change = host.Change;
        var comparison = host.Comparison;
        if ( change is null || comparison is null || Scan.Identity is null || page < 1 || page > Scan.PageCount || !host.ComparisonCurrent )
            return null;
        var marker = comparison.Before.PageAt( change.BeforeStart );
        var mapping = marker is null ? null : Session.Project.PageMapping.Describe( marker, host.BaselinePages );
        if ( mapping?.PdfPage is { } resolved && resolved != page )
            return null;
        var signature = JsonSerializer.Serialize( new VerificationSignature( marker?.Key, marker?.Label, marker?.Order, mapping?.Basis, mapping?.Anchor, Session.Project.PageMapping.Offset ),
            SignatureJson.Default.VerificationSignature );
        var region = Session.Project.PdfRegions.LastOrDefault( r => r.IsValid( Scan.PageCount ) && r.SourceHash == Scan.Identity && r.Page == page );
        return new( change.Fingerprint,
            Scan.Identity,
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

    /// <summary>The manual verification of the selected change that its present page, mapping and rectangle still support.</summary>
    public PdfVerification? CurrentPdfVerification()
    {
        return host.Change is null
            ? null
            : Session.Project.PdfVerifications.LastOrDefault( v => v.Fingerprint == host.Change.Fingerprint && VerificationContext( v.Page ) is { } context && v.Matches( context ) );
    }

    public bool HasStalePdfVerification()
    {
        if ( host.Change is null || host.Comparison is null || CurrentPdfVerification() is not null )
            return false;
        var path = host.Comparison.Before.BlockAt( host.Change.BeforeStart )?.Document;
        return Session.Project.PdfVerifications.Any( v => v.Fingerprint == host.Change.Fingerprint || v.Scope == host.Comparison.Options.Scope && v.BeforeStart == host.Change.BeforeStart && v.BeforeLength == host.Change.BeforeLength && v.BeforePath == path );
    }

    public void UpdatePdfVerificationControls()
    {
        var proof = CurrentPdfVerification();
        var label = proof is null ? PdfEvidenceText.VerifyAgainstPdfCaption : PdfEvidenceText.ClearPdfVerificationCaption;
        var reason = host.CommandUnavailable( "verify-pdf" );
        foreach ( var control in host.Commands.GetValueOrDefault( "verify-pdf" ) ?? [] )
        {
            control.IsEnabled = reason is null;
            if ( control is Button button )
            {
                button.Content = Row( Glyph( "reviewed" ), Text( label ) );
            }

            AutomationProperties.SetName( control, label );
            ToolTip.SetTip( control, reason ?? ( proof is null ? PdfEvidenceText.CreatePdfVerificationHelp : ControlsText.Format( PdfEvidenceText.ClearPdfVerificationHelp, proof.Page ) ) );
        }
    }

    private void VerifySelectedChange()
    {
        TogglePdfVerification();
        host.UpdateSelectedChangeDetails();
    }

    private void TogglePdfVerification()
    {
        if ( CurrentPdfVerification() is { } existing )
        {
            Session.ClearPdfVerification( existing.Fingerprint );
            host.ShowStatus( PdfEvidenceText.PDFVerificationCleared );
            return;
        }
        var context = VerificationContext( Session.Project.PdfPage )!;
        Session.RecordPdfVerification( context );
        host.ShowStatus( ControlsText.Format( PdfEvidenceText.ManualPDFVerificationRecordedForChangePhysicalPDFPage, host.Change!.Number, context.Page ) );
    }

    private void UpdatePdfInspector()
    {
        var loaded = !_retired && !Session.Project.PdfContent.IsDefault && Scan.PageCount > 0;
        var ready = loaded && Scan is { Rendering: false, CanRetry: false, Raster: not null } && Scan.RenderedPage == Session.Project.PdfPage;
        // Both views borrow one owned display bitmap. Collapse releases the binding, not the cache.
        var visible = ready && Inspector.Root.IsExpanded;
        Inspector.Image.Source = visible ? Scan.Raster : null;
        Inspector.Image.IsVisible = visible;
        Inspector.Preview.IsVisible = visible;
        if ( visible )
        {
            Inspector.Image.Width = Scan.Raster!.Size.Width;
            Inspector.Image.Height = Scan.Raster.Size.Height;
        }
        Inspector.Image.Region = visible ? DisplayedPdfRegion : null;
        Inspector.Image.Passage = visible ? PassageOn( Session.Project.PdfPage ) : [];
        var appearance = State.PdfView.NightColors ? PdfEvidenceText.PdfNightColors : PdfEvidenceText.PdfOriginalColors;
        var status = !loaded ? PdfEvidenceText.PdfInspectorEmpty :
            Scan.Rendering ? ControlsText.Format( PdfEvidenceText.RenderingPDFPage, Session.Project.PdfPage ) : Scan.RenderError ?? ControlsText.Format( PdfEvidenceText.PdfInspectorStatus, Session.Project.PdfName, Session.Project.PdfPage, Scan.PageCount, appearance );
        Inspector.Status.Text = status;
        Describe( Inspector.Status, status );
        var help = loaded ? ControlsText.Format( PdfEvidenceText.PdfInspectorHelp, Session.Project.PdfPage, Scan.PageCount, appearance ) + ( Inspector.Image.Region is null ? PdfEvidenceText.PdfInspectorNoRegion : PdfEvidenceText.PdfInspectorRegion ) : PdfEvidenceText.PdfInspectorUnavailable;
        Describe( Inspector.Image, help, help );
        Inspector.Previous.IsEnabled = loaded && Session.Project.PdfPage > 1;
        Inspector.Next.IsEnabled = loaded && Session.Project.PdfPage < Scan.PageCount;
        Inspector.Retry.IsVisible = loaded && Scan.CanRetry;
    }

    private async Task TogglePdfNightColorsAsync()
    {
        if ( Session.Project.PdfContent.IsDefault )
        {
            host.ShowStatus( PdfEvidenceText.OpenAPDFFirst );
            return;
        }
        CapturePdfReading();
        State.PdfView.NightColors = !State.PdfView.NightColors;
        Session.Touch();
        UpdatePdfAppearanceControls();
        Continuous?.RenderAgain();
        await RenderLivePdfAsync();
        host.ShowStatus( State.PdfView.NightColors ? PdfEvidenceText.PDFNightColorsDisplayOnlyOriginalPDFUnchanged : PdfEvidenceText.PDFOriginalColorsRestoredOriginalPDFUnchanged );
    }

    private void UpdatePdfAppearanceControls()
    {
        foreach ( var item in ( host.Commands.GetValueOrDefault( "pdf-night-colors" ) ?? [] ).OfType<MenuItem>() )
        {
            item.IsChecked = State.PdfView.NightColors;
        }

        var appearance = State.PdfView.NightColors ? PdfEvidenceText.PdfNightColorsHelp : PdfEvidenceText.PdfOriginalColors;
        if ( ZoomLabel is not null )
        {
            var zoom = State.PdfView.FitPage ? PdfEvidenceText.FitPage : State.PdfView.FitWidth ? ControlsText.FitWidth : $"{State.PdfView.Zoom:P0}";
            ZoomLabel.Text = State.PdfView.NightColors ? ControlsText.Format( ControlsText.CombinedPositions, zoom, PdfEvidenceText.PdfNightColors ) : zoom;
            Explain( ZoomLabel, appearance );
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
