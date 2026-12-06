using System.Collections.ObjectModel;
using Avalonia.Controls.Documents;

namespace Vipl.BookProof.App.Dialogs.Transforms;

/// <summary>
/// A dialog that reviews the changes of a dry run over copies of the Revision: the dry run, the list of its changes with
/// their acceptance, and the comparison of the selected change in its source (#454). Nothing changes while the dialog is
/// open: a dry run reads copies, Cancel keeps nothing, and only the explicit Apply returns the accepted changes of a dry
/// run that is current for what the dialog shows, which the owner writes as one undoable step after checking its sources
/// again. A kind of review states how its dry run runs, when it is current and how its changes read.
/// </summary>
internal abstract class TransformReviewDialog<TSelection> : StudioDialog, IDisposable
    where TSelection : class, ITransformSelection<TSelection>
{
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

    /// <summary>Why the last dry run was refused, until the next one runs.</summary>
    private string? _refusal;

    protected TransformReviewDialog()
    {
        _accept = ActionButton( "TransformAccept", UiText.TransformAccept, () => DecideSelected( true ) );
        _reject = ActionButton( "TransformReject", UiText.TransformReject, () => DecideSelected( false ) );
        _acceptAll = ActionButton( "TransformAcceptAll", UiText.TransformAcceptAll, () => Choose( selection => selection.WithAll( true ) ) );
        _rejectAll = ActionButton( "TransformRejectAll", UiText.TransformRejectAll, () => Choose( selection => selection.WithAll( false ) ) );
        _apply = PrimaryButton( UiText.TransformApply, Choice );
        Register( "TransformApply", _apply, UiText.TransformApply );
    }

    /// <summary>The button that returns the accepted changes; it is enabled only for accepted changes of a current dry run.</summary>
    protected Button ApplyButton => _apply;

    /// <summary>The dry run in progress, if any; a test or a closing dialog waits for it.</summary>
    internal Task PreviewTask { get; private set; } = Task.CompletedTask;

    /// <summary>The changes of the kept dry run the reviewer accepts, or null before a dry run and after a refused one.</summary>
    protected TSelection? Selection { get; private set; }

    /// <summary>Runs the dry run of what the dialog shows now over copies of the Revision; the selection it returns starts with every change accepted.</summary>
    protected abstract Task<TSelection> PreviewAsync( CancellationToken ct );

    /// <summary>Updates what the dialog shows beside the review once a dry run ended.</summary>
    protected virtual void PreviewEnded()
    {
    }

    /// <summary>The label of the button that runs the dry run.</summary>
    protected virtual string PreviewLabel => UiText.TransformDryRun;

    /// <summary>What the review says before the first dry run.</summary>
    protected virtual string PreviewRequired => UiText.TransformDryRunRequired;

    /// <summary>What the review says while a dry run runs.</summary>
    protected virtual string PreviewRunning => UiText.TransformDryRunRunning;

    /// <summary>What the review says once what the dialog shows no longer matches the kept dry run.</summary>
    protected virtual string PreviewStale => UiText.TransformDryRunStale;

    /// <summary>Whether the kept preview is the preview of what the dialog shows; an edit makes it stale.</summary>
    protected abstract bool PreviewCurrent { get; }

    /// <summary>What the kept preview found, in one sentence.</summary>
    protected abstract string Summary { get; }

    /// <summary>The one-line caption of a change, stating whether it is accepted.</summary>
    protected abstract string ChangeCaption( int number );

    /// <summary>A change in its context before any rule ran and as the accepted changes leave it.</summary>
    protected abstract TextTransformComparison Comparison( int number );

    /// <summary>What the review says about a compared change: its rule, its document and whether it is accepted.</summary>
    protected abstract string CompareNote( int number, TextTransformComparison comparison );

    /// <summary>The summary of a dry run of rules that select elements: its changes, the elements selected, the documents changed and the changes a kind of rule marks.</summary>
    protected static string ElementSummary<TRules, TFinding>( string format, ElementTransformPreview<TRules, TFinding> preview, Func<TFinding, bool> marked )
        where TFinding : IElementTransformFinding<TFinding> => UiText.Format( format,
            preview.Findings.Length,
            preview.RuleSummaries.Sum( summary => summary.Elements ),
            preview.Resources.Count( resource => resource.Changes > 0 ),
            preview.Findings.Count( marked ) );

    /// <summary>The rules as the editor leaves them and the accepted changes of their current dry run.</summary>
    protected abstract object Choice();

    /// <summary>The review column: the dry run and its status, the decisions, the changes and the comparison of the selected one.</summary>
    protected Grid Review()
    {
        var dryRun = ActionButton( "TransformDryRun", PreviewLabel, () => Events.Start( () => PreviewTask = DryRunAsync() ) );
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

    /// <summary>Runs the rules over copies of the Revision; a refusal is shown with its reason and the book is never changed.</summary>
    private async Task DryRunAsync()
    {
        var running = _work.RunAsync( RunRulesAsync );
        ShowReview();
        await running.ConfigureAwait(false);
        PreviewEnded();
        ShowReview();
    }

    private async Task RunRulesAsync( LatestOperation.Ticket operation )
    {
        _refusal = null;
        try
        {
            var selection = await PreviewAsync( operation.Token ).ConfigureAwait(false);
            if ( !operation.IsCurrent )
                return;
            Selection = selection;
            ListChanges();
        }
        catch ( Exception refused ) when ( refused is BookOperationRefusedException or InvalidDataException )
        {
            if ( !operation.IsCurrent )
                return;
            Selection = null;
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
            for ( var number = 1; number <= ( Selection?.ChangeCount ?? 0 ); number ++ )
            {
                _changeRows.Add( new( number, ChangeCaption( number ) ) );
            }

            _changes.SelectedIndex = _changeRows.Count > 0 ? 0 : - 1;
        }

        ShowComparison();
    }

    /// <summary>
    /// States what the review holds: a dry run to make, a refusal, a dry run the rules no longer match, or the changes of the
    /// current one and how many are accepted. Apply is offered only for accepted changes of a current dry run.
    /// </summary>
    protected void ShowReview()
    {
        var current = Selection is not null && PreviewCurrent;
        var count = Selection?.ChangeCount ?? 0;
        if ( Selection is not null && !current && _changeRows.Count > 0 )
        {
            // An edited rule makes the listed changes those of other rules, so they leave the list rather than be accepted.
            using ( _listing.Enter() )
            {
                _changeRows.Clear();
            }

            ShowComparison();
        }
        else if ( current && _changeRows.Count == 0 && count > 0 )
        {
            ListChanges();
        }

        _status.Text = _work.IsRunning ? PreviewRunning
            : _refusal is not null ? _refusal
            : Selection is null ? PreviewRequired
            : !current ? PreviewStale
            : Summary;
        _status.Classes.Set( "studio-file-error", _refusal is not null );
        var reviewing = current && !_work.IsRunning;
        _acceptedCount.Text = reviewing ? UiText.Format( UiText.TransformAcceptedCount, Selection!.Accepted.Count, count ) : "";
        var chosen = reviewing && _changes.SelectedItem is ViewChoice<int>;
        _accept.IsEnabled = _reject.IsEnabled = chosen;
        _acceptAll.IsEnabled = _rejectAll.IsEnabled = reviewing && count > 0;
        _apply.IsEnabled = reviewing && Selection!.Accepted.Count > 0;
    }

    /// <summary>Accepts or rejects the selected change; the changes it reads, or that read it, follow it, and their rows say so.</summary>
    private void DecideSelected( bool accept )
    {
        if ( _changes.SelectedItem is ViewChoice<int> row )
        {
            Choose( selection => accept ? selection.Accept( row.Value ) : selection.Reject( row.Value ) );
        }
    }

    private void Choose( Func<TSelection, TSelection> decide )
    {
        if ( Selection is not { } previous )
            return;
        Selection = decide( previous );
        var selected = _changes.SelectedIndex;
        using ( _listing.Enter() )
        {
            foreach ( var number in previous.Accepted.SymmetricExcept( Selection.Accepted ) )
            {
                _changeRows[ number - 1 ] = new( number, ChangeCaption( number ) );
            }

            _changes.SelectedIndex = selected;
        }

        ShowComparison();
    }

    /// <summary>Shows the selected change in its source before any change and as the accepted changes leave it.</summary>
    private void ShowComparison()
    {
        if ( Selection is null || _changes.SelectedItem is not ViewChoice<int> row )
        {
            _compareNote.Text = _changeRows.Count == 0 ? "" : UiText.TransformCompareNone;
            Show( _before, null, "" );
            Show( _after, null, "" );
            ShowReview();
            return;
        }

        var comparison = Comparison( row.Value );
        var note = CompareNote( row.Value, comparison );
        _compareNote.Text = note;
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
    protected static string Visible( string text ) => text
        .Replace( "\r", "", StringComparison.Ordinal )
        .Replace( "\n", UiText.TransformLineBreakMarker, StringComparison.Ordinal )
        .Replace( "\t", UiText.TransformTabMarker, StringComparison.Ordinal )
        .Replace( SourceCharacters.NonbreakingSpace.ToString(), UiText.NonbreakingSpaceMarker, StringComparison.Ordinal );

    public void Dispose() => _work.Dispose();
}
