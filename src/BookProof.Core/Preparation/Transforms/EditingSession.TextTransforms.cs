namespace Vipl.BookProof.Core;

/// <summary>Ordered text transform rules over the Revision: a dry run that changes nothing, then an explicit apply of chosen changes.</summary>
public sealed partial class EditingSession
{
    /// <summary>
    /// Runs the enabled rules over copies of every content document of the Revision as it stands with its valid drafts;
    /// the Revision, its drafts and the history are left as they were.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">No Revision is open, a draft is invalid or conflicts, or a rule cannot run.</exception>
    public async Task<TextTransformPreview> PreviewTextTransformsAsync( TransformRuleSet rules, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( rules );
        return await PreviewRevisionTransformsAsync( staged => TransformPipeline.Run( rules, ContentSources( staged ), this, ct ), ct );
    }

    /// <summary>
    /// Writes the accepted changes of a preview, or all of them, as one undoable step. The preview must come from this
    /// session, and every document it changes must still read as it did, or nothing is written.
    /// </summary>
    /// <returns>The documents written, with their source before and after.</returns>
    /// <exception cref="BookOperationRefusedException">The preview is out of date or from another session, or an accepted change needs one left out.</exception>
    public async Task<ImmutableArray<SourceFileTransformation>> ApplyTextTransformsAsync( TextTransformPreview preview, IEnumerable<int>? accepted = null,
        CancellationToken ct = default )
    {
        return await ApplyAcceptedTransformsAsync( preview, accepted, ct );
    }

    /// <summary>Every content document of a staged book as a transform source.</summary>
    private static TransformSource[] ContentSources( Book staged, string? navigationPath = null ) =>
    [
        .. staged.AllDocuments.Select( document => new TransformSource( document.Path, document.Serialize() )
        {
            IsNavigationDocument = document.Path == navigationPath
        } )
    ];

    /// <summary>Runs a dry run over a private copy of the Revision as it stands with its valid drafts.</summary>
    private async Task<TPreview> PreviewRevisionTransformsAsync<TPreview>( Func<Book, TPreview> run, CancellationToken ct )
    {
        var book = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst );
        var drafts = CaptureRevisionDrafts( book );
        var snapshot = BookSnapshot.Capture( book, ct );
        var profile = Project.Profile;
        var preview = await Task.Run( async () => run( await StageRevisionDraftsAsync( snapshot, drafts, profile, ct ).ConfigureAwait( false ) ), ct );
        ct.ThrowIfCancellationRequested();
        return preview;
    }

    /// <summary>Writes what a preview of this session accepts as one undoable step; a preview of another session is refused.</summary>
    private async Task<ImmutableArray<SourceFileTransformation>> ApplyAcceptedTransformsAsync( ITransformPreview preview, IEnumerable<int>? accepted, CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( preview );
        if ( !ReferenceEquals( preview.Owner, this ) )
        {
            throw new BookOperationRefusedException( ErrorText.SourceTransformationChanged );
        }

        int[]? numbers = accepted is null ? null : [ .. accepted ];
        var files = await Task.Run( () => numbers is null ? preview.AcceptAll( ct ) : preview.Accept( numbers, ct ), ct );
        ct.ThrowIfCancellationRequested();
        if ( files.IsEmpty )
            return [];
        var navigation = preview switch
        {
            HtmlTransformPreview html => html.Navigation,
            AutomationPreview automation => automation.NavigationFor( numbers ),
            _ => null
        };
        await ApplySourceTransformationsAsync( files, navigation is null ? null : staged => navigation.RequireCurrent( staged, files, ct ), ct );
        return files;
    }
}
