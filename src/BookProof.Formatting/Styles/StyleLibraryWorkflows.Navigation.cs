using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

public sealed partial class StyleLibraryWorkflows
{
    public Task ShowUsageAsync() => OpenUseAsync( false );

    public Task FindInstancesAsync() => OpenUseAsync( true );

    private async Task OpenUseAsync( bool selectedOnly )
    {
        var target = _targets.Capture();
        var selectedId = host.SelectedStyleId;
        var sources = new NavigationSources( target );
        var usage = StyleUsage.Locate( target.Book, BookStyles.Catalog( target.Book ), sources.Read );
        string? title = null;
        if ( selectedOnly )
        {
            var selected = usage.FirstOrDefault( entry => entry.Style.Id == selectedId )
                ?? throw new BookOperationRefusedException( StyleEngineErrors.TheNamedStyleNoLongerExists );
            usage = [ selected ];
            title = ControlsText.Format( FormattingText.StyleInstancesTitle, BookStyles.DisplayName( selected.Style ) );
        }
        var use = await dialogs.UsageAsync( title, usage, selectedId );
        if ( use is null )
            return;
        await OpenLocationAsync( sources, new( use.Path, use.SourceOffset, use.BlockIndex ),
            ControlsText.Format( FormattingText.StyleUseOpened, use.Path, use.BlockIndex + 1 ) );
    }

    public async Task ShowInventoryAsync()
    {
        var target = _targets.Capture();
        var book = target.Book;
        var selected = BookStyles.Catalog( book ).FirstOrDefault( style => style.Id == host.SelectedStyleId )?.ClassName;
        var sources = new NavigationSources( target );
        var choice = await dialogs.InventoryAsync( new( StyleInventory.Read( book, sources.Read ), name => StyleInventory.Effect( book, name, sources.Read ), selected ) );
        if ( choice is not null )
        {
            await OpenLocationAsync( sources, choice, ControlsText.Format( FormattingText.StyleInventoryOpened, choice.Resource ) );
        }
    }

    private async Task OpenLocationAsync( NavigationSources sources, StyleInventoryChoice choice, string status )
    {
        if ( !sources.IsCurrent( host, choice.Resource ) )
        {
            host.Report( FormattingText.StyleUsageContextChanged );
            return;
        }
        await host.NavigateAsync( new DocumentLocation( BookSide.Revision, choice.Resource )
        {
            SourceOffset = choice.SourceOffset,
            BlockIndex = choice.BlockIndex
        } );
        host.Report( status );
    }

    /// <summary>Keep offsets tied to the exact document or stylesheet read, allowing unrelated drafts to change.</summary>
    private sealed class NavigationSources( StyleTarget target )
    {
        private readonly Dictionary<string, string> _sources = new( StringComparer.Ordinal );

        public string Read( string path ) => _sources.TryGetValue( path, out var known ) ? known : _sources[ path ] = Live( path );

        public bool IsCurrent( IStyleLibraryHost workspace, string path ) =>
            !workspace.Closed && ReferenceEquals( workspace.Session, target.Session ) && ReferenceEquals( target.Book, target.Session.Project.After )
            && _sources.TryGetValue( path, out var source ) && target.Book.Resources.ContainsKey( path )
            && target.Session.FindBuffer( BookSide.Revision, path ) is not { Error: not null } && source == Live( path );

        private string Live( string path ) => target.Session.FindBuffer( BookSide.Revision, path )?.ValidPreview
            ?? ( target.Book.FindDocument( path ) is null ? target.Book.GetResourceSource( path ) : target.Book.GetDocumentSource( path ) );
    }
}
