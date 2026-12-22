using Avalonia.Automation;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>Calibrates the scan against the original's printed markers and follows a resolved page in locked mode.</summary>
public sealed partial class PdfPagePresenter
{
    /// <summary>The calibration controls of the window's PDF alignment tool.</summary>
    public PdfAlignmentPanel Alignment => field ??= new( names,
        host.Command( "set-anchor", PdfEvidenceText.SetUpdateAnchor, "page-anchor" ),
        host.Command( "remove-anchor", PdfEvidenceText.RemoveAnchor ),
        host.Command( "reset-anchors", PdfEvidenceText.ResetAnchors ),
        host.Command( "verify-pdf", PdfEvidenceText.VerifySelectedChange, "reviewed" ) );

    private sealed record PdfMarkerChoice( PageMarker? Marker, string Label )
    {
        public override string ToString() => Label;
    }

    private string? _pdfCalibrationKey;

    private PageCalibration? SelectedAnchor { get; set; }

    private Book? _pdfMarkerBook;
    private readonly SuppressionScope _updatingPdfMarkers = new();

    private void AttachPdfAlignmentActions()
    {
        AutomationProperties.SetName( Alignment.Page, PdfEvidenceText.PhysicalPDFPageForCalibration );
        AutomationProperties.SetName( Alignment.Offset, PdfEvidenceText.FallbackOffsetForNumericEPUBLabels );
        Alignment.Markers.SelectionChanged += ( _, _ ) =>
        {
            if ( _updatingPdfMarkers.Suppressed )
                return;
            var key = ( Alignment.Markers.SelectedItem as PdfMarkerChoice )?.Marker?.Key;
            Alignment.Markers.AfterDropDownCloses( () => host.Events.Start( async () =>
            {
                _pdfCalibrationKey = key;
                SelectedAnchor = null;
                RefreshPdfAnchorChoices();
                await FollowLivePdfAsync( false );
            } ) );
        };
        Alignment.Anchors.SelectionChanged += ( _, _ ) => host.Events.Start( async () =>
        {
            if ( _updatingPdfMarkers.Suppressed || Alignment.Anchors.SelectedItem is not PdfAnchorChoice choice )
                return;
            SelectedAnchor = choice.Anchor;
            _pdfCalibrationKey = choice.Anchor.MarkerKey;
            RefreshPdfAnchorChoices();
            await FollowLivePdfAsync( false );
        } );
    }

    /// <summary>Follows the reader's input in the alignment tool once the window handles commands.</summary>
    public void Attach()
    {
        AttachPdfAlignmentActions();
        Alignment.Page.ValueChanged += ( _, _ ) => host.Events.Start( async () =>
        {
            if ( !_settingPdfAlignment.Suppressed )
            {
                await SetLivePdfPageAsync( ( int ) ( Alignment.Page.Value ?? 1 ), synchronize: false );
            }
        } );
        Alignment.Offset.ValueChanged += ( _, _ ) => host.Events.Start( async () =>
        {
            if ( _settingPdfAlignment.Suppressed )
                return;
            var offset = ( int ) ( Alignment.Offset.Value ?? 0 );
            if ( offset == Session.Project.PageMapping.Offset )
                return;
            host.CancelSynchronization();
            Session.SetPdfPageOffset( offset );
            host.MarkUnsaved();
            await FollowLivePdfAsync();
        } );
        Alignment.Follow.IsCheckedChanged += ( _, _ ) =>
        {
            if ( _settingPdfAlignment.Suppressed )
                return;
            State.FollowPdf = Alignment.Follow.IsChecked == true;
            if ( !State.FollowPdf )
            {
                host.SelectSyncGroup( SyncPanes.Books );
            }
            else
            {
                host.SelectSyncGroup( State.EffectiveSyncGroup | SyncPanes.Pdf );
            }
        };
    }

