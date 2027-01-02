using Avalonia.Automation;
using Avalonia.Controls.Templates;

namespace Vipl.BookProof.Review;

public enum ChangeFilter
{
    All, Pending, Reviewed, Skipped, Restored
}

public sealed class ChangesPanel : ToolPanel
{
    private const double Percent = 100d;
    private readonly Func<string, Control> _glyph;
    private readonly TextBlock _count, _reviewed, _progressText;
    private readonly ProgressBar _progress;
    private readonly ChangeOverviewPanel _overview;
    private Comparison? _comparison;
    private IReadOnlySet<string> _reviewedChanges = ImmutableHashSet<string>.Empty;
    private IReadOnlySet<string> _skippedChanges = ImmutableHashSet<string>.Empty;

    public TextBox Query { get; }
    public ComboBox Filter { get; }
    public ListBox Results { get; }

    public ChangeOverview Overview => _overview.Map;

    public event Action? OverviewInvoked;

    /// <summary>Only user selections navigate. A filter choice takes effect after its popup closes.</summary>
    public void Attach( Func<bool> rendering, Action<TextChange?> select, Action navigate, Action filter )
    {
        Results.SelectionChanged += ( _, _ ) =>
        {
            if ( rendering() )
                return;
            select( Results.SelectedItem as TextChange );
            navigate();
        };
        OverviewInvoked += navigate;
        Query.TextChanged += ( _, _ ) =>
        {
            if ( !rendering() )
            {
                filter();
            }
        };
        Filter.SelectionChanged += ( _, _ ) =>
        {
            if ( !rendering() )
            {
                Filter.AfterDropDownCloses( filter );
            }
        };
    }

    /// <summary>The panel as a pane shows it: a pane that is too short for its parts scrolls to them (#573).</summary>
    public OverflowScroll Root { get; }

    public ChangesPanel( NameScope names, Func<string, Control> glyph ) : base( names )
    {
        _glyph = glyph;
        RowDefinitions = StudioLayout.Rows( "Changes.Rows" );
        Root = new()
        {
            Content = this
        };
        Children.Add( _count = Named( "StudioChangeCount", Heading( ControlsText.Changes ) ) );
        Place( this, Query = Named( "StudioChangeSearch", Field( ReviewText.SearchChanges ) ), 1 );
        Place( this,
            WrappingRow( glyph( "filter" ),
                Filter = Named( "StudioReviewFilter",
                    Choice( ReviewText.ReviewFilter,
                        new ViewChoice<ChangeFilter>( ChangeFilter.All, ReviewText.AllChangesFilter ),
                        new( ChangeFilter.Pending, ReviewText.PendingChangesFilter ),
                        new( ChangeFilter.Reviewed, ReviewText.ReviewedChangesFilter ),
                        new( ChangeFilter.Skipped, ReviewText.SkippedChangesFilter ),
                        new( ChangeFilter.Restored, ReviewText.RestoredChangesFilter ) ) ),
                _reviewed = Named( "StudioReviewedCount", Text( "", StudioClasses.Muted ) ) ),
            2 );
        Results = Named( "StudioChanges",
            new ListBox
            {
                SelectedIndex = 0,
                // Ctrl and Shift extend the selection for a selected-changes batch; a plain click or navigation selects one change.
                SelectionMode = SelectionMode.Multiple,
                ItemTemplate = new FuncDataTemplate<TextChange>( ( change, _ ) => RenderRow( change ) ),
                Classes = { StudioClasses.Changes }
            } );
        _overview = new( names,
            change =>
        {
            if ( ReferenceEquals( Results.SelectedItem, change ) )
            {
                OverviewInvoked?.Invoke();
            }
            else
            {
                Results.SelectedItem = change;
            }

            Results.ScrollIntoView( change );
        } );
        Place( this, _overview, 3 );
        Results.SelectionChanged += ( _, _ ) => UpdateOverviewSelection();
        Place( this, new ListFrame( "Changes.ListHeight", Results ), 4 );
        _progressText = Named( "StudioReviewProgressLabel", Text( "", StudioClasses.Muted ) );
        _progress = Named( "StudioReviewProgress", new ProgressBar
        {
            Classes = { StudioClasses.ReviewProgress }
        } );
        Place( this, new StackPanel
        {
            Classes = { StudioClasses.ReviewProgressPanel },
            Children = { _progressText, _progress }
        }, 5 );
    }

