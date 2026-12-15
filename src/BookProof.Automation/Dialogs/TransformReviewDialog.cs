using System.Collections.ObjectModel;
using Avalonia.Automation;
using Avalonia.Controls.Documents;
using Avalonia.Layout;

namespace Vipl.BookProof.Automation;

/// <summary>What every review of a dry run has, whatever it selects: the dry run someone may wait for.</summary>
public interface ITransformReview
{
    /// <summary>The dry run in progress, if any.</summary>
    Task PreviewTask { get; }
}

/// <summary>
/// A dialog that reviews the changes of a dry run over copies of the Revision: the dry run, the list of its changes with
/// their acceptance, and the comparison of the selected change in its source (#454). Nothing changes while the dialog is
/// open: a dry run reads copies, Cancel keeps nothing, and only the explicit Apply returns the accepted changes of a dry
/// run that is current for what the dialog shows, which the owner writes as one undoable step after checking its sources
/// again. A kind of review states how its dry run runs, when it is current and how its changes read. A review of matches
/// rather than changes, such as structure detection (#453), lists what its preview selects in the source, offers no decision
/// and returns the options it previewed.
/// </summary>
public abstract class TransformReviewDialog<TSelection> : DialogView, ITransformReview
    where TSelection : class, ITransformSelection<TSelection>
{
    private readonly LatestOperation _work = new();
    private readonly Button _accept, _reject, _acceptAll, _rejectAll;
    private readonly TextBlock _status = new()
    {
        TextWrapping = TextWrapping.Wrap
    };
    private readonly TextBlock _acceptedCount = new()
    {
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly ObservableCollection<ViewChoice<int>> _changeRows = [];
    private readonly ListBox _changes = new()
    {
        Classes = { StudioClasses.TransformChanges }
    };
    private readonly TextBlock _compareNote = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { StudioClasses.Muted }
    };
    private readonly SelectableTextBlock _before = CompareText(), _after = CompareText();
    private readonly SuppressionScope _listing = new();

    /// <summary>Why the last dry run was refused, until the next one runs.</summary>
    private string? _refusal;

    protected TransformReviewDialog()
    {
        _accept = Forms.ActionButton( "TransformAccept", AutomationText.TransformAccept, () => DecideSelected( true ) );
        _reject = Forms.ActionButton( "TransformReject", AutomationText.TransformReject, () => DecideSelected( false ) );
        _acceptAll = Forms.ActionButton( "TransformAcceptAll", AutomationText.TransformAcceptAll, () => Choose( selection => selection.WithAll( true ) ) );
        _rejectAll = Forms.ActionButton( "TransformRejectAll", AutomationText.TransformRejectAll, () => Choose( selection => selection.WithAll( false ) ) );
        ApplyButton = Forms.PrimaryButton( AutomationText.TransformApply, Choice );
        Forms.Register( "TransformApply", ApplyButton, AutomationText.TransformApply );
    }

    /// <summary>The button that returns the accepted changes; it is enabled only for accepted changes of a current dry run.</summary>
    protected Button ApplyButton { get; }

    /// <summary>The dry run in progress, if any; a test or a closing dialog waits for it.</summary>
    public Task PreviewTask { get; private set; } = Task.CompletedTask;

    /// <summary>The changes of the kept dry run the reviewer accepts, or null before a dry run and after a refused one.</summary>
    protected TSelection? Selection { get; private set; }

    /// <summary>Runs the dry run of what the dialog shows now over copies of the Revision; the selection it returns starts with every change accepted.</summary>
    protected abstract Task<TSelection> PreviewAsync( CancellationToken ct );

    /// <summary>Updates what the dialog shows beside the review once a dry run ended.</summary>
    protected virtual void PreviewEnded()
    {
    }

    /// <summary>The label of the button that runs the dry run.</summary>
    protected virtual string PreviewLabel => AutomationText.TransformDryRun;

    /// <summary>What the review says before the first dry run.</summary>
    protected virtual string PreviewRequired => AutomationText.TransformDryRunRequired;

    /// <summary>What the review says while a dry run runs.</summary>
    protected virtual string PreviewRunning => AutomationText.TransformDryRunRunning;

    /// <summary>What the review says once what the dialog shows no longer matches the kept dry run.</summary>
    protected virtual string PreviewStale => AutomationText.TransformDryRunStale;

    /// <summary>
    /// Whether the preview proposes changes that are accepted one by one and compared before and after. A review that lists
    /// matches instead shows each in its source alone, and Apply takes the options of any current preview.
    /// </summary>
    protected virtual bool ReviewsChanges => true;

    /// <summary>Whether the primary button needs accepted changes, or only a current dry run.</summary>
    protected virtual bool RequiresAcceptedChanges => ReviewsChanges;

    /// <summary>Whether the kept preview is the preview of what the dialog shows; an edit makes it stale.</summary>
    protected abstract bool PreviewCurrent { get; }

    /// <summary>What the review adds to the summary about how the kept preview ran, or null.</summary>
    protected virtual string? SummaryNote => null;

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
        where TFinding : IElementTransformFinding<TFinding> => ControlsText.Format( format,
            preview.Findings.Length,
            preview.RuleSummaries.Sum( summary => summary.Elements ),
            preview.Resources.Count( resource => resource.Changes > 0 ),
            preview.Findings.Count( marked ) );

    /// <summary>The rules as the editor leaves them and the accepted changes of their current dry run.</summary>
    protected abstract object Choice();

    /// <summary>
    /// Lays out a review whose options lead: the title and help above, the options with the places the preview reports below
    /// them under <paramref name="notesHeading"/> on the left, and the review on the right.
    /// </summary>
    protected void ComposeOptionsReview( string title, string help, string notesHeading, Control notes, params Control[] fields )
    {
        Title = title;
        var options = new Grid
        {
            RowDefinitions = new( "Auto,Auto,*" ),
            Classes = { StudioClasses.TransformRulesPanel }
        };
        options.Children.Add( FormFields( fields ) );
        Place( options, Text( notesHeading, StudioClasses.Muted ), 1 );
        Place( options, notes, 2 );
        var body = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            Classes = { StudioClasses.TransformRulesBody }
        };
        body.Children.Add( options );
        Place( body, Review(), 0, 1 );
        Content = Forms.PreviewForm( [ DialogTitle( title ), WrappedText( help ) ], ApplyButton, body );
        ShowReview();
    }

    /// <summary>The review column: the dry run and its status, the decisions, the changes and the comparison of the selected one.</summary>
    protected Grid Review()
    {
        var dryRun = Forms.ActionButton( "TransformDryRun", PreviewLabel, () =>
        {
            DryRunRequested();
            StartDryRun();
        } );
        Forms.Register( "TransformStatus", _status );
        Forms.Register( "TransformChanges", _changes, AutomationText.TransformChanges );
        Forms.Register( "TransformAcceptedCount", _acceptedCount );
        Forms.Register( "TransformCompareNote", _compareNote );
        Forms.Register( "TransformCompareBefore", _before, ReviewsChanges ? AutomationText.TransformCompareBefore : AutomationText.TransformCompareSource );
        Forms.Register( "TransformCompareAfter", _after, AutomationText.TransformCompareAfter );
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
            Classes = { StudioClasses.TransformDryRun }
        };
        top.Children.Add( Docked( dryRun, Dock.Left ) );
        top.Children.Add( _status );
        var review = new Grid
        {
            RowDefinitions = new( "Auto,Auto,*,Auto,Auto" ),
            Classes = { StudioClasses.TransformReview }
        };
        review.Children.Add( top );
        if ( ReviewsChanges )
        {
            Place( review, Wrap( _accept, _reject, _acceptAll, _rejectAll, _acceptedCount ), 1 );
        }

        Place( review, _changes, 2 );
        Place( review, _compareNote, 3 );
        Place( review, Comparison(), 4 );
        return review;
    }

    private Control Comparison()
    {
        if ( !ReviewsChanges )
            return Labeled( AutomationText.TransformCompareSource, CompareSurface( _before ) );

        var columns = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { StudioClasses.TransformCompare }
        };
        columns.Children.Add( Labeled( AutomationText.TransformCompareBefore, CompareSurface( _before ) ) );
        Place( columns, Labeled( AutomationText.TransformCompareAfter, CompareSurface( _after ) ), 0, 1 );
        return columns;
    }

    private static Border CompareSurface( SelectableTextBlock text ) => new()
    {
        Classes = { StudioClasses.TransformCompareSource },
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

    /// <summary>Prepares what the dry run button runs: what the dialog shows, as a whole.</summary>
    protected virtual void DryRunRequested()
    {
    }

    /// <summary>Starts a dry run of what <see cref="PreviewAsync"/> runs now.</summary>
    protected void StartDryRun() => Events.Start( () => PreviewTask = DryRunAsync() );

    /// <summary>Runs the rules over copies of the Revision; a refusal is shown with its reason and the book is never changed.</summary>
    private async Task DryRunAsync()
    {
        var running = _work.RunAsync( RunRulesAsync );
        ShowReview();
        await running;
        PreviewEnded();
        ShowReview();
    }

    private async Task RunRulesAsync( LatestOperation.Ticket operation )
    {
        _refusal = null;
        try
        {
            var selection = await PreviewAsync( operation.Token );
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
            _refusal = ControlsText.Format( AutomationText.TransformDryRunRefused, refused.Message );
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
            : _refusal ?? ( Selection is null ? PreviewRequired
            : !current ? PreviewStale
            : SummaryNote is { } note ? ControlsText.Format( AutomationText.TransformDryRunNote, Summary, note )
            : Summary );
        _status.Classes.Set( StudioClasses.FileError, _refusal is not null );
        var reviewing = current && !_work.IsRunning;
        _acceptedCount.Text = reviewing && ReviewsChanges ? ControlsText.Format( AutomationText.TransformAcceptedCount, Selection!.Accepted.Count, count ) : "";
        var chosen = reviewing && _changes.SelectedItem is ViewChoice<int>;
        _accept.IsEnabled = _reject.IsEnabled = chosen;
        _acceptAll.IsEnabled = _rejectAll.IsEnabled = reviewing && count > 0;
        ApplyButton.IsEnabled = reviewing && ( !RequiresAcceptedChanges || Selection!.Accepted.Count > 0 );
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
            _compareNote.Text = _changeRows.Count == 0 ? "" : AutomationText.TransformCompareNone;
            Show( _before, null, "" );
            Show( _after, null, "" );
            ShowReview();
            return;
        }

        var comparison = Comparison( row.Value );
        var note = CompareNote( row.Value, comparison );
        _compareNote.Text = note;
        Show( _before, comparison.BeforeChange, comparison.Before, ReviewsChanges ? StudioClasses.TransformRemoved : StudioClasses.TransformKept );
        Show( _after, comparison.AfterChange, comparison.After, comparison.Accepted ? StudioClasses.TransformAdded : StudioClasses.TransformKept );
        ShowReview();
    }

    /// <summary>Shows a stretch of source with the changed range marked.</summary>
    private static void Show( SelectableTextBlock text, SourceTextRange? changed, string source, string mark = "" )
    {
        var inlines = new InlineCollection();
        if ( changed is not null )
        {
            inlines.Add( new Run( source[ .. changed.Offset ] ) );
            inlines.Add( new Run( source.Substring( changed.Offset, changed.Length ) )
            {
                Classes = { mark }
            } );
            inlines.Add( new Run( source[ ( changed.Offset + changed.Length ) .. ] ) );
        }

        text.Inlines = inlines;
        AutomationProperties.SetHelpText( text, source );
    }

    /// <summary>Text with line breaks and tabs drawn as visible marks, so that a change row stays one line and says what it changes.</summary>
    protected static string Visible( string text ) => text
        .Replace( "\r", "", StringComparison.Ordinal )
        .Replace( "\n", AutomationText.TransformLineBreakMarker, StringComparison.Ordinal )
        .Replace( "\t", AutomationText.TransformTabMarker, StringComparison.Ordinal )
        .Replace( SourceCharacters.NonbreakingSpace.ToString(), ControlsText.NonbreakingSpaceMarker, StringComparison.Ordinal );

    /// <summary>Closing abandons the dry run in progress.</summary>
    protected override void Dispose( bool disposing )
    {
        if ( !IsClosed )
        {
            _work.Dispose();
        }

        base.Dispose( disposing );
    }
}
