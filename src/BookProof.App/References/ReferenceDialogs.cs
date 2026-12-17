using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.References;

internal abstract class ReferenceDialogPresenter
{
    public string Title( string key ) => UiText.Lookup( key );

    public Task<TResult> ShowAsync<TResult>( Window owner, DialogView view ) => DialogViewWindow.ShowAsync<TResult>( owner, view );
}

internal sealed class ReferenceDialogs( IWorkspaceStorage storage ) : ReferenceDialogPresenter, IReferenceDialogs<Window>
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton<IReferenceDialogs<Window>, ReferenceDialogs>();
    }

    private const string CitationStylePattern = "*.csl";

    /// <summary>The bytes of a CSL file picked from the dialog, within the resource size limit; null when the reader cancels.</summary>
    public async Task<ImmutableArray<byte>?> ReadCitationStyleFileAsync( Visual owner, CancellationToken ct )
    {
        if ( TopLevel.GetTopLevel( owner ) is not { } top
            || await storage.PickAsync( top.StorageProvider, ReferenceUiText.CitationStyleImport, [ CitationStylePattern ] ) is not { } path )
            return null;
        return await storage.ReadResourceAsync( path, ct );
    }
}