    /// <summary>Shows the fixed rows and progress of a preview, which has no comparison behind it.</summary>
    public void ShowSample( IReadOnlyList<string> excerpts )
    {
        _count.Text = ReviewText.Label24Changes;
        _reviewed.Text = ReviewText.Label8Reviewed;
        _progressText.Text = ReviewText.Label8Of24Reviewed;
        _progress.Value = 33;
        _overview.IsVisible = false;
        Results.ItemTemplate = null;
        var entries = new[]
        {
            ( ReviewText.PreviewOcrCorrection, excerpts[ 0 ], "error" ),
            ( ReviewText.PreviewPunctuation, excerpts[ 1 ], "warning" ),
            ( ReviewText.PreviewMissingWord, excerpts[ 2 ], "plus" ),
            ( ReviewText.PreviewParagraphBreak, excerpts[ 3 ], "paragraph" ),
            ( ReviewText.PreviewItalicStyle, excerpts[ 4 ], "italic" )
        };
        foreach ( var ( title, excerpt, icon ) in entries )
        {
            Results.Items.Add( Row( _glyph( icon ),
                new StackPanel
                {
                    Classes = { StudioClasses.ChangePreview },
                    Children =
                    {
                        Text( title, StudioClasses.Strong ),
                        Text( "Predgovor.xhtml · ¶3 · p. 7", StudioClasses.Muted ),
                        new TextBlock
                    {
                        Text = excerpt,
                        TextWrapping = TextWrapping.Wrap,
                        Classes = { StudioClasses.ChangePreviewExcerpt }
                    }
                    }
                } ) );
        }
    }

    private readonly Dictionary<TextChange, string> _changeGroupHeaders = [];

    private string ChangeFile( TextChange change )
    {
        var file = _comparison?.FileOf( change );
        var side = file?.Side ?? ( change.Category == ChangeKind.Removed ? BookSide.Original : BookSide.Revision );
        return ControlsText.Format( ReviewText.ChangeFileCaption, side == BookSide.Original ? ControlsText.Original : ControlsText.Revision, file?.Path ?? ReviewText.ChangeUnknownResource );
    }

    private Control RenderRow( TextChange? change )
    {
        if ( change is null )
            return new TextBlock();
        var title = $"{change.Number:00}  {KindLabel( change.Category )}";
        var groupLabel = ChangeFile( change );
        var row = new StackPanel
        {
            Classes = { StudioClasses.ChangeRow }
        };
        if ( _changeGroupHeaders.TryGetValue( change, out var heading ) )
        {
            row.Children.Add( new TextBlock
            {
                Text = heading,
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Classes = { StudioClasses.Markers.ChangeGroup }
            } );
        }

        var text = change.Category switch
        {
            ChangeKind.Added => change.AfterText,
            ChangeKind.Removed => change.BeforeText,
            _ => change.BeforeText + " → " + change.AfterText
        };
        var icon = change.Category switch
        {
            ChangeKind.Added => "plus",
            ChangeKind.Removed => "reject",
            _ => "edit"
        };
        var reviewed = _reviewedChanges.Contains( change.Fingerprint );
        var skipped = !reviewed && _skippedChanges.Contains( change.Fingerprint );
        var state = reviewed ? ReviewText.ChangeReviewedState : skipped ? ReviewText.ChangeSkippedState : ReviewText.ChangePendingState;
        var border = new Border
        {
            Classes = { StudioClasses.ChangeCard },
            Child = Row( _glyph( icon ),
                new StackPanel
                {
                    Classes = { StudioClasses.ChangeRow },
                    Children =
                    {
                        Text( title, StudioClasses.Strong ),
                        TypeLabel( AssessmentOf( change ) ),
                        LocationLabel( change ),
                        new TextBlock
                    {
                        Text = text,
                        TextWrapping = TextWrapping.Wrap,
                        Classes = { StudioClasses.ChangeExcerpt },
                        TextTrimming = TextTrimming.CharacterEllipsis
                    },
                        ReviewState( reviewed, state )
                    }
                } )
        };
        var accessibleTitle = ControlsText.Format( ControlsText.TwoPartDetail, title, ChangeTypeText.Caption( AssessmentOf( change ).Aspect ) );
        AutomationProperties.SetName( border, ControlsText.Format( ControlsText.FourPartDetail, groupLabel, accessibleTitle, state, text ) );
        ToolTip.SetTip( border, groupLabel );
        row.Children.Add( border );
        return row;
    }

    private void UpdateOverviewSelection() => _overview.Select( _comparison, Results.SelectedItem as TextChange, _reviewedChanges );

    private TextBlock LocationLabel( TextChange change )
    {
        var label = Text( ChangeDescriptions.Location( _comparison, change, change.Category == ChangeKind.Removed ? BookSide.Original : BookSide.Revision ), StudioClasses.Muted );
        label.Classes.Add( StudioClasses.Markers.ChangeLocation );
        return label;
    }

    /// <summary>A change's kind in its comparison: running text that holds the other book's footnote is a moved footnote.</summary>
    private ChangeAssessment AssessmentOf( TextChange change ) => _comparison?.AssessmentOf( change ) ?? change.Assessment;

    private static TextBlock TypeLabel( ChangeAssessment assessment )
    {
        var label = Text( ChangeTypeText.Caption( assessment.Aspect ), StudioClasses.Muted );
        label.Classes.Add( StudioClasses.Markers.ChangeType );
        Describe( label, label.Text, ChangeTypeText.Evidence( assessment.Evidence ) );
        return label;
    }

