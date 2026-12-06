using System.Collections.ObjectModel;

namespace Vipl.BookProof.App.Dialogs.Preparation;

/// <summary>
/// Reviews one preparation of the Revision whose changes are independent, such as text normalization (#451) or OCR
/// heuristics (#452): its options on the left with the places the last preview left as written, and the shared review of
/// the proposed changes on the right. A preview reads copies of the Revision, Cancel keeps nothing, and Apply returns the
/// accepted changes of a preview made with the options shown, which the owner writes as one undoable step.
/// </summary>
internal abstract class PreparationReviewDialog<TOptions, TFinding> : TransformReviewDialog<PreparationSelection<TOptions, TFinding>>
    where TOptions : notnull
{
    /// <summary>The characters of source shown on each side of a compared change.</summary>
    private const int CompareContextCharacters = 160;

    private readonly Func<TOptions, CancellationToken, Task<PreparationPreview<TOptions, TFinding>>> _preview;
    private readonly ObservableCollection<string> _noteRows = [];
    private readonly ListBox _notes = new()
    {
        Classes = { "studio-preparation-notes" },
        // A kept place states its reason in full, so its row wraps instead of running past the list.
        ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>( ( row, _ ) => new TextBlock
        {
            Text = row,
            TextWrapping = TextWrapping.Wrap
        } )
    };

    /// <param name="preview">Runs the preparation with the given options over copies of the Revision and changes nothing.</param>
    protected PreparationReviewDialog( Func<TOptions, CancellationToken, Task<PreparationPreview<TOptions, TFinding>>> preview )
    {
        _preview = preview;
        Classes.Add( "studio-transform-rules-dialog" );
        _notes.ItemsSource = _noteRows;
        ScrollViewer.SetHorizontalScrollBarVisibility( _notes, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled );
        Register( "PreparationNotes", _notes, UiText.PreparationNotes );
    }

    /// <summary>The options as the dialog's fields state them now.</summary>
    protected abstract TOptions Options { get; }

    /// <summary>What kind of change a proposal is, such as its rule or its normalization, for its row.</summary>
    protected abstract string ChangeKind( PreparationChange<TFinding> change );

    /// <summary>What the review says about a compared change beyond its number, document and state: its warning or its evidence.</summary>
    protected abstract string ChangeDetail( PreparationChange<TFinding> change );

    private PreparationPreview<TOptions, TFinding> Preview => Selection!.Preview;

    /// <summary>The kept preview while it was made with the options shown, else null.</summary>
    protected PreparationPreview<TOptions, TFinding>? CurrentPreview => Selection is not null && PreviewCurrent ? Preview : null;

    protected override bool PreviewCurrent => EqualityComparer<TOptions>.Default.Equals( Preview.Options, Options );

    protected override string Summary => UiText.Format( UiText.PreparationSummary, Preview.Changes.Length, Preview.ChangedDocuments, Preview.Notes.Length );

    protected override string PreviewLabel => UiText.PreparationPreview;

    protected override string PreviewRequired => UiText.PreparationPreviewRequired;

    protected override string PreviewRunning => UiText.PreparationPreviewRunning;

    protected override string PreviewStale => UiText.PreparationPreviewStale;

    protected override async Task<PreparationSelection<TOptions, TFinding>> PreviewAsync( CancellationToken ct ) =>
        PreparationSelection<TOptions, TFinding>.All( await _preview( Options, ct ).ConfigureAwait(false) );

    protected override void PreviewEnded() => ShowPreviewDetails();

    /// <summary>
    /// Lays the dialog out once the kind's own fields exist: its options above the places left as written on the left, and
    /// the review on the right.
    /// </summary>
    protected void Compose( string title, string help, params Control[] fields )
    {
        Title = title;
        var options = new Grid
        {
            RowDefinitions = new( "Auto,Auto,*" ),
            Classes = { "studio-transform-rules-panel" }
        };
        options.Children.Add( FormFields( fields ) );
        Place( options, Text( UiText.PreparationNotes, "muted" ), 1 );
        Place( options, _notes, 2 );
        var body = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            Classes = { "studio-transform-rules-body" }
        };
        body.Children.Add( options );
        Place( body, Review(), 0, 1 );
        Content = PreviewForm( [ DialogTitle( title ), WrappedText( help ) ], ApplyButton, body );
        ShowReview();
    }

    /// <summary>Marks the kept preview stale, or current again, once an option changed; its places left as written follow it.</summary>
    protected void OptionsChanged()
    {
        ShowPreviewDetails();
        ShowReview();
    }

    /// <summary>
    /// Shows what the current preview found beside its changes, or nothing while it is stale: the places it left as written,
    /// and in a kind that extends it, what else the kind reports.
    /// </summary>
    protected virtual void ShowPreviewDetails()
    {
        _noteRows.Clear();
        if ( CurrentPreview is not { } preview )
            return;
        foreach ( var note in preview.Notes )
        {
            // A note about a whole document, such as one that cannot be read, has no text of its own to quote.
            _noteRows.Add( note.Text.Length == 0
                ? UiText.Format( UiText.PreparationDocumentNoteRow, note.Path, note.Reason )
                : UiText.Format( UiText.PreparationNoteRow, note.Path, Visible( note.Text ), note.Reason ) );
        }
    }

    protected override string ChangeCaption( int number )
    {
        var change = Preview.Changes[ number - 1 ];
        return UiText.Format( Selection!.IsAccepted( number ) ? UiText.TransformChangeAccepted : UiText.TransformChangeRejected,
            number,
            ChangeKind( change ),
            change.Path,
            Visible( change.Before ),
            Visible( change.After ) );
    }

    protected override TextTransformComparison Comparison( int number ) => Selection!.Compare( number, CompareContextCharacters );

    protected override string CompareNote( int number, TextTransformComparison comparison )
    {
        var change = Preview.Changes[ number - 1 ];
        var state = comparison.Accepted ? UiText.TransformChangeStateAccepted : UiText.TransformChangeStateRejected;
        return UiText.Format( UiText.PreparationCompareChange, number, ChangeKind( change ), change.Path, state, ChangeDetail( change ) );
    }

    protected override object Choice() => Selection!;
}
