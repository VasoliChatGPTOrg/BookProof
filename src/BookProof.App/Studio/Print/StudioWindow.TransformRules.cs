namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string TextRulesCommand = "print-text-rules";
    private const string AddTextRuleCommand = "print-add-rule";

    /// <summary>
    /// The text transform rules of this window. The editor starts from them and updates them when the user confirms
    /// a review for the current revision, even if a changed draft prevents applying it. They are not persisted yet.
    /// </summary>
    internal TransformRuleSet TransformRules { get; private set; } = TransformRuleSet.Empty;

    private void RegisterTransformRuleCommands()
    {
        _commandRouter.Register( TextRulesCommand, () => EditTransformRulesAsync( TextRulesCommand, false ), RevisionUnavailable );
        _commandRouter.Register( AddTextRuleCommand, () => EditTransformRulesAsync( AddTextRuleCommand, true ), RevisionUnavailable );
    }

    /// <summary>
    /// Opens the transform rule editor (#454) over the Revision. Its dry runs read copies of the Revision with its valid drafts
    /// and change nothing; the accepted changes it returns are written as one undoable step only if every document they
    /// change still reads as it did in the dry run, so a draft or document changed meanwhile refuses them unwritten.
    /// </summary>
    private Task EditTransformRulesAsync( string command, bool addRule ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( command ) )
            return;
        var session = Session;
        var book = session.Project.After!;
        var request = new TransformRulesRequest( TransformRules, addRule, [ .. book.AllDocuments.Select( document => document.Path ) ],
            ( rules, ct ) => session.PreviewTextTransformsAsync( rules, ct ) );
        if ( await Dialogs.TransformRulesAsync( this, request ) is not { } choice )
            return;
        if ( !work.IsCurrent || _closed || !ReferenceEquals( session, Session ) || !ReferenceEquals( book, session.Project.After ) )
        {
            GlobalStatus.Text = Core.Localization.ErrorText.SourceTransformationChanged;
            return;
        }

        TransformRules = choice.Rules;
        try
        {
            var written = await session.ApplyTextTransformsAsync( choice.Changes.Preview, choice.Changes.Accepted, work.Token );
            if ( written.IsEmpty )
            {
                GlobalStatus.Text = UiText.TransformRulesNothingWritten;
                return;
            }

            await RefreshLiveAsync( false );
            GlobalStatus.Text = UiText.Format( UiText.TransformRulesApplied, choice.Changes.Accepted.Count, written.Length );
        }
        catch ( BookOperationRefusedException refused )
        {
            GlobalStatus.Text = refused.Message;
        }
    } );
}
