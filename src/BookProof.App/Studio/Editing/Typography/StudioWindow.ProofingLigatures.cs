namespace BookProof.App;

public sealed partial class StudioWindow
{
    private string? ProofingLigaturesUnavailable()
    {
        if ( Session.Project.After is not { IsEpub: true } )
            return UiText.OpenARevisionEPUBFirst;
        if ( Session.Buffers.Any( buffer => buffer.Side == BookSide.Revision && buffer.Error is not null ) )
            return UiText.FixTheInvalidSourceDraftBeforeTransformingIt;
        return _proofScope switch
        {
            "proof-scope-selection" => InlineFormattingUnavailable(),
            "proof-scope-section" => ContentEditingUnavailable(),
            _ => null
        };
    }

    private Task PreviewProofingLigaturesAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "cleanup-ligatures" ) )
            return;
        var session = Session;
        var book = session.Project.After!;
        var version = session.ChangeVersion;
        var scope = _proofScope;
        var path = State.ActivePath;
        var selection = scope == "proof-scope-selection" ? CaptureContentSelection() : null;
        var sources = CaptureRevisionTextSources( book, scope == "proof-scope-book" ? null : path );
        var language = book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var previews = await Task.Run( () => sources.ToDictionary( item => item.Path,
            item => SourceTextTransform.PreviewProofingLigatures( item.Text, selection?.Range.Anchor ?? 0,
                selection?.Range.Active ?? item.Text.Length, language, work.Token ),
            StringComparer.Ordinal ),
            work.Token );
        if ( !Current() )
            return;
        var label = scope switch
        {
            "proof-scope-section" => UiText.RibbonCurrentSection,
            "proof-scope-selection" => UiText.OptimizationSelection,
            _ => UiText.RibbonEntireBook
        };
        var accepted = await new ScopedLigaturesDialog( label, previews ).ShowDialog<SourceFileTransformation[]?>( this );
        if ( accepted is not { Length: > 0 } )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        await session.ApplySourceTransformationsAsync( accepted, work.Token );
        await RefreshLiveAsync( false );
        GlobalStatus.Text = UiText.Format( UiText.TypographyApplied, accepted.Sum( file => file.Stages.Sum( preview => preview.Changes.Count ) ) );

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( session, Session ) && ReferenceEquals( book, session.Project.After ) &&
            version == session.ChangeVersion && scope == _proofScope &&
            ( scope == "proof-scope-book" || path == State.ActivePath && ContentEditingUnavailable() is null ) &&
            ( selection is null || CurrentContentSelection( selection ) );
    } );
}
