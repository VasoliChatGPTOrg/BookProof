using Avalonia.Automation;

namespace BookProof.App.Shell.Panels;

/// <summary>Owns the global status controls and their responsive document-context layout.</summary>
internal sealed class StatusPanel
{
    internal Grid Root { get; }
    private Grid Messages { get; }
    private Grid Document { get; }
    internal Button ValidationStatus { get; }
    internal MenuItem ResetZoom { get; }
    internal Slider ZoomSlider { get; }
    internal Slider ZoomSlider { get; }
    internal TextBlock GlobalStatus { get; }
    internal TextBlock DocumentStatus { get; }
    internal TextBlock SourcePositionStatus { get; }
    internal TextBlock PositionStatus { get; }
    internal TextBlock ValidationText { get; }
    internal TextBlock ZoomLabel { get; }

    internal StatusPanel( INameScope names, bool preview, Control announcer, Control views, Control work )
    {
        Root = new Grid
        {
            ColumnDefinitions = new( "*,2*,Auto" ),
            RowDefinitions = new( "Auto,Auto" ),
            Classes = { "studio-status" }
        };
        GlobalStatus = RegisterControl( names, "StudioStatus", ChromeText( preview ? UiText.StaticPreviewStatus : UiText.LocalProcessing, "muted" ) );
        ValidationText = RegisterControl( names, "StudioValidationStatusText", Text( UiText.ValidationPending, "muted" ) );
        ValidationText.TextTrimming = TextTrimming.CharacterEllipsis;
        ValidationStatus = RegisterControl( names, "StudioValidationStatus", new Button
        {
            Content = ValidationText,
            Classes = { "studio-status-action" }
        } );
        var messages = Messages = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            Classes = { "studio-status-messages" }
        };
        messages.Children.Add( ValidationStatus );
        Place( messages, GlobalStatus, 0, 1 );
        Place( messages, announcer, 0, 1 );
        Root.Children.Add( messages );
        DocumentStatus = RegisterControl( names, "StudioDocumentStatus", Text( preview ? UiText.Format( UiText.TwoPartDetail, BookSide.Revision, "Predgovor.xhtml" ) : "", "muted" ) );
        DocumentStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        SourcePositionStatus = RegisterControl( names, "StudioSourcePosition", Text( "", "muted" ) );
        SourcePositionStatus.IsVisible = false;
        SourcePositionStatus.Classes.Add( "studio-source-position" );
        Place( Root, Document = BuildDocument( views ), 0, 1 );
        ZoomLabel = RegisterControl( names, "StudioZoomLabel", Text( "100%" ) );
        ZoomSlider = RegisterControl( names, "StudioZoom", new Slider
        {
            Minimum = DocumentViewState.MinimumZoom * DocumentViewState.PercentScale,
            Maximum = DocumentViewState.MaximumZoom * DocumentViewState.PercentScale,
            Value = DocumentViewState.PercentScale,
            Classes = { "studio-status-zoom" }
        } );
        AutomationProperties.SetName( ZoomSlider, UiText.ActiveSourceZoom );
        ResetZoom = new MenuItem
        {
            Header = UiText.ResetZoom
        };
        ZoomSlider.ContextMenu = new ContextMenu
        {
            Items = { ResetZoom }
        };
        PositionStatus = RegisterControl( names, "StudioPositionStatus", Text( "", "muted" ) );
        PositionStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        var localProcessing = RegisterControl( names, "StudioLocalProcessing", Text( UiText.LocalProcessing, "muted" ) );
        AutomationProperties.SetName( localProcessing, UiText.BookContentIsProcessedLocally );
        ToolTip.SetTip( localProcessing, UiText.ReadingEditingComparisonValidationAndPDFRenderingProcessBook );
        Place( Root,
            Row( work, localProcessing, Text( "│", "muted" ), PositionStatus, Text( "│", "muted" ), ZoomLabel, ZoomSlider ),
            0,
            2 );
    }

    /// <summary>Gives document context its own row when the full status no longer fits on one row.</summary>
    internal void Arrange( double width )
    {
        var oneRow = width >= StudioLayout.Number( "Status.SingleRowWidth" );
        Grid.SetRow( Document, oneRow ? 0 : 1 );
        Grid.SetColumn( Document, oneRow ? 1 : 0 );
        Grid.SetColumnSpan( Document, oneRow ? 1 : 3 );
        Grid.SetColumnSpan( Messages, oneRow ? 1 : 2 );
    }

    private Grid BuildDocument( Control views )
    {
        var document = new Grid
        {
            ColumnDefinitions = new( "*,Auto,Auto" ),
            Classes = { "studio-status-document" }
        };
        document.Children.Add( DocumentStatus );
        Place( document, SourcePositionStatus, 0, 1 );
        Place( document, views, 0, 2 );
        return document;
    }
}