    /// <summary>The review state as text, with the Reviewed icon once reviewed, so the state never depends on color alone.</summary>
    private StackPanel ReviewState( bool reviewed, string state )
    {
        var label = Text( state, StudioClasses.Muted );
        var row = reviewed ? Row( _glyph( "reviewed" ), label ) : Row( label );
        row.Classes.Add( StudioClasses.Markers.ChangeReviewState );
        return row;
    }

    /// <summary>
    /// Whether a difference has the status the filter shows. Skipped differences are neither reviewed nor pending, and a
    /// restored difference no longer differs from the original, so the Restored status has no differences in the queue.
    /// </summary>
    private bool Matches( ChangeFilter filter, TextChange change )
    {
        var reviewed = _reviewedChanges.Contains( change.Fingerprint );
        var skipped = !reviewed && _skippedChanges.Contains( change.Fingerprint );
        return filter switch
        {
            ChangeFilter.Reviewed => reviewed,
            ChangeFilter.Skipped => skipped,
            ChangeFilter.Pending => !reviewed && !skipped,
            ChangeFilter.Restored => false,
            _ => true
        };
    }

    public TextChange? Refresh( Comparison? comparison, IReadOnlySet<string> reviewed, IReadOnlySet<string> skipped,
        bool groupByFile, TextChange? previous, bool selectFirst, int restored = 0 )
    {
        _comparison = comparison;
        _reviewedChanges = reviewed;
        _skippedChanges = skipped;
        var filter = ( Filter.SelectedItem as ViewChoice<ChangeFilter> )?.Value ?? ChangeFilter.All;
        var query = Query.Text ?? "";
        var all = _comparison?.Changes ?? [];
        var visible = all
            .Where( c => Matches( filter, c ) )
            .Where( c => ( c.BeforeText + " " + c.AfterText + " " + c.Kind + " " + ChangeFile( c ) + " " + _comparison?.Before.BlockAt( c.BeforeStart )?.Document + " " + _comparison?.After.BlockAt( c.AfterStart )?.Document ).Contains( query, StringComparison.OrdinalIgnoreCase ) )
            .ToList();
        _changeGroupHeaders.Clear();
        if ( groupByFile )
        {
            visible = [ .. visible.OrderBy( ChangeFile, StringComparer.Ordinal ).ThenBy( c => c.Number ) ];
            foreach ( var group in visible.GroupBy( ChangeFile ) )
            {
                var count = group.Count();
                _changeGroupHeaders[ group.First() ] = ControlsText.Format( count == 1 ? ReviewText.ChangeGroupOne : ReviewText.ChangeGroupMany, group.Key, count );
            }
        }
        Overview.Show( ChangeOverviewData.Create( comparison, visible, reviewed ) );
        using ListFocus keyboard = new( Results );
        Results.ItemsSource = visible;
        var selected = visible.FirstOrDefault( change => change.Fingerprint == previous?.Fingerprint )
            ?? ( selectFirst ? visible.FirstOrDefault() : null );
        Results.SelectedItem = selected;
        UpdateOverviewSelection();

        var reviewedCount = all.Count( change => reviewed.Contains( change.Fingerprint ) );
        _reviewed.Text = filter == ChangeFilter.Restored ? ControlsText.Format( ReviewText.RestoredChangesCount, restored ) : ControlsText.Format( ReviewText.ReviewedCount, reviewedCount );
        _progressText.Text = ControlsText.Format( ReviewText.ReviewedProgress, reviewedCount, all.Count );
        _progress.Value = all.Count == 0 ? 0 : Percent * reviewedCount / all.Count;
        return selected;
    }

    public static string KindLabel( ChangeKind kind ) => ChangeTypeText.Caption( kind );

    /// <summary><paramref name="draftSummary"/> is the host's summary of a live draft review, shown under the count.</summary>
    public void ShowCurrency( int total, DraftCoverage drafts, bool stale, string? draftSummary = null )
    {
        var state = drafts == DraftCoverage.Waiting ? ReviewText.ComparisonDraftsPendingSuffix : stale ? ReviewText.ComparisonStaleSuffix : "";
        _count.Text = ControlsText.Format( ReviewText.VisibleChangeCount, Results.ItemCount, total, state );
        if ( draftSummary is not null )
        {
            _count.Text += "\n" + draftSummary;
        }
        var help = ( drafts, stale ) switch
        {
            ( DraftCoverage.Waiting, _ ) => ReviewText.ComparisonDraftsPendingHelp,
            ( _, true ) => ReviewText.ComparisonStaleHelp,
            ( DraftCoverage.Compared, _ ) => ReviewText.ComparisonIncludesDraftsHelp,
            _ => ReviewText.ComparisonCurrentHelp
        };
        Describe( _count, _count.Text, help );
        Overview.IsEnabled = !stale && Overview.Data.Entries.Length > 0;
    }
}
