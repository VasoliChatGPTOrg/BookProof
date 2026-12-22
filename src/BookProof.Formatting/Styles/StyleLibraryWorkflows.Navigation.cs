using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

public sealed partial class StyleLibraryWorkflows
{
    /// <summary>Lists the uses of every style; the chosen use opens in the editor.</summary>
    public Task ShowUsageAsync() => ShowUsesAsync( null );

    /// <summary>Lists the uses of one style; the chosen use opens in the editor.</summary>
    public Task FindInstancesAsync( string id ) => ShowUsesAsync( id );

    private async Task ShowUsesAsync( string? id )
    {
        var target = _targets.Capture();
        var sources = new StyleSources( target.Session, target.Book );
        var usage = StyleUsage.Locate( target.Book, sources.Catalog, sources.Read );
        string? title = null;
        if ( id is not null )
        {
            var selected = usage.FirstOrDefault( entry => entry.Style.Id == id )
                ?? throw new BookOperationRefusedException( StyleEngineErrors.TheNamedStyleNoLongerExists );
            usage = [ selected ];
            title = ControlsText.Format( FormattingText.StyleInstancesTitle, BookStyles.DisplayName( selected.Style ) );
        }
        var use = await dialogs.UsageAsync( title, usage, id ?? host.SelectedStyleId );
        if ( use is null )
            return;
        await OpenAsync( sources, use.Location, ControlsText.Format( FormattingText.StyleUseOpened, use.Path, use.BlockIndex + 1 ), FormattingText.StyleUsageContextChanged );
    }

    /// <summary>
    /// Opens a place found in <paramref name="sources"/> and reports <paramref name="opened"/>. A place whose source has
    /// changed since or has an error stays closed and <paramref name="refused"/> says why.
    /// </summary>
    public async Task OpenAsync( StyleSources sources, DocumentLocation location, string opened, string refused )
    {
        ArgumentNullException.ThrowIfNull( sources );
        ArgumentNullException.ThrowIfNull( location );
        if ( !sources.IsCurrent( host, location.Path ) )
        {
            host.Report( refused );
            return;
        }
        await host.NavigateAsync( location );
        host.Report( opened );
    }
}