    private void RefreshPdfAnchorChoices()
    {
        using ( _updatingPdfMarkers.Enter() )
        {
            if ( !ReferenceEquals( _pdfMarkerBook, Session.Project.Before ) )
            {
                _pdfMarkerBook = Session.Project.Before;
                _pdfCalibrationKey = null;
                SelectedAnchor = null;
            }
            if ( SelectedAnchor is not null && !Session.Project.PageMapping.Anchors.Contains( SelectedAnchor ) )
            {
                SelectedAnchor = null;
            }

            var markers = Alignment.Markers;
            List<PdfMarkerChoice> choices =
            [
                new( null, PdfEvidenceText.PdfAnchorFollowSelection ),
                .. host.BaselinePages.Select( p => new PdfMarkerChoice( p, ControlsText.Format( PdfEvidenceText.PdfMarkerLabel, p.Label, p.Key ) ) )
            ];
            if ( _pdfCalibrationKey is not null && choices.All( c => c.Marker?.Key != _pdfCalibrationKey ) )
            {
                choices.Add( new( null, ControlsText.Format( PdfEvidenceText.PdfMarkerMissing, _pdfCalibrationKey ) ) );
            }

            markers.ItemsSource = choices;
            markers.SelectedItem = choices.FirstOrDefault( c => c.Marker?.Key == _pdfCalibrationKey ) ?? choices[ ^ 1 ];
            markers.IsEnabled = host.BaselinePages.Count > 0 && Scan.PageCount > 0;
            var anchors = Alignment.Anchors;
            var rows = Session.Project.PageMapping.Anchors.Select( a =>
            {
                var matches = host.BaselinePages.Where( p => p.Key == a.MarkerKey ).ToArray();
                var issue = matches.Length == 0 ? PdfEvidenceText.PdfAnchorMarkerMissing : matches.Length > 1 ? PdfEvidenceText.PdfAnchorMarkerAmbiguous : a.PdfPage < 1 || a.PdfPage > Scan.PageCount ? PdfEvidenceText.PdfAnchorPageOutOfRange : "";
                return new PdfAnchorChoice( a, ControlsText.Format( PdfEvidenceText.PdfAnchorLabel, matches is [ var marker ] ? marker.Label : "?", a.PdfPage, a.MarkerKey, issue ) );
            } ).ToArray();
            anchors.ItemsSource = rows;
            anchors.SelectedItem = rows.FirstOrDefault( r => r.Anchor == SelectedAnchor );
            AutomationProperties.SetHelpText( anchors, rows.Length == 0 ? PdfEvidenceText.NoExplicitAnchorsNumericLabelsUseTheFallbackOffset : ControlsText.Format( PdfEvidenceText.ExplicitAnchorsSelectARowToAdjustOrRemove, rows.Length ) );
            host.UpdateCommandAvailability( [ "set-anchor", "remove-anchor", "reset-anchors" ],
                id => id switch
                {
                    "set-anchor" => PdfEvidenceText.PdfAnchorSetHelp,
                    "remove-anchor" => PdfEvidenceText.PdfAnchorRemoveHelp,
                    _ => PdfEvidenceText.PdfAnchorResetHelp
                } );
        }
    }

    private string MappingDescription( PageMarker marker, PageMappingResolution mapping )
    {
        var text = ControlsText.Format( PdfEvidenceText.PdfMarkerLabel, marker.Label, marker.Key ) + "\n";
        text += mapping.PdfPage is { } page ? ControlsText.Format( PdfEvidenceText.PdfMappingPhysicalPage, page ) + ( page > Scan.PageCount ? PdfEvidenceText.PdfMappingOutOfRange : "" ) : PdfEvidenceText.PdfMappingNeedsCalibration;
        text += "\n" + mapping.Basis switch
        {
            PageMappingBasis.Offset => ControlsText.Format( PdfEvidenceText.PdfMappingOffset, Session.Project.PageMapping.Offset ),
            PageMappingBasis.ExplicitAnchor => PdfEvidenceText.PdfMappingExplicit,
            PageMappingBasis.NumericFromAnchor => PdfEvidenceText.PdfMappingNumeric,
            PageMappingBasis.OrdinalFromAnchor => PdfEvidenceText.PdfMappingOrdinal,
            _ => PdfEvidenceText.PdfMappingUnresolved
        };
        if ( mapping is { Anchor: { } anchor, AnchorMarker: { } source } )
        {
            text += "\n" + ControlsText.Format( PdfEvidenceText.PdfMappingBasedOnAnchor, source.Label, source.Key, anchor.PdfPage );
        }

        if ( mapping.Problem is not null )
        {
            text += "\n" + mapping.Problem;
        }

        return text;
    }

