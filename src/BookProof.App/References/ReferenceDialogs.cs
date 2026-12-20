using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.References;

/// <summary>Shows the reference and Zotero dialog views over the desktop window.</summary>
internal abstract class ReferenceDialogPresenter : IDialogPresenter<Window>
{
    public Task<TResult> ShowAsync<TResult>( Window owner, DialogView view ) => DialogViewWindow.ShowAsync<TResult>( owner, view );
}

internal sealed class ReferenceDialogs( IWorkspaceStorage storage ) : ReferenceDialogPresenter, IReferenceDialogs<Window>
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton<IReferenceDialogs<Window>, ReferenceDialogs>();
    }

    private const string CitationStylePattern = "*.csl";

    public string Title( string key ) => UiText.Lookup( key );

    /// <summary>The bytes of a CSL file picked from the dialog, within the resource size limit; null when the reader cancels.</summary>
    public async Task<ImmutableArray<byte>?> ReadCitationStyleFileAsync( Visual owner, CancellationToken ct )
    {
        if ( TopLevel.GetTopLevel( owner ) is not { } top
            || await storage.PickAsync( top.StorageProvider, ReferenceUiText.CitationStyleImport, [ CitationStylePattern ] ) is not { } path )
            return null;
        return await storage.ReadResourceAsync( path, ct );
    }
}
