namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private string? ProofingScopeUnavailable()
    {
        if ( Session.Project.After is not { IsEpub: true } )
            return UiText.OpenARevisionEPUBFirst;
        if ( Session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Error: not null } ) )
            return UiText.FixTheInvalidSourceDraftBeforeTransformingIt;
        return CurrentProofingScopeKind switch
        {
            ProofingScopeKind.Selection => InlineFormattingUnavailable(),
            ProofingScopeKind.Section => ContentEditingUnavailable(),
            _ => null
        };
    }

    private Task PreviewProofingLigaturesAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "cleanup-ligatures" ) )
            return;
        var request = CaptureProofingScope();
        var language = request.Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var previews = await Task.Run( () => request.Sources.ToDictionary( item => item.Path,
                item => SourceTextTransform.PreviewProofingLigatures( item.Text, item.Anchor, item.Active, language, work.Token ),
                StringComparer.Ordinal ),
            work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var accepted = await new ScopedLigaturesDialog( request.Label, previews ).ShowDialog<SourceFileTransformation[]?>( this ).ConfigureAwait(false);
        if ( accepted is not { Length: > 0 } )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        await request.Session.ApplySourceTransformationsAsync( accepted, work.Token ).ConfigureAwait(false);
        await RefreshLiveAsync( false ).ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.TypographyApplied, accepted.Sum( file => file.Stages.Sum( preview => preview.Changes.Count ) ) );
        return;

        bool Current() => work.IsCurrent && CurrentProofingScope( request );
    } );

    private sealed record ScopedProofingSource( string Path, string Text, int Anchor, int Active, ProofingExclusion[] Exclusions )
    {
        internal IEnumerable<T> Included<T>( IEnumerable<T> findings, Func<T, SourceTextRange> range )
        {
            var active = Exclusions.Where( exclusion => exclusion.MatchesSource( Text ) ).ToArray();
            return active.Length == 0 ? findings : findings.Where( item => !active.Any( exclusion => exclusion.Intersects( range( item ) ) ) );
        }
    }

    private sealed record ProofingScope( EditingSession Session, Book Book, long Version, ProofingScopeKind Kind, string? Path,
        ContentSelection? Selection, ScopedProofingSource[] Sources, string Label );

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
                State.ProofingExclusions.Where( exclusion => exclusion.Path == source.Path ).ToArray() ) )
            .ToArray();
        var label = scope switch
        {
            ProofingScopeKind.Section => UiText.RibbonCurrentSection,
            ProofingScopeKind.Selection => UiText.OptimizationSelection,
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
