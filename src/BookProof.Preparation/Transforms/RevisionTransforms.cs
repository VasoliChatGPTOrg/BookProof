using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Preparation;

/// <summary>What every previewed transform of the Revision shares: its sources and the apply of what a preview accepts.</summary>
internal static class RevisionTransforms
{
    /// <summary>Every content document of a staged book as a transform source.</summary>
    internal static TransformSource[] ContentSources( Book staged, string? navigationPath = null ) =>
    [
        .. staged.AllDocuments.Select( document => new TransformSource( document.Path, document.Serialize() )
        {
            IsNavigationDocument = document.Path == navigationPath
        } )
    ];

    /// <summary>Writes what a preview of the session accepts as one undoable step; a preview of another session is refused.</summary>
    internal static async Task<ImmutableArray<SourceFileTransformation>> ApplyAcceptedAsync( EditingSession session, ITransformPreview preview, IEnumerable<int>? accepted,
        CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( preview );
        if ( !ReferenceEquals( preview.Owner, session ) )
        {
            throw new BookOperationRefusedException( ProjectsErrors.SourceTransformationChanged );
        }

        int[]? numbers = accepted is null ? null : [ .. accepted ];
        // A worker that finishes before the await must not commit within the dispatcher turn that started it. The await yields,
        // so a plan replaced or a request canceled after the command started always retires this commit (#640).
        var files = await Task.Run( () => numbers is null ? preview.AcceptAll( ct ) : preview.Accept( numbers, ct ), ct )
            .ConfigureAwait( ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding );
        ct.ThrowIfCancellationRequested();
        if ( files.IsEmpty )
            return [];
        var navigation = preview switch
        {
            HtmlTransformPreview html => html.Navigation,
            AutomationPreview automation => automation.NavigationFor( numbers ),
            _ => null
        };
        await session.ApplySourceTransformationsAsync( files, navigation is null ? null : staged => navigation.RequireCurrent( staged, files, ct ), ct: ct );
        return files;
    }
}
