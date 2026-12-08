using Avalonia.Automation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly PdfAlignmentPanel _pdfAlignment;

    private sealed record PdfMarkerChoice( PageMarker? Marker, string Label )
    {
        public override string ToString() => Label;
    }

    private string? _pdfCalibrationKey;
    private PageCalibration? _pdfSelectedAnchor;
    private Book? _pdfMarkerBook;
    private readonly SuppressionScope _updatingPdfMarkers = new();

    private void AttachPdfAlignmentActions()
    {
        var tabs = _document.Tools;
        tabs.SelectionChanged += ( _, e ) =>
        {
            if ( ReferenceEquals( e.Source, tabs ) && ToolPaneSelected( "pdf-alignment" ) )
            {
                EnsurePdfAlignmentSpace();
            }
        };
        AutomationProperties.SetName( _pdfAlignment.Page, UiText.PhysicalPDFPageForCalibration );
        AutomationProperties.SetName( _pdfAlignment.Offset, UiText.FallbackOffsetForNumericEPUBLabels );
        _pdfAlignment.Markers.SelectionChanged += ( _, _ ) =>
        {
            if ( _updatingPdfMarkers.Suppressed )
                return;
            var key = ( _pdfAlignment.Markers.SelectedItem as PdfMarkerChoice )?.Marker?.Key;
            _pdfAlignment.Markers.AfterDropDownCloses( () => Events.Start( async () =>
            {
                _pdfCalibrationKey = key;
                _pdfSelectedAnchor = null;
                RefreshPdfAnchorChoices();
                await FollowLivePdfAsync( false );
            } ) );
        };
        _pdfAlignment.Anchors.SelectionChanged += ( _, _ ) => Events.Start( async () =>
        {
            if ( _updatingPdfMarkers.Suppressed || _pdfAlignment.Anchors.SelectedItem is not PdfAnchorChoice choice )
                return;
            _pdfSelectedAnchor = choice.Anchor;
            _pdfCalibrationKey = choice.Anchor.MarkerKey;
            RefreshPdfAnchorChoices();
            await FollowLivePdfAsync( false );
        } );
    }

    private void EnsurePdfAlignmentSpace() => EnsureBottomToolSpace( WorkspaceDockingState.PdfAlignmentPane, "Panel.PdfAlignmentMinimumHeight" );

    private void RefreshPdfAnchorChoices()
    {
        using ( _updatingPdfMarkers.Enter() )
        {
            if ( !ReferenceEquals( _pdfMarkerBook, Session.Project.Before ) )
            {
                _pdfMarkerBook = Session.Project.Before;
                _pdfCalibrationKey = null;
                _pdfSelectedAnchor = null;
            }
            if ( _pdfSelectedAnchor is not null && !Session.Project.PageMapping.Anchors.Contains( _pdfSelectedAnchor ) )
            {
                _pdfSelectedAnchor = null;
            }

            var markers = _pdfAlignment.Markers;
            List<PdfMarkerChoice> choices =
            [
                new( null, UiText.PdfAnchorFollowSelection ),
                .. _liveBaselinePages.Select( p => new PdfMarkerChoice( p, UiText.Format( UiText.PdfMarkerLabel, p.Label, p.Key ) ) )
            ];
            if ( _pdfCalibrationKey is not null && choices.All( c => c.Marker?.Key != _pdfCalibrationKey ) )
            {
                choices.Add( new( null, UiText.Format( UiText.PdfMarkerMissing, _pdfCalibrationKey ) ) );
            }

            markers.ItemsSource = choices;
            markers.SelectedItem = choices.FirstOrDefault( c => c.Marker?.Key == _pdfCalibrationKey ) ?? choices[ ^ 1 ];
            markers.IsEnabled = _liveBaselinePages.Count > 0 && _scan.PageCount > 0;
            var anchors = _pdfAlignment.Anchors;
            var rows = Session.Project.PageMapping.Anchors.Select( a =>
            {
                var matches = _liveBaselinePages.Where( p => p.Key == a.MarkerKey ).ToArray();
                var issue = matches.Length == 0 ? UiText.PdfAnchorMarkerMissing : matches.Length > 1 ? UiText.PdfAnchorMarkerAmbiguous : a.PdfPage < 1 || a.PdfPage > _scan.PageCount ? UiText.PdfAnchorPageOutOfRange : "";
                return new PdfAnchorChoice( a, UiText.Format( UiText.PdfAnchorLabel, matches is [ var marker ] ? marker.Label : "?", a.PdfPage, a.MarkerKey, issue ) );
            } ).ToArray();
            anchors.ItemsSource = rows;
            anchors.SelectedItem = rows.FirstOrDefault( r => r.Anchor == _pdfSelectedAnchor );
            AutomationProperties.SetHelpText( anchors, rows.Length == 0 ? UiText.NoExplicitAnchorsNumericLabelsUseTheFallbackOffset : UiText.Format( UiText.ExplicitAnchorsSelectARowToAdjustOrRemove, rows.Length ) );
            foreach ( var id in new[] { "set-anchor", "remove-anchor", "reset-anchors" } )
            {
                foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
                {
                    var reason = PdfAnchorUnavailable( id );
                    control.IsEnabled = reason is null;
                    ToolTip.SetTip( control, reason ?? id switch
                    {
                        "set-anchor" => UiText.PdfAnchorSetHelp,
                        "remove-anchor" => UiText.PdfAnchorRemoveHelp,
                        _ => UiText.PdfAnchorResetHelp
                    } );
                }
            }
        }
    }

    private string? PdfAnchorUnavailable( string id )
    {
        if ( FileWriteInProgress )
            return UiText.WaitForTheCurrentFileWriteToFinish;
        if ( Session.Project.PdfContent.IsDefault )
            return UiText.OpenAnOriginalPDFFirst;
        switch ( id )
        {
            case "reset-anchors":
                return Session.Project.PageMapping.Anchors.Count == 0 ? UiText.NoExplicitAnchorsToReset : null;
            case "remove-anchor" when _pdfSelectedAnchor is not null:
                return null;
        }
        var marker = SelectedLiveSourceMarker();
        if ( marker is null )
            return UiText.SelectAnUnambiguousOriginalPageMarkerFirst;
        return id == "remove-anchor" && Session.Project.PageMapping.Anchors.All( a => a.MarkerKey != marker.Key ) ? UiText.ThisMarkerHasNoExplicitAnchor : null;
    }

    private string MappingDescription( PageMarker marker, PageMappingResolution mapping )
    {
        var text = UiText.Format( UiText.PdfMarkerLabel, marker.Label, marker.Key ) + "\n";
        text += mapping.PdfPage is { } page ? UiText.Format( UiText.PdfMappingPhysicalPage, page ) + ( page > _scan.PageCount ? UiText.PdfMappingOutOfRange : "" ) : UiText.PdfMappingNeedsCalibration;
        text += "\n" + mapping.Basis switch
        {
            PageMappingBasis.Offset => UiText.Format( UiText.PdfMappingOffset, Session.Project.PageMapping.Offset ),
            PageMappingBasis.ExplicitAnchor => UiText.PdfMappingExplicit,
            PageMappingBasis.NumericFromAnchor => UiText.PdfMappingNumeric,
            PageMappingBasis.OrdinalFromAnchor => UiText.PdfMappingOrdinal,
            _ => UiText.PdfMappingUnresolved
        };
        if ( mapping is { Anchor: { } anchor, AnchorMarker: { } source } )
        {
            text += "\n" + UiText.Format( UiText.PdfMappingBasedOnAnchor, source.Label, source.Key, anchor.PdfPage );
        }

        if ( mapping.Problem is not null )
        {
            text += "\n" + mapping.Problem;
        }

        return text;
    }
}
