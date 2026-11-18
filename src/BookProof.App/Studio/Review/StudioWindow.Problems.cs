namespace BookProof.App;

public sealed partial class StudioWindow
{
    private ProblemsPanel _problems = null!;

    internal Task ProblemNavigationTask { get; private set; } = Task.CompletedTask;

    private Control BuildProblems() => _problems = new( _names, Glyph, row => ProblemNavigationTask = NavigateProblemAsync( row ) );

    internal async Task NavigateProblemAsync( InspectionRow row )
    {
        if ( FileWriteInProgress || _closed )
            return;
        var session = Session;
        try
        {
            if ( !_analysis.Validation.Issues.Any( current => ReferenceEquals( current, row ) ) || !ReferenceEquals( _analysis.Validation.Revision, Session.Project.After ) || !ReferenceEquals( _analysis.Validation.Original, Session.Project.Before ) || _analysis.Validation.Profile != ValidationProfileKey() )
            {
                GlobalStatus.Text = UiText.ValidationProblemIsStaleRunValidationAndSelectThe;
                return;
            }
            if ( row.Source is not { } source )
            {
                GlobalStatus.Text = UiText.ThisIsABookWideFindingWithoutOneSource;
                return;
            }
            var book = Session.BookFor( source.Side );
            var document = book?.AllDocuments.FirstOrDefault( d => d.Path == source.Path );
            var currentSource = document?.Serialize() ?? ( book?.Resources.TryGetValue( source.Path, out var bytes ) == true ? Book.Decode( bytes ) : null );
            if ( currentSource != source.Text )
            {
                GlobalStatus.Text = UiText.ValidationSourceChangedRunValidationBeforeNavigatingThisFinding;
                return;
            }
            var buffer = Session.Open( source.Side, source.Path );
            if ( buffer.Draft != source.Text )
            {
                GlobalStatus.Text = UiText.ThisFindingDescribesCommittedContentItsSourceHasA;
                return;
            }
            State.ViewFor( source.Side, source.Path ).Editor = EditorView.Code;
            await OpenExplorerLocationAsync( new DocumentLocation( source.Side, source.Path )
            {
                SourceOffset = source.Offset ?? 0
            } );
            if ( _closed || !ReferenceEquals( session, Session ) || !ReferenceEquals( book, Session.BookFor( source.Side ) ) || buffer.Draft != source.Text || !Views[ source.Side ].Editors.TryGetValue( source.Path, out var editor ) )
                return;
            var offset = source.Offset ?? 0;
            editor.Select( offset, source.Length );
            editor.CaretOffset = offset + source.Length;
            editor.TextArea.Focus();
            RevealCodeCaret( source.Side, editor );
            GlobalStatus.Text = source.Location + ( source.Offset.HasValue ? " · checked source selected" : " · resource opened; no exact range reported" );
        }
        catch ( Exception ex )
        {
            GlobalStatus.Text = UiText.Format( UiText.CouldNotOpenValidationProblemMessage, ex.Message );
        }
    }
}
