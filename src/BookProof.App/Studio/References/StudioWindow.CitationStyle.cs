using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string CitationStylePattern = "*.csl";

    /// <summary>
    /// Chooses the project's citation style and locale with a preview of the book's citations in reading order. The choice changes only
    /// the project setting, as one Undo step; citation text in the book stays as it is until a refresh command applies a style.
    /// Cancelling, previewing and importing a style file change nothing.
    /// </summary>
    private Task ChooseCitationStyleAsync() => _sourceEdits.RunAsync( async work =>
    {
        var session = Session;
        var library = session.Project.Citations;
        var revision = session.Project.After!;
        var ( bundled, saved, scope ) = await Task.Run( () => ( CitationStyleCatalog.Bundled, CitationStyleCatalog.Resolve( library, work.Token ),
            CitationScope.Collect( library, revision, work.Token ) ), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;

        var dialog = new CitationStyleDialog( bundled, saved, library.StyleLocale, scope.Occurrences.Length, scope.Unresolved,
            ( choice, ct ) => CitationScope.Preview( scope, library, choice, ct ), ReadCitationStyleFileAsync );
        if ( await dialog.ShowDialog<CitationStyleChoice?>( this ).ConfigureAwait(false) is not { } chosen || !Current() )
            return;

        session.ChangeCitations( library, CitationStyleCatalog.Choose( library, chosen ) );
        GlobalStatus.Text = UiText.Format( UiText.CitationStyleChanged, chosen.Option.Title );
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session );
    } );

    /// <summary>The bytes of a CSL file picked from the dialog, within the resource size limit; null when the reader cancels.</summary>
    private async Task<ImmutableArray<byte>?> ReadCitationStyleFileAsync( Window owner, CancellationToken ct )
    {
        if ( TopLevel.GetTopLevel( owner ) is not { } top
            || await Storage.PickAsync( top.StorageProvider, UiText.CitationStyleImport, [ CitationStylePattern ] ).ConfigureAwait(false) is not { } path )
            return null;
        return await Storage.ReadResourceAsync( path, ct ).ConfigureAwait(false);
    }
}
