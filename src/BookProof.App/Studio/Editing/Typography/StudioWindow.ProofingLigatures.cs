using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Proofing;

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
        var accepted = await new ScopedLigaturesDialog( request.Label, previews ).ShowDialog<SourceFileTransformation[]?>( this );
        if ( accepted is not { Length: > 0 } )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        await request.Session.ApplySourceTransformationsAsync( accepted, work.Token );
        await RefreshAfterDraftEditAsync();
        GlobalStatus.Text = UiText.Format( FormattingText.TypographyApplied, accepted.Sum( file => file.Stages.Sum( preview => preview.Changes.Count ) ) );
        return;

        bool Current() => work.IsCurrent && CurrentProofingScope( request );
    } );

    private sealed record ProofingScope( EditingSession Session, Book Book, long Version, ProofingScopeKind Kind, string? Path,
        ContentSelection? Selection, ScopedProofingSource[] Sources, string Label )
    {
        internal ProofingScan Scan => new( Sources, Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value );
    }

    private ProofingScope CaptureProofingScope()
    {
        var session = Session;
        var book = session.Project.After!;
        var scope = CurrentProofingScopeKind;
        var path = State.ActivePath;
        var selection = scope == ProofingScopeKind.Selection ? CaptureContentSelection() : null;
        var sources = CaptureRevisionTextSources( book, scope == ProofingScopeKind.Book ? null : path )
            .Select( source => new ScopedProofingSource( source.Path,
                source.Text,
                selection?.Range.Anchor ?? 0,
                selection?.Range.Active ?? source.Text.Length,
                [ .. State.ProofingExclusions.Where( exclusion => exclusion.Path == source.Path ) ] ) )
            .ToArray();
        var label = scope switch
        {
            ProofingScopeKind.Section => UiText.RibbonCurrentSection,
            ProofingScopeKind.Selection => FormattingText.OptimizationSelection,
            _ => UiText.RibbonEntireBook
        };
        return new( session, book, session.ChangeVersion, scope, path, selection, sources, label );
    }

    private bool CurrentProofingScope( ProofingScope request ) =>
        !_closed && ReferenceEquals( request.Session, Session ) && ReferenceEquals( request.Book, request.Session.Project.After ) &&
        request.Version == request.Session.ChangeVersion && request.Kind == CurrentProofingScopeKind &&
        ( request.Kind == ProofingScopeKind.Book || request.Path == State.ActivePath && ContentEditingUnavailable() is null ) &&
        ( request.Selection is null || CurrentContentSelection( request.Selection ) );
}
