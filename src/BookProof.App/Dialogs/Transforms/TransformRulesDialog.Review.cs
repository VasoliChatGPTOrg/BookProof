using System.Collections.ObjectModel;
using Avalonia.Controls.Documents;

namespace Vipl.BookProof.App.Dialogs.Transforms;

/// <summary>The dry run, the list of its changes with their acceptance, and the comparison of the selected change in its source.</summary>
internal sealed partial class TransformRulesDialog
{
    /// <summary>The characters of source shown on each side of a compared change.</summary>
    private const int CompareContextCharacters = 160;

    private readonly LatestOperation _work = new();
    private readonly Button _apply;
    private readonly Button _accept, _reject, _acceptAll, _rejectAll;
    private readonly TextBlock _status = new()
    {
        TextWrapping = TextWrapping.Wrap
    };
    private readonly TextBlock _acceptedCount = new()
    {
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
    };
    private readonly ObservableCollection<ViewChoice<int>> _changeRows = [];
    private readonly ListBox _changes = new()
    {
        Classes = { "studio-transform-changes" }
    };
    private readonly TextBlock _compareNote = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { "studio-muted" }
    };
    private readonly SelectableTextBlock _before = CompareText(), _after = CompareText();
    private readonly SuppressionScope _listing = new();
    private TextTransformPreview? _preview;
    private TextTransformSelection? _selection;

    /// <summary>Why the last dry run was refused, until the next one runs.</summary>
    private string? _refusal;

    /// <summary>The dry run in progress, if any; a test or a closing dialog waits for it.</summary>
    internal Task PreviewTask { get; private set; } = Task.CompletedTask;

    private Grid Review()
    {
        var dryRun = ActionButton( "TransformDryRun", UiText.TransformDryRun, () => Events.Start( () => PreviewTask = DryRunAsync() ) );
        Register( "TransformStatus", _status );
        Register( "TransformChanges", _changes, UiText.TransformChanges );
        Register( "TransformAcceptedCount", _acceptedCount );
        Register( "TransformCompareNote", _compareNote );
        Register( "TransformCompareBefore", _before, UiText.TransformCompareBefore );
        Register( "TransformCompareAfter", _after, UiText.TransformCompareAfter );
        _changes.ItemsSource = _changeRows;
        _changes.SelectionChanged += ( _, _ ) =>
        {
            if ( !_listing.Suppressed )
            {
                ShowComparison();
            }
        };
        var top = new DockPanel
        {
            Classes = { "studio-transform-dry-run" }
        };
        top.Children.Add( Docked( dryRun, Avalonia.Controls.Dock.Left ) );
        top.Children.Add( _status );
        var review = new Grid
        {
            RowDefinitions = new( "Auto,Auto,*,Auto,Auto" ),
            Classes = { "studio-transform-review" }
        };
        review.Children.Add( top );
        Place( review, Wrap( _accept, _reject, _acceptAll, _rejectAll, _acceptedCount ), 1 );
        Place( review, _changes, 2 );
        Place( review, _compareNote, 3 );
        Place( review, Comparison(), 4 );
        return review;
    }

    private Grid Comparison()
    {
        var columns = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { "studio-transform-compare" }
        };
        columns.Children.Add( Labeled( UiText.TransformCompareBefore, CompareSurface( _before ) ) );
        Place( columns, Labeled( UiText.TransformCompareAfter, CompareSurface( _after ) ), 0, 1 );
        return columns;
    }

    private static Border CompareSurface( SelectableTextBlock text ) => new()
    {
        Classes = { "studio-transform-compare-source" },
        Child = new ScrollViewer
        {
            Content = text
        }
    };

    private static SelectableTextBlock CompareText() => new()
    {
        TextWrapping = TextWrapping.Wrap,
        FontFamily = Mono
    };

    /// <summary>The preview of the last dry run while it is still the preview of the rules shown; an edited rule makes it stale.</summary>
    private TextTransformPreview? CurrentPreview() => _preview is not null && _preview.Rules.Equals( _rules ) ? _preview : null;

    /// <summary>Runs the rules over copies of the Revision; a refusal is shown with its reason and the book is never changed.</summary>
    private async Task DryRunAsync()
    {
        var running = _work.RunAsync( RunRulesAsync );
        ShowReview();
        await running;
        ShowRules( false );
        ShowReview();
    }

    private async Task RunRulesAsync( LatestOperation.Ticket operation )
    {
        var rules = _rules;
        _refusal = null;
        try
        {
            var preview = await _request.Preview( rules, operation.Token );
            if ( !operation.IsCurrent )
                return;
            _preview = preview;
            _selection = TextTransformSelection.All( preview );
            ListChanges();
        }
        catch ( Exception refused ) when ( refused is BookOperationRefusedException or InvalidDataException )
        {
            if ( !operation.IsCurrent )
                return;
            _preview = null;
            _selection = null;
            _refusal = UiText.Format( UiText.TransformDryRunRefused, refused.Message );
            ListChanges();
        }
    }

    /// <summary>Lists the changes of the current dry run, or none, and selects the first so that its comparison shows.</summary>
    private void ListChanges()
    {
        using ( _listing.Enter() )
        {
            _changeRows.Clear();
            if ( _selection is { } selection )
            {
                foreach ( var finding in selection.Preview.Findings )
                {
                    _changeRows.Add( ChangeRow( finding ) );
                }
            }

            _changes.SelectedIndex = _changeRows.Count > 0 ? 0 : - 1;
        }

        ShowComparison();
    }

    private ViewChoice<int> ChangeRow( TextTransformFinding finding ) => new( finding.Number,
        UiText.Format( _selection!.IsAccepted( finding.Number ) ? UiText.TransformChangeAccepted : UiText.TransformChangeRejected,
            finding.Number,
            _selection.Preview.Rules.Find( finding.RuleId )!.Name,
            finding.Path,
            Visible( finding.Before ),
            Visible( finding.After ) ) );

    /// <summary>
    /// States what the review holds: a dry run to make, a refusal, a dry run the rules no longer match, or the changes of the
    /// current one and how many are accepted. Apply is offered only for accepted changes of a current dry run.
    /// </summary>
    private void ShowReview()
    {
        var current = CurrentPreview();
        if ( _preview is not null && current is null && _changeRows.Count > 0 )
        {
            // An edited rule makes the listed changes those of other rules, so they leave the list rather than be accepted.
            using ( _listing.Enter() )
            {
                _changeRows.Clear();
            }

            ShowComparison();
        }
        else if ( current is not null && _changeRows.Count == 0 && current.Findings.Length > 0 )
        {
            ListChanges();
        }

        _status.Text = _work.IsRunning ? UiText.TransformDryRunRunning
            : _refusal is not null ? _refusal
            : _preview is null ? UiText.TransformDryRunRequired
            : current is null ? UiText.TransformDryRunStale
            : UiText.Format( UiText.TransformDryRunSummary, current.Findings.Length, current.TotalMatches, current.Resources.Length, current.EmptyMatches );
        _status.Classes.Set( "studio-file-error", _refusal is not null );
        var reviewing = current is not null && _selection is not null && !_work.IsRunning;
        _acceptedCount.Text = reviewing ? UiText.Format( UiText.TransformAcceptedCount, _selection!.Accepted.Count, current!.Findings.Length ) : "";
        var chosen = reviewing && _changes.SelectedItem is ViewChoice<int>;
        _accept.IsEnabled = _reject.IsEnabled = chosen;
        _acceptAll.IsEnabled = _rejectAll.IsEnabled = reviewing && current!.Findings.Length > 0;
        _apply.IsEnabled = reviewing && _selection!.Accepted.Count > 0;
    }

    /// <summary>Accepts or rejects the selected change; the changes it reads, or that read it, follow it, and their rows say so.</summary>
    private void Decide( Func<TextTransformSelection, int, TextTransformSelection> decide )
    {
        if ( _selection is null || _changes.SelectedItem is not ViewChoice<int> row )
            return;
        Choose( decide( _selection, row.Value ) );
    }

    private void Choose( Func<TextTransformPreview, TextTransformSelection> choose )
    {
        if ( _selection is not null )
        {
            Choose( choose( _selection.Preview ) );
        }
    }

    private void Choose( TextTransformSelection chosen )
    {
        var previous = _selection!;
        _selection = chosen;
        var selected = _changes.SelectedIndex;
        using ( _listing.Enter() )
        {
            foreach ( var finding in chosen.Preview.Findings.Where( finding => previous.IsAccepted( finding.Number ) != chosen.IsAccepted( finding.Number ) ) )
            {
                _changeRows[ finding.Number - 1 ] = ChangeRow( finding );
            }

            _changes.SelectedIndex = selected;
        }

        ShowComparison();
    }

    /// <summary>Shows the selected change in its source before any change and as the accepted changes leave it.</summary>
    private void ShowComparison()
    {
        if ( _selection is null || _changes.SelectedItem is not ViewChoice<int> row )
        {
            _compareNote.Text = _changeRows.Count == 0 ? "" : UiText.TransformCompareNone;
            Show( _before, null, "" );
            Show( _after, null, "" );
            ShowReview();
            return;
        }

        var finding = _selection.Preview.Findings[ row.Value - 1 ];
        var comparison = _selection.Compare( row.Value, CompareContextCharacters );
        var rule = _selection.Preview.Rules.Find( finding.RuleId )!.Name;
        var state = comparison.Accepted ? UiText.TransformChangeStateAccepted : UiText.TransformChangeStateRejected;
        _compareNote.Text = finding.DerivedOnly
            ? UiText.Format( UiText.TransformCompareDerived, finding.Number, rule, finding.Path, state, string.Join( ", ", finding.DependsOn ) )
            : UiText.Format( UiText.TransformCompareChange, finding.Number, rule, finding.Path, state );
        Show( _before, comparison.BeforeChange, comparison.Before, "studio-transform-removed" );
        Show( _after, comparison.AfterChange, comparison.After, comparison.Accepted ? "studio-transform-added" : "studio-transform-kept" );
        ShowReview();
    }

    /// <summary>Shows a stretch of source with the changed range marked.</summary>
    private static void Show( SelectableTextBlock text, SourceTextRange? changed, string source, string mark = "" )
    {
        var inlines = new InlineCollection();
        if ( changed is { } range )
        {
            inlines.Add( new Run( source[ .. range.Offset ] ) );
            inlines.Add( new Run( source.Substring( range.Offset, range.Length ) )
            {
                Classes = { mark }
            } );
            inlines.Add( new Run( source[ ( range.Offset + range.Length ) .. ] ) );
        }

        text.Inlines = inlines;
        Avalonia.Automation.AutomationProperties.SetHelpText( text, source );
    }

    /// <summary>Text with line breaks and tabs drawn as visible marks, so that a change row stays one line and says what it changes.</summary>
    private static string Visible( string text ) => text
        .Replace( "\r", "", StringComparison.Ordinal )
        .Replace( "\n", UiText.TransformLineBreakMarker, StringComparison.Ordinal )
        .Replace( "\t", UiText.TransformTabMarker, StringComparison.Ordinal )
        .Replace( SourceCharacters.NonbreakingSpace.ToString(), UiText.NonbreakingSpaceMarker, StringComparison.Ordinal );

    public void Dispose() => _work.Dispose();
}
