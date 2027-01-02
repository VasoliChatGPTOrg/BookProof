using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Vipl.BookProof.Review;

/// <summary>The correction tab and its editors have one construction-time owner.</summary>
public sealed class CorrectionPanel
{
    private readonly TextBlock _caption;
    private readonly TextBox _before;
    private TextChange? _change;

    public TextBlock ProofingStatus { get; }
    public TextBox After { get; }
    public TabItem Tab { get; }

    public CorrectionPanel( INameScope names, bool visible, Control actions )
    {
        _caption = RegisterControl( names, "StudioCorrectionCaption", Text( ReviewText.NoSelectedChange2, StudioClasses.Muted ) );
        _before = RegisterControl( names, "StudioBeforeChange", new TextBox
        {
            IsReadOnly = true
        } );
        After = RegisterControl( names, "StudioAfterChange", new TextBox() );
        var correction = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Correction.Rows" ),
            ColumnDefinitions = StudioLayout.Columns( "Correction.Columns" ),
            Classes = { StudioClasses.Correction }
        };
        Grid.SetColumnSpan( _caption, 3 );
        correction.Children.Add( _caption );
        Place( correction, Labeled( ControlsText.Original, _before ), 1 );
        Place( correction, Labeled( ControlsText.Revision, After ), 1, 1 );
        ProofingStatus = RegisterControl( names, "StudioLiveProofingStatus", Text( "", StudioClasses.Muted ) );
        ProofingStatus.IsVisible = false;
        var tools = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { ProofingStatus, actions }
        };
        Place( correction, tools, 1, 2 );
        correction.SizeChanged += ( _, size ) => Arrange( correction, tools, size.NewSize.Width );
        Tab = RegisterControl( names,
            "StudioCorrectionTab",
            new TabItem
            {
                Header = ReviewText.Correction,
                Tag = WorkspaceDockingState.CorrectionPane,
                Content = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = correction
                },
                IsVisible = visible
            } );
    }

    /// <summary>In a narrow pane the actions stand under the two texts, which they would otherwise leave no width (#471).</summary>
    private static void Arrange( Grid correction, Control tools, double width )
    {
        var stacked = width < StudioLayout.Number( "Correction.StackedBelow", correction );
        Grid.SetRow( tools, stacked ? 2 : 1 );
        Grid.SetColumn( tools, stacked ? 0 : 2 );
        Grid.SetColumnSpan( tools, stacked ? 3 : 1 );
    }

    /// <summary>Shows the fixed correction of a preview, which has no comparison behind it.</summary>
    public void ShowSample( string before, string after )
    {
        _caption.Text = ReviewText.Change1Of24OCRCorrection;
        _before.Text = before;
        After.Text = after;
    }

    /// <summary>
    /// States on every Accept, Restore and Apply control which way text moves: Accept keeps the revision and copies
    /// nothing, Restore copies the Original into the revision, and Apply writes the correction into the revision. No
    /// merge command ever writes to the Original.
    /// </summary>
    public static void DescribeMergeDirections( IReadOnlyDictionary<string, List<Control>> commands )
    {
        foreach ( var ( id, direction ) in new[]
        {
            ( "accept", ReviewText.AcceptKeepsTheRevision ),
            ( "restore", ReviewText.RestoreCopiesTheOriginalIntoTheRevision ),
            ( "apply-next", ReviewText.ApplyWritesTheCorrectionIntoTheRevision )
        } )
        {
            foreach ( var control in commands.GetValueOrDefault( id ) ?? [] )
            {
                var label = AutomationProperties.GetName( control );
                AutomationProperties.SetName( control, ControlsText.Format( ReviewText.MergeCommandWithDirection, label, direction ) );
                AutomationProperties.SetHelpText( control, direction );
                ToolTip.SetTip( control, direction );
            }
        }
    }

    /// <summary>Drops a correction that was begun, for a book that is no longer open.</summary>
    public void Forget() => _change = null;

    /// <summary>
    /// Refreshes the correction and the accessible label on every copy of the review action. A correction that was begun stays while the same
    /// difference is shown again (#739).
    /// </summary>
    public void ShowChange( TextChange? change, int count, ReviewProject project, IReadOnlyDictionary<string, List<Control>> commands, Action<string>? announce )
    {
        var reviewed = change is not null && project.Reviewed.Contains( change.Fingerprint );
        var begun = change is not null && change.Fingerprint == _change?.Fingerprint && After.Text != _change.AfterText;
        _change = change;
        _before.Text = change?.BeforeText ?? "";
        if ( !begun )
        {
            After.Text = change?.AfterText ?? "";
        }
        _caption.Text = change is null ? ReviewText.NoSelectedChange2 : ControlsText.Format( ReviewText.ChangeOf,
            change.Number,
            count,
            ChangeTypeText.Caption( change.Category ),
            ReviewStateLabel( reviewed ),
            ChangeTypeText.Scope( project.Options.Scope ) );
        if ( change is not null )
        {
            announce?.Invoke( _caption.Text );
        }
        foreach ( var button in ( commands.GetValueOrDefault( ChangeQueueCommands.Reviewed ) ?? [] ).OfType<Button>() )
        {
            var label = reviewed ? ReviewText.MarkPending : ReviewText.MarkReviewed;
            button.Content = Row( Glyph( "reviewed" ), Text( label ) );
            Describe( button, label );
        }
    }

    public static void ShowPosition( ListBox list, TextBlock position, IReadOnlyDictionary<string, List<Control>> commands, Func<string, string?> shortcut )
    {
        position.Text = ControlsText.Format( ReviewText.ChangeIndexTotal, list.SelectedIndex + 1, list.ItemCount );
        foreach ( var id in new[] { "previous", "next" } )
        {
            foreach ( var control in commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = list.ItemCount > 0;
                ToolTip.SetTip( control, ControlsText.Format( id == "previous" ? ReviewText.PreviousVisibleChange : ReviewText.NextVisibleChange, shortcut( id ) ) );
            }
        }
    }

    private static string ReviewStateLabel( bool reviewed ) => reviewed ? ReviewText.Reviewed : ReviewText.Pending;
}
