using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Layout;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private NumericUpDown _pdfAlignmentPageControl = null!;
    private NumericUpDown _pdfOffsetControl = null!;
    private CheckBox _pdfFollowControl = null!;
    private ComboBox _pdfMarkersControl = null!;
    private ListBox _pdfAnchorsControl = null!;
    private TextBlock _pdfMappingControl = null!;

    private sealed record PdfMarkerChoice( PageMarker? Marker, string Label )
    {
        public override string ToString() => Label;
    }

    private sealed record PdfAnchorChoice( PageCalibration Anchor, string Label )
    {
        public override string ToString() => Label;
    }

    private string? _pdfCalibrationKey;
    private PageCalibration? _pdfSelectedAnchor;
    private Book? _pdfMarkerBook;
    private bool _updatingPdfMarkers;

    private Control BuildPdfAlignmentPanel()
    {
        var panel = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            ColumnDefinitions = new( "3*,2*" ),
            ColumnSpacing = 14,
            RowSpacing = 8,
            Margin = new Thickness( 8 )
        };
        var actions = Wrap( Text( UiText.PhysicalPDFPage ),
            _pdfAlignmentPageControl = Named( "StudioPdfAlignmentPage", new NumericUpDown
            {
                Minimum = 1,
                Maximum = 1,
                Value = 1,
                Width = 62,
                ShowButtonSpinner = false
            } ),
            Text( UiText.FallbackOffset ),
            _pdfOffsetControl = Named( "StudioPdfOffset", new NumericUpDown
            {
                Minimum = - 10000,
                Maximum = 10000,
                Value = 0,
                Width = 70,
                ShowButtonSpinner = false
            } ),
            Cmd( "set-anchor", UiText.SetUpdateAnchor, "page-anchor" ),
            Cmd( "remove-anchor", UiText.RemoveAnchor ),
            Cmd( "reset-anchors", UiText.ResetAnchors ) );
        Grid.SetColumnSpan( actions, 2 );
        panel.Children.Add( actions );
        var sources = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            RowSpacing = 4
        };
        var markers = _pdfMarkersControl = Named( "StudioPdfMarkers", new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 28
        } );
        AutomationProperties.SetName( markers, UiText.OriginalEPUBMarkerForPDFCalibration );
        ToolTip.SetTip( markers, UiText.ChooseAPrintedEPUBMarkerWithoutMovingAnyDocument );
        sources.Children.Add( markers );
        var anchors = _pdfAnchorsControl = Named( "StudioPdfAnchors",
            new ListBox
            {
                MinHeight = 35,
                ItemTemplate = new FuncDataTemplate<PdfAnchorChoice>( ( item, _ ) => new TextBlock
                {
                    Text = item?.Label,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 11,
                    Margin = new Thickness( 4, 2 )
                } )
            } );
        AutomationProperties.SetName( anchors, UiText.ExistingPDFCalibrationAnchors );
        ToolTip.SetTip( anchors, UiText.SelectAnExistingAnchorToAdjustOrRemoveIt );
        Place( sources, anchors, 1 );
        Place( panel, sources, 1 );
        var details = new StackPanel
        {
            Spacing = 5,
            Children =
            {
                ( _pdfMappingControl = Named( "StudioPdfMapping", new TextBlock
                {
                    Text = UiText.NoSourcePageSelected,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12
                } ) ),
                Wrap( _pdfFollowControl = Named( "StudioPdfFollow", new CheckBox
                {
                    Content = UiText.IncludePDFInSyncGroup,
                    IsChecked = true
                } ), Cmd( "verify-pdf", UiText.VerifySelectedChange, "reviewed" ) )
            }
        };
        Place( panel, new ScrollViewer
        {
            Content = details,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        }, 1, 1 );
        return panel;
    }

    private void AttachPdfAlignmentActions()
    {
        var tabs = _toolTabsControl;
        tabs.SelectionChanged += ( _, e ) =>
        {
            if ( ReferenceEquals( e.Source, tabs ) && ToolPaneSelected( "pdf-alignment" ) )
            {
                EnsurePdfAlignmentSpace();
            }
        };
        AutomationProperties.SetName( _pdfAlignmentPageControl, UiText.PhysicalPDFPageForCalibration );
        AutomationProperties.SetName( _pdfOffsetControl, UiText.FallbackOffsetForNumericEPUBLabels );
        _pdfMarkersControl.SelectionChanged += async ( _, _ ) =>
        {
            if ( _updatingPdfMarkers )
                return;
            _pdfCalibrationKey = ( _pdfMarkersControl.SelectedItem as PdfMarkerChoice )?.Marker?.Key;
            _pdfSelectedAnchor = null;
            RefreshPdfAnchorChoices();
            await FollowLivePdfAsync( false );
        };
        _pdfAnchorsControl.SelectionChanged += async ( _, _ ) =>
        {
            if ( _updatingPdfMarkers || _pdfAnchorsControl.SelectedItem is not PdfAnchorChoice choice )
                return;
            _pdfSelectedAnchor = choice.Anchor;
            _pdfCalibrationKey = choice.Anchor.MarkerKey;
            RefreshPdfAnchorChoices();
            await FollowLivePdfAsync( false );
        };
    }

    private void EnsurePdfAlignmentSpace()
    {
        if ( ToolDock is not null && ( ToolDock.IsFloating( "pdf-alignment" ) || ToolDock.RegionFor( "pdf-alignment" ) != DockRegion.Bottom ) )
            return;
        if ( DocumentHost.Content is Grid document && document.RowDefinitions[ 4 ].Height.Value < 240 )
        {
            document.RowDefinitions[ 4 ].Height = new GridLength( 240 );
        }
    }

    private void RefreshPdfAnchorChoices()
    {
        _updatingPdfMarkers = true;
        try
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

            var markers = _pdfMarkersControl;
            var choices = new List<PdfMarkerChoice> { new( null, "From current original location / selected change" ) };
            choices.AddRange( _liveBaselinePages.Select( p => new PdfMarkerChoice( p, $"EPUB p. {p.Label} · {p.Key}" ) ) );
            if ( _pdfCalibrationKey is not null && choices.All( c => c.Marker?.Key != _pdfCalibrationKey ) )
            {
                choices.Add( new( null, "Missing marker · " + _pdfCalibrationKey ) );
            }

            markers.ItemsSource = choices;
            markers.SelectedItem = choices.FirstOrDefault( c => c.Marker?.Key == _pdfCalibrationKey ) ?? choices[ ^ 1 ];
            markers.IsEnabled = _liveBaselinePages.Count > 0 && _livePdfCount > 0;
            var anchors = _pdfAnchorsControl;
            var rows = Session.Project.PageMapping.Anchors.Select( a =>
            {
                var matches = _liveBaselinePages.Where( p => p.Key == a.MarkerKey ).ToArray();
                var issue = matches.Length == 0 ? " · missing marker" : matches.Length > 1 ? " · ambiguous marker" : a.PdfPage < 1 || a.PdfPage > _livePdfCount ? " · outside PDF" : "";
                return new PdfAnchorChoice( a, $"EPUB p. {( matches.Length == 1 ? matches[ 0 ].Label : "?" )} → PDF {a.PdfPage} · {a.MarkerKey}{issue}" );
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
                    ToolTip.SetTip( control, reason ?? ( id == "set-anchor" ? "Link the selected EPUB marker to the current physical PDF page." : id == "remove-anchor" ? "Remove this explicit calibration; fallback mapping may apply." : "Remove all explicit calibrations; retain the numeric fallback offset." ) );
                }
            }
        }
        finally
        {
            _updatingPdfMarkers = false;
        }
    }

    private string? PdfAnchorUnavailable( string id )
    {
        if ( FileWriteInProgress )
            return UiText.WaitForTheCurrentFileWriteToFinish;
        if ( Session.Project.PdfContent.IsDefault )
            return UiText.OpenAnOriginalPDFFirst;
        if ( id == "reset-anchors" )
            return Session.Project.PageMapping.Anchors.Count == 0 ? UiText.NoExplicitAnchorsToReset : null;
        if ( id == "remove-anchor" && _pdfSelectedAnchor is not null )
            return null;
        var marker = SelectedLiveSourceMarker();
        if ( marker is null )
            return UiText.SelectAnUnambiguousOriginalPageMarkerFirst;
        return id == "remove-anchor" && !Session.Project.PageMapping.Anchors.Any( a => a.MarkerKey == marker.Key ) ? UiText.ThisMarkerHasNoExplicitAnchor : null;
    }

    private string MappingDescription( PageMarker marker, PageMappingResolution mapping )
    {
        var text = $"EPUB p. {marker.Label} · {marker.Key}\n";
        text += mapping.PdfPage is { } page ? $"→ Physical PDF page {page}" + ( page > _livePdfCount ? " · outside the loaded PDF" : "" ) : "→ calibration required";
        text += "\n" + ( mapping.Basis switch
        {
            PageMappingBasis.Offset => $"Numeric EPUB label + fallback offset {Session.Project.PageMapping.Offset:+0;-0;0}.",
            PageMappingBasis.ExplicitAnchor => "Direct calibrated anchor.",
            PageMappingBasis.NumericFromAnchor => "Numeric label difference from calibrated anchor.",
            PageMappingBasis.OrdinalFromAnchor => "Marker-order continuation from calibrated anchor; printed labels are nonnumeric.",
            _ => "No unambiguous effective mapping."
        } );
        if ( mapping.Anchor is { } anchor && mapping.AnchorMarker is { } source )
        {
            text += $"\nBased on EPUB p. {source.Label} · {source.Key} → PDF {anchor.PdfPage}.";
        }

        if ( mapping.Problem is not null )
        {
            text += "\n" + mapping.Problem;
        }

        return text;
    }
}
