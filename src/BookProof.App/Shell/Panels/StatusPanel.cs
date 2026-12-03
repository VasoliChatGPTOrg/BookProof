using Avalonia.Automation;

namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>Owns the global status controls and their responsive document-context layout.</summary>
internal sealed class StatusPanel
{
    internal Grid Root { get; }
    private Grid Messages { get; }
    private Grid Document { get; }
    internal Button ValidationStatus { get; }
    internal TextBlock SaveState { get; }
    internal Button Drafts { get; }
    internal Button Issues { get; }
    internal TextBlock Reviewed { get; }
    internal TextBlock Language { get; }

    private readonly Border _reviewedSeparator = Separator();
    private readonly Border _languageSeparator = Separator();

    internal MenuItem ResetZoom { get; }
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
            ColumnDefinitions = new( "3*,2*,Auto" ),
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
        SaveState = RegisterControl( names, "StudioStatusSaveState", Text( "", "status-save" ) );
        Drafts = RegisterControl( names, "StudioStatusDrafts", Segment( "status-drafts" ) );
        Issues = RegisterControl( names, "StudioStatusIssues", Segment( "status-issues" ) );
        ShowDrafts( 0 );
        ShowIssues( 0 );
        // Save state, drafts, issues and validation are separate segments; the transient message takes the rest.
        var messages = Messages = new Grid
        {
            ColumnDefinitions = new( "Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,*" ),
            Classes = { "studio-status-messages" }
        };
        Reviewed = RegisterControl( names, "StudioStatusReviewed", Text( "", "status-reviewed" ) );
        Language = RegisterControl( names, "StudioStatusLanguage", Text( "", "status-language" ) );
        ShowReviewed( null );
        ShowLanguage( null );
        Control[] segments = [ SaveState, Drafts, Issues, ValidationStatus ];
        for ( var index = 0; index < segments.Length; index ++ )
        {
            Place( messages, segments[ index ], 0, index * 2 );
            Place( messages, Separator(), 0, index * 2 + 1 );
        }

        // The review progress follows validation while a comparison is open.
        var transient = new Grid
        {
            ColumnDefinitions = new( "Auto,Auto,*" ),
            Classes = { "studio-status-messages" },
            Children =
            {
                Reviewed, At( _reviewedSeparator, 0, 1 ), At( GlobalStatus, 0, 2 ), At( announcer, 0, 2 )
            }
        };
        Place( messages, transient, 0, segments.Length * 2 );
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
            Row( work,
                localProcessing,
                Separator(),
                Language,
                _languageSeparator,
                PositionStatus,
                Separator(),
                ZoomStep( "zoom-out", UiText.ZoomOut, - 1 ),
                ZoomSlider,
                ZoomStep( "zoom-in", UiText.ZoomIn, 1 ),
                ZoomLabel ),
            0,
            2 );
    }

    internal void ShowDrafts( int count ) => ( ( TextBlock ) Drafts.Content! ).Text = UiText.Format( UiText.StatusDraftCount, count );

    /// <summary>Reviewed changes of the open comparison, or nothing while no comparison is open.</summary>
    internal void ShowReviewed( ( int Reviewed, int Total )? progress )
    {
        Reviewed.Text = progress is { } counts ? UiText.Format( UiText.StatusReviewedOfTotal, counts.Reviewed, counts.Total ) : "";
        Reviewed.IsVisible = _reviewedSeparator.IsVisible = progress is not null;
    }

    /// <summary>The language of the text at the caret, or nothing where the book declares none.</summary>
    internal void ShowLanguage( string? language )
    {
        Language.Text = language ?? "";
        Language.IsVisible = _languageSeparator.IsVisible = language is { Length: > 0 };
    }

    internal void ShowIssues( int count ) => ( ( TextBlock ) Issues.Content! ).Text = UiText.Format( UiText.StatusIssueCount, count );

    private static Button Segment( string kind ) => new()
    {
        Content = Text( "", kind ),
        Classes = { "studio-status-action" }
    };

    private static Border Separator() => new()
    {
        Classes = { "studio-status-separator" }
    };

    /// <summary>A button beside the zoom slider that moves it by one of the slider's own steps.</summary>
    private Button ZoomStep( string icon, string title, int direction )
    {
        var button = new Button
        {
            Content = Glyph( icon ),
            Classes = { "studio-command", "studio-icon-command", "studio-status-zoom-step" }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => ZoomSlider.Value = Math.Clamp( ZoomSlider.Value + direction * ZoomSlider.LargeChange, ZoomSlider.Minimum, ZoomSlider.Maximum );
        return button;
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
