using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task PreviewProofingLigaturesAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( ProofingScanCommands.Ligatures ) )
            return;
        var request = CaptureProofingScope();
        var scan = request.Scan;
        var previews = await Task.Run( () => scan.PreviewLigatures( work.Token ), work.Token );
        if ( !Current() )
            return;
        var accepted = await DialogViewWindow.ShowAsync<SourceFileTransformation[]?>( this, new ScopedLigaturesDialog( request.Label, previews ) );
        if ( accepted is not { Length: > 0 } )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = FormattingText.TypographyContextChanged;
            return;
        }
        await request.Session.ApplySourceTransformationsAsync( accepted, work.Token );
        await RefreshAfterDraftEditAsync();
        GlobalStatus.Text = UiText.Format( FormattingText.TypographyApplied, accepted.Sum( file => file.Stages.Sum( preview => preview.Changes.Count ) ) );
        return;

        bool Current() => work.IsCurrent && CurrentProofingScope( request );
    } );

    private ProofingScope CaptureProofingScope() => _proofingScopes.Capture( Session,
        () =>
    {
        var selection = Selections.Capture();
        return new( selection.Range.Anchor, selection.Range.Active, () => ContentEdits.IsCurrent( selection ) );
    },
        Selections.ReadRevision );

    private bool CurrentProofingScope( ProofingScope request ) => !_closed && _proofingScopes.IsCurrent( request, Session, ContentEditingUnavailable );
}
