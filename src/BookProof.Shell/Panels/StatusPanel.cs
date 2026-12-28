using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Status;

namespace Vipl.BookProof.Shell.Panels;

/// <summary>Owns the global status controls and their responsive document-context layout.</summary>
public sealed class StatusPanel
{
    private readonly SuppressionScope _updatingZoom = new();

    public Grid Root { get; }

    /// <summary>A failure can name a long path. More lines than this would take the room of the document on a phone.</summary>
    private const int FailureLines = 4;

    private readonly StatusLayout _layout;

    public Button ValidationStatus { get; }
    public TextBlock SaveState { get; }
    public Button Drafts { get; }
    public Button Issues { get; }

    private readonly List<( StatusContribution Entry, TextBlock Label, Border Divider )> _fields = [];

    public MenuItem ResetZoom { get; }
    public Slider ZoomSlider { get; }
    public TextBlock GlobalStatus { get; }
    public TextBlock DocumentStatus { get; }
    public TextBlock SourcePositionStatus { get; }
    public TextBlock PositionStatus { get; }
    public TextBlock ValidationText { get; }
    public TextBlock ZoomLabel { get; }

    public StatusPanel( INameScope names, StatusContributions contributions, string validationPending, Control announcer, Control views, WorkProgress work )
    {
        Root = new Grid
        {
            Classes = { StudioClasses.Status }
        };
        GlobalStatus = RegisterControl( names, "StudioStatus", ChromeText( ShellText.LocalProcessing, StudioClasses.Muted ) );
        ValidationText = RegisterControl( names, "StudioValidationStatusText", Text( validationPending, StudioClasses.Muted ) );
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
        // Save state, drafts, issues and validation are separate segments, which take a second line on a small phone (#573).
        var segments = new WrapPanel
        {
            Classes = { StudioClasses.StatusMessages },
            Children =
            {
                SaveState, Separator(), Drafts, Separator(), Issues, Separator(), ValidationStatus
            }
        };
        var fields = new Grid
        {
            Classes = { StudioClasses.StatusMessages }
        };
        foreach ( var field in CreateFields( StatusPosition.BeforeMessage ).Prepend( Separator() ) )
        {
            Place( fields, field, 0, fields.ColumnDefinitions.Count );
            fields.ColumnDefinitions.Add( new( GridLength.Auto ) );
        }
        var message = new Grid
        {
            Children = { GlobalStatus, announcer }
        };
        DocumentStatus = RegisterControl( names, "StudioDocumentStatus", Text( "", StudioClasses.Muted ) );
        DocumentStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        SourcePositionStatus = RegisterControl( names, "StudioSourcePosition", Text( "", StudioClasses.Muted ) );
        SourcePositionStatus.IsVisible = false;
        SourcePositionStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        SourcePositionStatus.Classes.Add( StudioClasses.SourcePosition );
        ZoomLabel = RegisterControl( names, "StudioZoomLabel", Text( "100%" ) );
        ZoomSlider = RegisterControl( names,
            "StudioZoom",
            new Slider
            {
                Minimum = DocumentViewState.MinimumZoom * DocumentViewState.PercentScale,
                Maximum = DocumentViewState.MaximumZoom * DocumentViewState.PercentScale,
                Value = DocumentViewState.PercentScale,
                // #709. Fluent puts fixed rows above and below the thumb. Share the available height instead,
                // leaving the minimum target to the status theme and other sliders to their own templates.
                Resources =
                {
                    [ "SliderPreContentMargin" ] = GridLength.Star,
                    [ "SliderPostContentMargin" ] = GridLength.Star,
                    [ "SliderHorizontalHeight" ] = 0d
                },
                Classes = { StudioClasses.StatusZoom }
            } );
        AutomationProperties.SetName( ZoomSlider, ShellText.ActiveSourceZoom );
        ResetZoom = new MenuItem
        {
            Header = ShellText.ResetZoom
        };
        ZoomSlider.ContextMenu = new ContextMenu
        {
            Items = { ResetZoom }
        };
        PositionStatus = RegisterControl( names, "StudioPositionStatus", Text( "", StudioClasses.Muted ) );
        PositionStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        var localProcessing = RegisterControl( names, "StudioLocalProcessing", Text( ShellText.LocalProcessing, StudioClasses.Muted ) );
        AutomationProperties.SetName( localProcessing, ShellText.BookContentIsProcessedLocally );
        ToolTip.SetTip( localProcessing, ShellText.ReadingEditingComparisonValidationAndPDFRenderingProcessBook );
        localProcessing.TextTrimming = TextTrimming.CharacterEllipsis;
        var closing = Separator();
        DockPanel.SetDock( closing, Dock.Right );
        // The position is last, so it takes the rest of the line and trims there.
        var reading = new DockPanel
        {
            Classes = { StudioClasses.StatusMessages }
        };
        reading.Children.AddRange( [ Separator(), closing, .. CreateFields( StatusPosition.BeforePosition ), PositionStatus ] );
        _layout = new( new( segments,
            fields,
            message,
            BuildDocument( views ),
            WorkIndicator.Create( names, work, text => GlobalStatus.Text = text ),
            localProcessing,
            reading,
            Row( ZoomStep( "zoom-out", ShellText.ZoomOut, - 1 ), ZoomSlider, ZoomStep( "zoom-in", ShellText.ZoomIn, 1 ), ZoomLabel ) ) );
        Root.Children.Add( _layout );
        GlobalStatus.PropertyChanged += ( _, change ) =>
        {
            if ( change.Property == TextBlock.TextProperty )
            {
                MarkFailure( false );
            }
        };
        return;

        IEnumerable<Control> CreateFields( StatusPosition position )
        {
            foreach ( var entry in contributions.Entries.Where( entry => entry.Position == position ) )
            {
                var label = RegisterControl( names, entry.Id, Text( "", entry.StyleClass ) );
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                var divider = Separator();
                label.IsVisible = divider.IsVisible = false;
                _fields.Add( ( entry, label, divider ) );
                yield return label;
                yield return divider;
            }
        }
    }

