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
            ColumnDefinitions = StudioLayout.Columns( "PdfAlignment.Columns" ),
            Classes = { "studio-pdf-alignment" }
        };
        var actions = PdfAlignmentActions();
        Grid.SetColumnSpan( actions, 2 );
        panel.Children.Add( actions );
        Place( panel, PdfAlignmentSources(), 1 );
        Place( panel, new ScrollViewer
        {
            Content = PdfAlignmentDetails(),
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        }, 1, 1 );
        return panel;
    }

    /// <summary>Physical page, fallback offset and the anchor commands.</summary>
    private WrapPanel PdfAlignmentActions() => Wrap( Text( UiText.PhysicalPDFPage ),
        _pdfAlignmentPageControl = Named( "StudioPdfAlignmentPage", new NumericUpDown
        {
            Minimum = 1,
            Maximum = 1,
            Value = 1,
            Classes = { "studio-pdf-alignment-page" },
            ShowButtonSpinner = false
        } ),
        Text( UiText.FallbackOffset ),
        _pdfOffsetControl = Named( "StudioPdfOffset", new NumericUpDown
        {
            Minimum = - PageMapping.MaximumOffset,
            Maximum = PageMapping.MaximumOffset,
            Value = 0,
            Classes = { "studio-pdf-alignment-offset" },
            ShowButtonSpinner = false
        } ),
        Cmd( "set-anchor", UiText.SetUpdateAnchor, "page-anchor" ),
        Cmd( "remove-anchor", UiText.RemoveAnchor ),
        Cmd( "reset-anchors", UiText.ResetAnchors ) );

    /// <summary>The printed EPUB marker picker above the existing calibration anchors.</summary>
    private Grid PdfAlignmentSources()
    {
        var sources = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Classes = { "studio-pdf-alignment-sources" }
        };
        var markers = _pdfMarkersControl = Named( "StudioPdfMarkers", new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Classes = { "studio-pdf-alignment-markers" }
        } );
        AutomationProperties.SetName( markers, UiText.OriginalEPUBMarkerForPDFCalibration );
        ToolTip.SetTip( markers, UiText.ChooseAPrintedEPUBMarkerWithoutMovingAnyDocument );
        sources.Children.Add( markers );
        var anchors = _pdfAnchorsControl = Named( "StudioPdfAnchors",
            new ListBox
            {
                Classes = { "studio-pdf-alignment-anchors" },
                ItemTemplate = new FuncDataTemplate<PdfAnchorChoice>( ( item, _ ) => new TextBlock
                {
                    Text = item?.Label,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-pdf-anchor-item" }
                } )
            } );
        AutomationProperties.SetName( anchors, UiText.ExistingPDFCalibrationAnchors );
        ToolTip.SetTip( anchors, UiText.SelectAnExistingAnchorToAdjustOrRemoveIt );
        Place( sources, anchors, 1 );
        return sources;
    }

    /// <summary>The effective mapping of the selected source page, PDF sync membership and change verification.</summary>
    private StackPanel PdfAlignmentDetails() => new()
    {
        Classes = { "studio-pdf-alignment-details" },
        Children =
        {
            ( _pdfMappingControl = Named( "StudioPdfMapping", new TextBlock
            {
                Text = UiText.NoSourcePageSelected,
                TextWrapping = TextWrapping.Wrap,
                Classes = { "studio-pdf-mapping" }
            } ) ),
            Wrap( _pdfFollowControl = Named( "StudioPdfFollow", new CheckBox
            {
                Content = UiText.IncludePDFInSyncGroup,
                IsChecked = true
            } ), Cmd( "verify-pdf", UiText.VerifySelectedChange, "reviewed" ) )
        }
    };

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
        _pdfMarkersControl.SelectionChanged += ( _, _ ) =>
        {
            if ( _updatingPdfMarkers )
                return;
            var key = ( _pdfMarkersControl.SelectedItem as PdfMarkerChoice )?.Marker?.Key;
            _pdfMarkersControl.AfterDropDownCloses( async () =>
            {
                _pdfCalibrationKey = key;
                _pdfSelectedAnchor = null;
                RefreshPdfAnchorChoices();
                await FollowLivePdfAsync( false );
            } );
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

    private void EnsurePdfAlignmentSpace() => EnsureBottomToolSpace( WorkspaceDockingState.PdfAlignmentPane, "Panel.PdfAlignmentMinimumHeight" );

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
            var choices = new List<PdfMarkerChoice> { new( null, UiText.PdfAnchorFollowSelection ) };
            choices.AddRange( _liveBaselinePages.Select( p => new PdfMarkerChoice( p, UiText.Format( UiText.PdfMarkerLabel, p.Label, p.Key ) ) ) );
            if ( _pdfCalibrationKey is not null && choices.All( c => c.Marker?.Key != _pdfCalibrationKey ) )
            {
                choices.Add( new( null, UiText.Format( UiText.PdfMarkerMissing, _pdfCalibrationKey ) ) );
            }

            markers.ItemsSource = choices;
            markers.SelectedItem = choices.FirstOrDefault( c => c.Marker?.Key == _pdfCalibrationKey ) ?? choices[ ^ 1 ];
            markers.IsEnabled = _liveBaselinePages.Count > 0 && _scan.PageCount > 0;
            var anchors = _pdfAnchorsControl;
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
                    ToolTip.SetTip( control, reason ?? ( id == "set-anchor" ? UiText.PdfAnchorSetHelp : id == "remove-anchor" ? UiText.PdfAnchorRemoveHelp : UiText.PdfAnchorResetHelp ) );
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
        var text = UiText.Format( UiText.PdfMarkerLabel, marker.Label, marker.Key ) + "\n";
        text += mapping.PdfPage is { } page ? UiText.Format( UiText.PdfMappingPhysicalPage, page ) + ( page > _scan.PageCount ? UiText.PdfMappingOutOfRange : "" ) : UiText.PdfMappingNeedsCalibration;
        text += "\n" + ( mapping.Basis switch
        {
            PageMappingBasis.Offset => UiText.Format( UiText.PdfMappingOffset, Session.Project.PageMapping.Offset ),
            PageMappingBasis.ExplicitAnchor => UiText.PdfMappingExplicit,
            PageMappingBasis.NumericFromAnchor => UiText.PdfMappingNumeric,
            PageMappingBasis.OrdinalFromAnchor => UiText.PdfMappingOrdinal,
            _ => UiText.PdfMappingUnresolved
        } );
        if ( mapping.Anchor is { } anchor && mapping.AnchorMarker is { } source )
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