    private readonly SuppressionScope _settingPdfAlignment = new();

    private PageMarker? SelectedLiveSourceMarker()
    {
        if ( _pdfCalibrationKey is { } chosen )
        {
            var matches = host.BaselinePages.Where( p => p.Key == chosen ).ToArray();
            return matches.Length == 1 ? matches[ 0 ] : null;
        }
        if ( State is { ActiveSide: BookSide.Original, ActivePath: { } path } )
        {
            var location = State.ViewFor( BookSide.Original, path ).Position;
            if ( location?.ElementId is { } id )
            {
                var markers = host.BaselinePages.Where( p => p.Document == path && p.Key == path + "#" + id ).ToArray();
                if ( markers.Length == 1 )
                    return markers[ 0 ];
            }
            if ( location is not null )
            {
                var buffer = Session.Open( BookSide.Original, path );
                var offset = host.SourceOffset( buffer, location );
                var sourcePage = SourceOutline.Read( buffer.ValidPreview ).LastOrDefault( p => p.Kind == SourceLandmarkKind.PrintedPage && p.Offset <= offset );
                if ( sourcePage is null )
                    return null;
                var matches = host.BaselinePages.Where( p => p.Key == path + "#" + sourcePage.Id ).ToArray();
                return matches.Length == 1 ? matches[ 0 ] : null;
            }
        }
        var projected = host.Change is null ? null : host.Comparison?.Before.PageAt( host.Change.BeforeStart );
        return projected is null ? null : host.BaselinePages.FirstOrDefault( p => p.Key == projected.Key );
    }

    public void UpdateLivePdfControls()
    {
        UpdatePdfContinuousControls();
        using ( _settingPdfAlignment.Enter() )
        {
            var page = Alignment.Page;
            page.Maximum = Math.Max( 1, Scan.PageCount );
            page.Value = Session.Project.PdfPage;
            page.IsEnabled = Scan.PageCount > 0;
            var offset = Alignment.Offset;
            offset.Value = Session.Project.PageMapping.Offset;
            offset.IsEnabled = Scan.PageCount > 0;
            var follow = Alignment.Follow;
            follow.IsChecked = State.FollowPdf;
            follow.IsEnabled = Scan.PageCount > 0;
        }
        RefreshPdfAnchorChoices();
        UpdatePdfVerificationControls();
        UpdatePdfAppearanceControls();
    }

    public async Task FollowLivePdfAsync( bool allowNavigation = true )
    {
        if ( _retired )
            return;
        RefreshPdfAnchorChoices();
        var label = Alignment.Mapping;
        var marker = SelectedLiveSourceMarker();
        if ( Session.Project.PdfContent.IsDefault )
        {
            label.Text = PdfEvidenceText.NoPDFLoaded2;
            return;
        }
        if ( marker is null )
        {
            label.Text = _pdfCalibrationKey is null ? PdfEvidenceText.NoSourcePageMarkerAtThisLocationChangeChoose : ControlsText.Format( PdfEvidenceText.MissingOrAmbiguousOriginalMarker, _pdfCalibrationKey );
            return;
        }
        var mapping = Session.Project.PageMapping.Describe( marker, host.BaselinePages );
        var resolved = mapping.PdfPage;
        label.Text = MappingDescription( marker, mapping );
        Describe( label, label.Text );
        host.QueuePositionStatus();
        if ( !resolved.HasValue || resolved > Scan.PageCount || !allowNavigation || _pdfCalibrationKey is not null || !State.FollowPdf || !State.SyncScrolling || State.EffectiveSyncMode != SynchronizationMode.Locked || !State.EffectiveSyncGroup.HasFlag( SyncPanes.Pdf ) || !State.EffectiveSyncGroup.HasFlag( host.ActiveSyncPane ) || State.PdfFocused || Session.Project.PdfPage == resolved )
            return;
        Session.ShowPdfPage( resolved.Value );
        try
        {
            await RenderLivePdfAsync();
        }
        catch ( Exception ex )
        {
            ReportFailure( ex, PdfEvidenceText.PDFRenderingFailedMessage );
        }
    }
}
