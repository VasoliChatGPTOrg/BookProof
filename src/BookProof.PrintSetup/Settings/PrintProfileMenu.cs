namespace Vipl.BookProof.PrintSetup;

/// <summary>Reads the current presets and localized actions each time the print profile menu opens.</summary>
public sealed class PrintProfileMenu( Func<ImmutableArray<PrintProfile>> profiles, Action<PrintProfile> usePreset, Action import, Action importMetadata, Action embedCover )
{
    public IReadOnlyList<( string Label, Action Run )> Choices() =>
    [
        .. profiles().Select( preset => ( preset.Name, ( Action ) ( () => usePreset( preset ) ) ) ),
        ( PrintSetupText.PrintProfileImport, import ),
        ( PrintSetupText.PrintProfileImportMetadata, importMetadata ),
        ( PrintSetupText.PrintProfileEmbedCover, embedCover )
    ];

    public void ShowAt( Control anchor )
    {
        var menu = new MenuFlyout();
        foreach ( var ( label, run ) in Choices() )
        {
            var item = new MenuItem
            {
                Header = label
            };
            item.Click += ( _, _ ) => run();
            menu.Items.Add( item );
        }

        menu.ShowAt( anchor );
    }
}