    /// <summary>
    /// Shows why an operation failed. The reason is often long and the bar is its only place, so it goes before the other texts and is never cut to one
    /// line (#61, #63). The next message ends this.
    /// </summary>
    public void ShowFailure( string message )
    {
        GlobalStatus.Text = message;
        MarkFailure( true );
    }

    private void MarkFailure( bool failed )
    {
        GlobalStatus.Classes.Set( StudioClasses.StatusFailure, failed );
        // A chrome text states its single line itself, which no style can change.
        ( GlobalStatus.TextWrapping, GlobalStatus.MaxLines ) = failed ? ( TextWrapping.Wrap, FailureLines ) : ( TextWrapping.NoWrap, 1 );
        _layout.MessageFirst = failed;
    }

    public void ShowDrafts( int count ) => ( ( TextBlock ) Drafts.Content! ).Text = ControlsText.Format( ShellText.StatusDraftCount, count );

    /// <summary>Each provider owns its visibility. Empty text also hides its adjacent separator.</summary>
    public void ShowContext( StatusContext context )
    {
        foreach ( var ( entry, label, divider ) in _fields )
        {
            var value = entry.Read( context );
            label.Text = value ?? "";
            label.IsVisible = divider.IsVisible = value is { Length: > 0 };
        }
    }

    public void ShowIssues( int count ) => ( ( TextBlock ) Issues.Content! ).Text = ControlsText.Format( ShellText.StatusIssueCount, count );

    private static Button Segment( string styleClass ) => new()
    {
        Content = Text( "", styleClass ),
        Classes = { StudioClasses.StatusAction }
    };

    private static Border Separator() => new()
    {
        Classes = { StudioClasses.StatusSeparator }
    };

    /// <summary>Only a user gesture requests a new zoom. Projecting another pane's current value is silent.</summary>
    public void OnZoomChanged( Action changed ) => ZoomSlider.PropertyChanged += ( _, change ) =>
    {
        if ( change.Property == RangeBase.ValueProperty && !_updatingZoom.Suppressed )
        {
            changed();
        }
    };

    public void ShowZoom( double zoom, double maximum, string source, bool enabled )
    {
        using ( _updatingZoom.Enter() )
        {
            ZoomSlider.IsEnabled = enabled;
            ZoomSlider.Maximum = Math.Max( maximum * DocumentViewState.PercentScale, Math.Ceiling( zoom * DocumentViewState.PercentScale ) );
            ZoomSlider.Value = zoom * DocumentViewState.PercentScale;
            ZoomLabel.Text = Math.Round( zoom * DocumentViewState.PercentScale ).ToString( CultureInfo.InvariantCulture ) + "%";
            var label = ControlsText.Format( ShellText.ZoomDescription, source, ZoomLabel.Text );
            Describe( ZoomSlider, label );
            AutomationProperties.SetName( ZoomLabel, label );
        }
    }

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

    /// <summary>Chooses the rows of the bar for the width of the window (#573).</summary>
    public void Arrange( double width ) => _layout.WindowWidth = width;

    private Grid BuildDocument( Control views )
    {
        var document = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Classes = { StudioClasses.StatusDocument }
        };
        // The document gives way before the position in its source, and both before the choice of the synchronization.
        DockPanel.SetDock( SourcePositionStatus, Dock.Right );
        var location = new DockPanel
        {
            Classes = { StudioClasses.StatusDocument },
            Children = { SourcePositionStatus, DocumentStatus }
        };
        document.Children.Add( location );
        Place( document, views, 0, 1 );
        return document;
    }
}
