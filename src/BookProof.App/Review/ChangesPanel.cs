using Avalonia.Automation;
using Avalonia.Controls.Templates;

namespace BookProof.App.Review;

internal enum ChangeFilter
{
    All, Pending, Reviewed
}

internal sealed class ChangesPanel : ToolPanel
{
    private const double Percent = 100d;
    private readonly Func<string, Control> _glyph;
    private readonly TextBlock _count, _reviewed, _progressText;
    private readonly ProgressBar _progress;
    private Comparison? _comparison;
    private IReadOnlySet<string> _reviewedChanges = ImmutableHashSet<string>.Empty;

    internal TextBox Query { get; }
    internal ComboBox Filter { get; }
    internal ListBox Results { get; }

    internal ChangesPanel( NameScope names, Func<string, Control> glyph, IReadOnlyList<string>? excerpts ) : base( names )
    {
        var mockup = excerpts is not null;
        _glyph = glyph;
        RowDefinitions = new( "Auto,Auto,Auto,*,Auto" );
        Children.Add( _count = Named( "StudioChangeCount", Heading( mockup ? UiText.Label24Changes : UiText.Changes ) ) );
        Place( this, Query = Named( "StudioChangeSearch", Field( UiText.SearchChanges ) ), 1 );
        Place( this,
            Row( glyph( "filter" ),
                Filter = Named( "StudioReviewFilter",
                    Choice( UiText.ReviewFilter, new ViewChoice<ChangeFilter>( ChangeFilter.All, UiText.AllChangesFilter ), new( ChangeFilter.Pending, UiText.PendingChangesFilter ), new( ChangeFilter.Reviewed, UiText.ReviewedChangesFilter ) ) ),
                _reviewed = Named( "StudioReviewedCount", Text( mockup ? UiText.Label8Reviewed : "", "muted" ) ) ),
            2 );
        Results = Named( "StudioChanges", new ListBox
        {
            SelectedIndex = 0,
            Classes = { "studio-changes" }
        } );
        if ( excerpts is not null )
        {
            AddPreview( excerpts );
        }
        else
        {
            Results.ItemTemplate = new FuncDataTemplate<TextChange>( ( change, _ ) => RenderRow( change ) );
        }
        Place( this, Results, 3 );
        _progressText = Named( "StudioReviewProgressLabel", Text( mockup ? UiText.Label8Of24Reviewed : "", "muted" ) );
        _progress = Named( "StudioReviewProgress", new ProgressBar
        {
            Value = mockup ? 33 : 0,
            Classes = { "studio-review-progress" }
        } );
        Place( this, new StackPanel
        {
            Classes = { "studio-review-progress-panel" },
            Children = { _progressText, _progress }
        }, 4 );
    }

    private void AddPreview( IReadOnlyList<string> excerpts )
    {
        var entries = new[]
        {
            ( UiText.PreviewOcrCorrection, excerpts[ 0 ], "error" ),
            ( UiText.PreviewPunctuation, excerpts[ 1 ], "warning" ),
            ( UiText.PreviewMissingWord, excerpts[ 2 ], "plus" ),
            ( UiText.PreviewParagraphBreak, excerpts[ 3 ], "paragraph" ),
            ( UiText.PreviewItalicStyle, excerpts[ 4 ], "italic" )
        };
        foreach ( var ( title, excerpt, icon ) in entries )
        {
            Results.Items.Add( Row( _glyph( icon ),
                new StackPanel
                {
                    Classes = { "studio-change-preview" },
                    Children =
                    {
                        Text( title, "strong" ),
                        Text( "Predgovor.xhtml · ¶3 · p. 7", "muted" ),
                        new TextBlock
                    {
                        Text = excerpt,
                        TextWrapping = TextWrapping.Wrap,
                        Classes = { "studio-change-preview-excerpt" }
                    }
                    }
                } ) );
        }
    }

    private readonly Dictionary<TextChange, string> _changeGroupHeaders = [];

    private string ChangeFile( TextChange change )
    {
        var before = _comparison?.Before.BlockAt( change.BeforeStart )?.Document;
        var after = _comparison?.After.BlockAt( change.AfterStart )?.Document;
        var removed = change.Category == ChangeKind.Removed;
        return UiText.Format( UiText.ChangeFileCaption, removed ? UiText.Original : UiText.Revision, ( removed ? before : after ?? before ) ?? UiText.ChangeUnknownResource );
    }

