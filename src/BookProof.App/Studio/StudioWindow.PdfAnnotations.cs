using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia;
using BookProof.Core;
using System.Text.Json;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private string? _livePdfIdentity;
    private int _livePdfRenderedPage;
    internal Func<PdfReferenceRegion, Task<PdfReferenceRegion?>>? PdfRegionDialogOverride;
    private string? PdfRegionUnavailable( )=>! State.ThreeWay || State.Mode != WorkMode.Compare || Session.Project.PdfBytes == null ? "Show the original PDF in three-way Compare first.":
        _livePdfRendering || _livePdfRenderError != null || _livePdfBitmap == null || _livePdfRenderedPage != Session.Project.PdfPage || _livePdfIdentity == null ? "Wait for the selected PDF page to render successfully.":null;
    private void UpdatePdfReferenceRegion( )
    {
        UpdatePdfInspector( );
        if ( _livePdfImage is not PdfReferenceImage image )
            return;
        image.Region = Session.Project.PdfRegions.LastOrDefault( r=>r.IsValid( _livePdfCount ) && r.Page == Session.Project.PdfPage && string.Equals( r.SourceHash, _livePdfIdentity, StringComparison.OrdinalIgnoreCase ) );
        var help = $"Read-only PDF page {Session.Project.PdfPage}. " + ( image.Region == null ? "No coordinate-backed reference region.":"Manual reference rectangle. This does not mark any change verified." );
        help += State.PdfView.NightColors ? " Night colors (display only; turn off to inspect original scan colors).":" Original scan colors.";
        Describe( image, help, help );
    }
    private async Task EditPdfRegionAsync( bool clear )
    {
        if ( PdfRegionUnavailable( ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        ActivatePdfSource( );
        var hash = _livePdfIdentity !;
        var page = Session.Project.PdfPage;
        if ( clear )
        {
            if ( Session.Project.PdfRegions.RemoveAll( r=>r.Page == page && r.SourceHash == hash ) > 0 )
            {
                Session.Touch( );
            }

            UpdatePdfReferenceRegion( );
            return;
        }
        var current = Session.Project.PdfRegions.LastOrDefault( r=>r.Page == page && r.SourceHash == hash && r.IsValid( _livePdfCount ) ) ?? new( hash, page, .1, .1, .2, .2 );
        var candidate = PdfRegionDialogOverride != null ? await PdfRegionDialogOverride( current ):await new PdfRegionDialog( current, _livePdfCount ).ShowDialog<PdfReferenceRegion?>( this );
        if ( candidate == null || _closed )
            return;
        if ( _livePdfIdentity != hash || Session.Project.PdfPage != page || candidate.SourceHash != hash || candidate.Page != page || ! candidate.IsValid( _livePdfCount ) )
        {
            GlobalStatus.Text = "The PDF changed or the rectangle is invalid. Select the reference region again.";
            return;
        }
        Session.Project.PdfRegions.RemoveAll( r=>r.Page == page && r.SourceHash == hash );
        Session.Project.PdfRegions.Add( candidate );
        Session.Touch( );
        UpdatePdfReferenceRegion( );
        GlobalStatus.Text = "Manual PDF reference rectangle set · no review verification recorded";
    }

    private PdfVerification? VerificationContext( int page )
    {
        var change = _liveChange;
        var comparison = _liveComparison;
        if ( change == null || comparison == null || _livePdfIdentity == null || page < 1 || page > _livePdfCount || ! _analysis.IsComparisonCurrent( Session.Project ) )
            return null;
        var marker = comparison.Before.PageAt( change.BeforeStart );
        var mapping = marker == null ? null:Session.Project.PageMapping.Describe( marker, _liveBaselinePages );
        if ( mapping?.PdfPage is { } resolved && resolved != page )
            return null;
        var signature = JsonSerializer.Serialize( new
        {
            marker?.Key,
            marker?.Label,
            marker?.Order,
            mapping?.Basis,
            Anchor = mapping?.Anchor,
            Session.Project.PageMapping.Offset
        },
ValidationProfile.JsonOptions );
        var region = Session.Project.PdfRegions.LastOrDefault( r=>r.IsValid( _livePdfCount ) && r.SourceHash == _livePdfIdentity && r.Page == page );
        return new( change.Fingerprint,
_livePdfIdentity,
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
    internal PdfVerification? CurrentPdfVerification( )
    {
        if ( _liveChange == null )
            return null;
        return Session.Project.PdfVerifications.LastOrDefault( v=>v.Fingerprint == _liveChange.Fingerprint && VerificationContext( v.Page ) is { } context && v.Matches( context ) );
    }
    private bool HasStalePdfVerification( )
    {
        if ( _liveChange == null || _liveComparison == null || CurrentPdfVerification( ) != null )
            return false;
        var path = _liveComparison.Before.BlockAt( _liveChange.BeforeStart )?.Document;
        return Session.Project.PdfVerifications.Any( v=>v.Fingerprint == _liveChange.Fingerprint || v.Scope == _liveComparison.Options.Scope && v.BeforeStart == _liveChange.BeforeStart && v.BeforeLength == _liveChange.BeforeLength && v.BeforePath == path );
    }
    private string? PdfVerificationUnavailable( )
    {
        if ( _liveChange == null )
            return "Select a committed change first.";
        if ( CurrentPdfVerification( ) != null )
            return null;
        if ( PdfRegionUnavailable( ) is { } unavailable )
            return unavailable;
        if ( Session.Buffers.Any( b=>b.Side == BookSide.Revision && b.Modified ) )
            return "Apply or discard revision drafts before recording PDF verification.";
        return VerificationContext( Session.Project.PdfPage ) == null ? "Show the selected change's resolved physical PDF page, or calibrate its page anchor first.":null;
    }
    private void UpdatePdfVerificationControls( )
    {
        var proof = CurrentPdfVerification( );
        var label = proof == null ? "Verify selected change against PDF":"Clear PDF verification";
        foreach ( var control in Commands.GetValueOrDefault( "verify-pdf" ) ?? [ ] )
        {
            var reason = PdfVerificationUnavailable( );
            control.IsEnabled = reason == null;
            if ( control is Button button )
            {
                button.Content = Row( Glyph( "reviewed" ), Text( label ) );
            }

            AutomationProperties.SetName( control, label );
            ToolTip.SetTip( control, reason ?? ( proof == null ? "Explicitly record your manual comparison of this committed change with the visible scan page. This does not accept the revision.":$"Remove the manual verification against PDF page {proof.Page}." ) );
        }
    }
    private void TogglePdfVerification( )
    {
        if ( PdfVerificationUnavailable( ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        if ( CurrentPdfVerification( ) is { } existing )
        {
            Session.Project.PdfVerifications.RemoveAll( v=>v.Fingerprint == existing.Fingerprint );
            Session.Touch( );
            GlobalStatus.Text = "PDF verification cleared";
            return;
        }
        var context = VerificationContext( Session.Project.PdfPage ) !;
        Session.Project.PdfVerifications.RemoveAll( v=>v.Fingerprint == context.Fingerprint || v.Scope == context.Scope && v.BeforeStart == context.BeforeStart && v.BeforeLength == context.BeforeLength && v.BeforePath == context.BeforePath );
        Session.Project.PdfVerifications.Add( context );
        Session.Touch( );
        GlobalStatus.Text = $"Manual PDF verification recorded for change {_liveChange !.Number} · physical PDF page {context.Page}";
    }

    private Expander? _pdfInspector;
    private PdfReferenceImage? _pdfInspectorImage;
    private Viewbox? _pdfInspectorPreview;
    private TextBlock? _pdfInspectorStatus;
    private Button? _pdfInspectorPrevious, _pdfInspectorNext, _pdfInspectorRetry;
    private Control BuildPdfInspector( )
    {
        _pdfInspectorImage = Named( "StudioInspectorPdfImage", new PdfReferenceImage
        {
            Stretch = Stretch.Uniform,
            IsVisible = false
        } );
        _pdfInspectorImage.Bind( PdfReferenceImage.RegionBrushProperty, this.GetResourceObservable( "Studio.Accent" ) );
        _pdfInspectorStatus = Named( "StudioInspectorPdfStatus", new TextBlock
        {
            Text = "No PDF loaded.",
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 4,
            Classes =
            {
                "studio-muted"
            }
        } );
        _pdfInspectorPrevious = Named( "StudioInspectorPdfPrevious", PdfIconButton( "pdf-previous", "Previous PDF page", "previous" ) );
        _pdfInspectorNext = Named( "StudioInspectorPdfNext", PdfIconButton( "pdf-next", "Next PDF page", "next" ) );
        _pdfInspectorRetry = Named( "StudioInspectorPdfRetry", Cmd( "pdf-retry", "Retry page", "redo" ) );
        _pdfInspectorRetry.IsVisible = false;
        _pdfInspectorPreview = new Viewbox
        {
            Height = 230,
            Stretch = Stretch.Uniform,
            Child = _pdfInspectorImage,
            IsVisible = false
        };
        var controls = new WrapPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Children =
            {
                _pdfInspectorPrevious,
                _pdfInspectorNext,
                Cmd( "open-pdf", "Open PDF", "pdf-source" ),
                Cmd( "three-way", "3-way", "three-way" )
            }
        };
        foreach ( var control in controls.Children )
        {
            control.Margin = new Thickness( 2 );
        }

        var content = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness( 0, 8 ),
            Children =
            {
                _pdfInspectorStatus,
                _pdfInspectorPreview,
                controls,
                _pdfInspectorRetry
            }
        };
        _pdfInspector = Named( "StudioInspectorPdf", new Expander
        {
            Header = "PDF source",
            IsExpanded = false,
            Content = content
        } );
        AutomationProperties.SetName( _pdfInspector, "PDF source preview" );
        AutomationProperties.SetHelpText( _pdfInspector, "Optional read-only preview of the current physical PDF page. Expand for a compact reference or use 3-way for the full source column." );
        _pdfInspector.PropertyChanged += ( _, e )=>
        {
            if ( e.Property == Expander.IsExpandedProperty )
            {
                UpdatePdfInspector( );
            }
        };
        // Construction precedes the live EditingSession; initial controls deliberately remain empty.
        _pdfInspectorPrevious.IsEnabled = _pdfInspectorNext.IsEnabled = false;
        return _pdfInspector;
    }
    private void UpdatePdfInspector( )
    {
        if ( _pdfInspector == null || _pdfInspectorImage == null || _pdfInspectorStatus == null )
            return;
        var loaded = ! _pdfRetired && Session?.Project.PdfBytes != null && _livePdfCount > 0;
        var ready = loaded && ! _livePdfRendering && _livePdfRenderError == null && _livePdfBitmap != null && _livePdfRenderedPage == Session !.Project.PdfPage;
        // Both views borrow one owned display bitmap. Collapse releases the binding, not the cache.
        var visible = ready && _pdfInspector.IsExpanded;
        _pdfInspectorImage.Source = visible ? _livePdfBitmap:null;
        _pdfInspectorImage.IsVisible = visible;
        _pdfInspectorPreview !.IsVisible = visible;
        if ( visible )
        {
            _pdfInspectorImage.Width = _livePdfBitmap !.Size.Width;
            _pdfInspectorImage.Height = _livePdfBitmap.Size.Height;
        }
        _pdfInspectorImage.Region = visible ? Session !.Project.PdfRegions.LastOrDefault( r=>r.IsValid( _livePdfCount ) && r.Page == Session.Project.PdfPage && string.Equals( r.SourceHash, _livePdfIdentity, StringComparison.OrdinalIgnoreCase ) ):null;
        var appearance = State.PdfView.NightColors ? "Night colors (display only)":"Original scan colors";
        var status = ! loaded ? "No PDF loaded. Open the source scan for a read-only reference.":
            _livePdfRendering ? $"Rendering PDF page {Session !.Project.PdfPage}…":_livePdfRenderError ?? $"{Session !.Project.PdfName} · PDF page {Session.Project.PdfPage} of {_livePdfCount} · {appearance}";
        _pdfInspectorStatus.Text = status;
        Describe( _pdfInspectorStatus, status );
        var help = loaded ? $"Read-only PDF preview · physical page {Session !.Project.PdfPage} of {_livePdfCount}. {appearance}. " + ( _pdfInspectorImage.Region == null ? "No reference rectangle.":"Manual reference rectangle; no review verification recorded." ):"No PDF preview available.";
        Describe( _pdfInspectorImage, help, help );
        _pdfInspectorPrevious !.IsEnabled = loaded && Session !.Project.PdfPage > 1;
        _pdfInspectorNext !.IsEnabled = loaded && Session !.Project.PdfPage < _livePdfCount;
        _pdfInspectorRetry !.IsVisible = loaded && _livePdfRenderError != null;
    }

    private readonly SemaphoreSlim _pdfDisplayGate = new( 1, 1 );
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
        item.Click += async ( _, _ )=>await ExecuteAsync( id );
        RegisterViewCleanup( ( )=>Commands[ id ].Remove( item ) );
        return item;
    }
    private async Task TogglePdfNightColorsAsync( )
    {
        if ( Session.Project.PdfBytes == null )
        {
            GlobalStatus.Text = "Open a PDF first.";
            return;
        }
        CapturePdfReading( );
        State.PdfView.NightColors = ! State.PdfView.NightColors;
        Session.Touch( );
        UpdatePdfAppearanceControls( );
        await RenderLivePdfAsync( );
        GlobalStatus.Text = State.PdfView.NightColors ? "PDF night colors · display only · original PDF unchanged":"PDF original colors restored · original PDF unchanged";
    }
    private void UpdatePdfAppearanceControls( )
    {
        UpdatePdfInspector( );
        foreach ( var item in ( Commands.GetValueOrDefault( "pdf-night-colors" ) ?? [ ] ).OfType<MenuItem>( ) )
        {
            item.IsChecked = State.PdfView.NightColors;
        }

        var appearance = State.PdfView.NightColors ? "Night colors (display only; turn off to inspect original scan colors)":"Original scan colors";
        if ( _livePdfZoomLabel != null )
        {
            _livePdfZoomLabel.Text = ( _pdfFitPage ? "Fit page":_pdfFitWidth ? "Fit width":$"{_livePdfZoom:P0}" ) + ( State.PdfView.NightColors ? " · Night colors (display only)":"" );
            Explain( _livePdfZoomLabel, appearance );
        }
        if ( _livePdfImage != null )
        {
            UpdatePdfReferenceRegion( );
        }
    }
}
