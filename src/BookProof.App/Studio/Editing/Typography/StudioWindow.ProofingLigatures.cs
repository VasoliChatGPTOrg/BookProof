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

    private ProofingScope CaptureProofingScope()
    {
        var session = Session;
        var book = session.Project.After!;
        var scope = CurrentProofingScopeKind;
        var path = State.ActivePath;
        var selection = scope == ProofingScopeKind.Selection ? Selections.Capture() : null;
        var sources = Selections.ReadRevision( book, scope == ProofingScopeKind.Book ? null : path )
            .Select( source => new ScopedProofingSource( source.Path,
                source.Text,
                selection?.Range.Anchor ?? 0,
                selection?.Range.Active ?? source.Text.Length,
                [ .. State.ProofingExclusions.Where( exclusion => exclusion.Path == source.Path ) ] ) )
            .ToArray();
        var label = scope switch
        {
            ProofingScopeKind.Section => ControlsText.RibbonCurrentSection,
            ProofingScopeKind.Selection => ControlsText.OptimizationSelection,
            _ => ControlsText.RibbonEntireBook
        };
        var selected = selection is null ? null : new ProofingSelection( selection.Range.Anchor, selection.Range.Active, () => ContentEdits.IsCurrent( selection ) );
        return new( session, book, session.ChangeVersion, scope, path, selected, sources, label );
    }

    private bool CurrentProofingScope( ProofingScope request ) =>
        !_closed && request.IsCurrent( Session ) && request.Kind == CurrentProofingScopeKind &&
        ( request.Kind == ProofingScopeKind.Book || request.Path == State.ActivePath && ContentEditingUnavailable() is null ) &&
        request.Selection?.IsCurrent() != false;
}