    private Control RenderRow( TextChange? change )
    {
        if ( change is null )
            return new TextBlock();
        var block = change.Category == ChangeKind.Removed ? _comparison?.Before.BlockAt( change.BeforeStart ) : _comparison?.After.BlockAt( change.AfterStart ) ?? _comparison?.Before.BlockAt( change.BeforeStart );
        var title = $"{change.Number:00}  {KindLabel( change.Category )}";
        var groupLabel = ChangeFile( change );
        var row = new StackPanel
        {
            Classes = { "studio-change-row" }
        };
        if ( _changeGroupHeaders.TryGetValue( change, out var heading ) )
        {
            row.Children.Add( new TextBlock
            {
                Text = heading,
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Classes = { "studio-change-group" }
            } );
        }

        var text = change.Category == ChangeKind.Added ? change.AfterText : change.Category == ChangeKind.Removed ? change.BeforeText : change.BeforeText + " → " + change.AfterText;
        var reviewed = _reviewedChanges.Contains( change.Fingerprint );
        var state = reviewed ? UiText.ChangeReviewedState : UiText.ChangePendingState;
        var border = new Border
        {
            Classes = { "studio-change-card" },
            Child = Row( _glyph( change.Category == ChangeKind.Added ? "plus" : change.Category == ChangeKind.Removed ? "reject" : "edit" ),
                new StackPanel
                {
                    Classes = { "studio-change-row" },
                    Children =
                    {
                        Text( title, "strong" ),
                        Text( LocationDetail( change, block ), "muted" ),
                        new TextBlock
                    {
                        Text = text,
                        TextWrapping = TextWrapping.Wrap,
                        Classes = { "studio-change-excerpt" },
                        TextTrimming = TextTrimming.CharacterEllipsis
                    },
                        ReviewState( reviewed, state )
                    }
                } )
        };
        border.Classes.Set( "reviewed", reviewed );
        AutomationProperties.SetName( border, UiText.Format( UiText.FourPartDetail, groupLabel, title, state, text ) );
        ToolTip.SetTip( border, groupLabel );
        row.Children.Add( border );
        return row;
    }

    /// <summary>The change's file and block, with its paragraph number, source line and page when they are known.</summary>
    private string LocationDetail( TextChange change, ReadingBlock? block )
    {
        var file = System.IO.Path.GetFileName( block?.Document ?? "" );
        var part = string.IsNullOrEmpty( block?.Label ) ? block?.Kind ?? UiText.Text : block.Label;
        var removed = change.Category == ChangeKind.Removed;
        var location = ( removed ? _comparison?.Before : _comparison?.After )?.LocationAt( removed ? change.BeforeStart : change.AfterStart );
        if ( location is null )
            return UiText.Format( UiText.TwoPartDetail, file, part );
        var detail = UiText.Format( UiText.ChangeParagraphDetail, file, part, location.Paragraph );
        if ( location.Line is { } line )
        {
            detail += UiText.Format( UiText.ChangeLineSuffix, line );
        }

        return location.Page is { } page ? detail + UiText.Format( UiText.ChangePageSuffix, page ) : detail;
    }

    /// <summary>The review state as text, with the Reviewed icon once reviewed, so the state never depends on color alone.</summary>
    private Control ReviewState( bool reviewed, string state )
    {
        var label = Text( state, "muted" );
        var row = reviewed ? Row( _glyph( "reviewed" ), label ) : Row( label );
        row.Classes.Add( "studio-change-review-state" );
        return row;
    }

    internal TextChange? Refresh( Comparison? comparison, IReadOnlySet<string> reviewed,
        bool groupByFile, TextChange? previous, bool selectFirst )
    {
        _comparison = comparison;
        _reviewedChanges = reviewed;
        var filter = ( Filter.SelectedItem as ViewChoice<ChangeFilter> )?.Value ?? ChangeFilter.All;
        var query = Query.Text ?? "";
        var all = _comparison?.Changes ?? [];
        var visible = all
            .Where( c => filter == ChangeFilter.All || reviewed.Contains( c.Fingerprint ) == ( filter == ChangeFilter.Reviewed ) )
            .Where( c => ( c.BeforeText + " " + c.AfterText + " " + c.Kind + " " + ChangeFile( c ) + " " + _comparison?.Before.BlockAt( c.BeforeStart )?.Document + " " + _comparison?.After.BlockAt( c.AfterStart )?.Document ).Contains( query, StringComparison.OrdinalIgnoreCase ) )
            .ToList();
        _changeGroupHeaders.Clear();
        if ( groupByFile )
        {
            visible = visible.OrderBy( ChangeFile, StringComparer.Ordinal ).ThenBy( c => c.Number ).ToList();
            foreach ( var group in visible.GroupBy( ChangeFile ) )
            {
                var count = group.Count();
                _changeGroupHeaders[ group.First() ] = UiText.Format( count == 1 ? UiText.ChangeGroupOne : UiText.ChangeGroupMany, group.Key, count );
            }
        }
        Results.ItemsSource = visible;
        var selected = visible.FirstOrDefault( change => change.Fingerprint == previous?.Fingerprint )
            ?? ( selectFirst ? visible.FirstOrDefault() : null );
        Results.SelectedItem = selected;

        var reviewedCount = all.Count( change => reviewed.Contains( change.Fingerprint ) );
        _reviewed.Text = UiText.Format( UiText.ReviewedCount, reviewedCount );
        _progressText.Text = UiText.Format( UiText.ReviewedProgress, reviewedCount, all.Count );
        _progress.Value = all.Count == 0 ? 0 : Percent * reviewedCount / all.Count;
        return selected;
    }

    internal static string KindLabel( ChangeKind kind ) => UiText.Caption( kind );

    internal void ShowCurrency( int total, bool drafts, bool stale, DraftReview? preview = null )
    {
        var state = drafts ? UiText.ComparisonDraftsPendingSuffix : stale ? UiText.ComparisonStaleSuffix : "";
        _count.Text = UiText.Format( UiText.VisibleChangeCount, Results.ItemCount, total, state );
        if ( preview is not null )
        {
            _count.Text += "\n" + ValidationStatusText.DraftSummary( preview );
        }
        var help = drafts ? UiText.ComparisonDraftsPendingHelp : stale ? UiText.ComparisonStaleHelp : UiText.ComparisonCurrentHelp;
        Describe( _count, _count.Text, help );
    }
}
