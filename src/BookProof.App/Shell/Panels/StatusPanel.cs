using Avalonia.Automation;
using Vipl.BookProof.Findings.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>Owns the global status controls and their responsive document-context layout.</summary>
internal sealed class StatusPanel
{
    internal Grid Root { get; }
    private Grid Messages { get; }
    private Grid Document { get; }
    private StackPanel Work { get; }
    private StackPanel Zoom { get; }
    internal Button ValidationStatus { get; }
    internal TextBlock SaveState { get; }
    internal Button Drafts { get; }
    internal Button Issues { get; }

    private readonly List<( StatusContribution Entry, TextBlock Label, Border Divider )> _fields = [];

    internal MenuItem ResetZoom { get; }
    internal Slider ZoomSlider { get; }
    internal TextBlock GlobalStatus { get; }
    internal TextBlock DocumentStatus { get; }
    internal TextBlock SourcePositionStatus { get; }
    internal TextBlock PositionStatus { get; }
    internal TextBlock ValidationText { get; }
    internal TextBlock ZoomLabel { get; }

    internal StatusPanel( INameScope names, StatusContributions contributions, bool preview, Control announcer, Control views, Control work )
    {
        Root = new Grid
        {
            ColumnDefinitions = new( "3*,2*,Auto" ),
            RowDefinitions = new( "Auto,Auto,Auto,Auto" ),
            Classes = { StudioClasses.Status }
        };
        GlobalStatus = RegisterControl( names, "StudioStatus", ChromeText( preview ? UiText.StaticPreviewStatus : UiText.LocalProcessing, StudioClasses.Muted ) );
        ValidationText = RegisterControl( names, "StudioValidationStatusText", Text( FindingsText.ValidationPending, StudioClasses.Muted ) );
        ValidationText.TextTrimming = TextTrimming.CharacterEllipsis;
        ValidationStatus = RegisterControl( names, "StudioValidationStatus", new Button
        {
            Content = ValidationText,
            Classes = { StudioClasses.StatusAction }
        } );
        SaveState = RegisterControl( names, "StudioStatusSaveState", Text( "", StudioClasses.StatusSave ) );
        Drafts = RegisterControl( names, "StudioStatusDrafts", Segment( StudioClasses.StatusDrafts ) );
        Issues = RegisterControl( names, "StudioStatusIssues", Segment( StudioClasses.StatusIssues ) );
        ShowDrafts( 0 );
        ShowIssues( 0 );
        // Save state, drafts, issues and validation are separate segments; the transient message takes the rest.
        var messages = Messages = new Grid
        {
            ColumnDefinitions = new( "Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,*" ),
            Classes = { StudioClasses.StatusMessages }
        };
        Control[] segments = [ SaveState, Drafts, Issues, ValidationStatus ];
        for ( var index = 0; index < segments.Length; index ++ )
        {
            Place( messages, segments[ index ], 0, index * 2 );
            Place( messages, Separator(), 0, index * 2 + 1 );
        }

        var transient = new Grid
        {
            Classes = { StudioClasses.StatusMessages }
        };
        foreach ( var control in CreateFields( StatusPosition.BeforeMessage ) )
        {
            Place( transient, control, 0, transient.ColumnDefinitions.Count );
            transient.ColumnDefinitions.Add( new( GridLength.Auto ) );
        }
        var messageColumn = transient.ColumnDefinitions.Count;
        transient.ColumnDefinitions.Add( new( GridLength.Star ) );
        Place( transient, GlobalStatus, 0, messageColumn );
        Place( transient, announcer, 0, messageColumn );
        Place( messages, transient, 0, segments.Length * 2 );
        Root.Children.Add( messages );
        DocumentStatus = RegisterControl( names, "StudioDocumentStatus", Text( preview ? UiText.Format( ControlsText.TwoPartDetail, BookSide.Revision, "Predgovor.xhtml" ) : "", StudioClasses.Muted ) );
        DocumentStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        SourcePositionStatus = RegisterControl( names, "StudioSourcePosition", Text( "", StudioClasses.Muted ) );
        SourcePositionStatus.IsVisible = false;
        SourcePositionStatus.Classes.Add( StudioClasses.SourcePosition );
        Place( Root, Document = BuildDocument( views ), 0, 1 );
        ZoomLabel = RegisterControl( names, "StudioZoomLabel", Text( "100%" ) );
        ZoomSlider = RegisterControl( names,
            "StudioZoom",
            new Slider
            {
                Minimum = DocumentViewState.MinimumZoom * DocumentViewState.PercentScale,
                Maximum = DocumentViewState.MaximumZoom * DocumentViewState.PercentScale,
                Value = DocumentViewState.PercentScale,
                Classes = { StudioClasses.StatusZoom }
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
        PositionStatus = RegisterControl( names, "StudioPositionStatus", Text( "", StudioClasses.Muted ) );
        PositionStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        var localProcessing = RegisterControl( names, "StudioLocalProcessing", Text( UiText.LocalProcessing, StudioClasses.Muted ) );
        AutomationProperties.SetName( localProcessing, UiText.BookContentIsProcessedLocally );
        ToolTip.SetTip( localProcessing, UiText.ReadingEditingComparisonValidationAndPDFRenderingProcessBook );
        Place( Root,
            Work = Row( [ work,
                localProcessing,
                Separator(),
                .. CreateFields( StatusPosition.BeforePosition ),
                PositionStatus,
                Separator(),
                Zoom = Row( ZoomStep( "zoom-out", UiText.ZoomOut, - 1 ), ZoomSlider, ZoomStep( "zoom-in", UiText.ZoomIn, 1 ), ZoomLabel ) ] ),
            0,
            2 );
        return;

        IEnumerable<Control> CreateFields( StatusPosition position )
        {
            foreach ( var entry in contributions.Entries.Where( entry => entry.Position == position ) )
            {
                var label = RegisterControl( names, entry.Id, Text( "", entry.StyleClass ) );
                var divider = Separator();
                label.IsVisible = divider.IsVisible = false;
                _fields.Add( ( entry, label, divider ) );
                yield return label;
                yield return divider;
            }
        }
    }

    internal void ShowDrafts( int count ) => ( ( TextBlock ) Drafts.Content! ).Text = UiText.Format( UiText.StatusDraftCount, count );

    /// <summary>Each provider owns its visibility. Empty text also hides its adjacent separator.</summary>
    internal void ShowContext( StatusContext context )
    {
        foreach ( var ( entry, label, divider ) in _fields )
        {
            var value = entry.Read( context );
            label.Text = value ?? "";
            label.IsVisible = divider.IsVisible = value is { Length: > 0 };
        }
    }

    internal void ShowIssues( int count ) => ( ( TextBlock ) Issues.Content! ).Text = UiText.Format( UiText.StatusIssueCount, count );

    private static Button Segment( string styleClass ) => new()
    {
        Content = Text( "", styleClass ),
        Classes = { StudioClasses.StatusAction }
    };

    private static Border Separator() => new()
    {
        Classes = { StudioClasses.StatusSeparator }
    };

    /// <summary>A button beside the zoom slider that moves it by one of the slider's own steps.</summary>
    private Button ZoomStep( string icon, string title, int direction )
    {
        var button = new Button
        {
            Content = Glyph( icon ),
            Classes = { StudioClasses.Command, StudioClasses.IconCommand, StudioClasses.StatusZoomStep }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => ZoomSlider.Value = Math.Clamp( ZoomSlider.Value + direction * ZoomSlider.LargeChange, ZoomSlider.Minimum, ZoomSlider.Maximum );
        return button;
    }

    /// <summary>
    /// Gives document context its own row when the full status no longer fits on one row. Below the stacked width the
    /// messages, the document context, the work state and the zoom each take a full row, so that no segment overlaps
    /// another (#573).
    /// </summary>
    internal void Arrange( double width )
    {
        var oneRow = width >= StudioLayout.Number( "Status.SingleRowWidth", Root );
        var stacked = width < StudioLayout.Number( "Status.StackedBelow", Root );
        Grid.SetRow( Document, oneRow ? 0 : 1 );
        Grid.SetColumn( Document, oneRow ? 1 : 0 );
        Grid.SetColumnSpan( Document, oneRow ? 1 : 3 );
        Grid.SetColumnSpan( Messages, stacked ? 3 : oneRow ? 1 : 2 );
        Grid.SetRow( Work, stacked ? 2 : 0 );
        Grid.SetColumn( Work, stacked ? 0 : 2 );
        Grid.SetColumnSpan( Work, stacked ? 3 : 1 );
        if ( stacked == Zoom.Parent is Grid )
            return;
        ( ( Panel ) Zoom.Parent! ).Children.Remove( Zoom );
        if ( stacked )
        {
            Place( Root, Zoom, 3 );
            Grid.SetColumnSpan( Zoom, 3 );
        }
        else
        {
            Work.Children.Add( Zoom );
        }
    }

    private Grid BuildDocument( Control views )
    {
        var document = new Grid
        {
            ColumnDefinitions = new( "*,Auto,Auto" ),
            Classes = { StudioClasses.StatusDocument }
        };
        document.Children.Add( DocumentStatus );
        Place( document, SourcePositionStatus, 0, 1 );
        Place( document, views, 0, 2 );
        return document;
    }
}
