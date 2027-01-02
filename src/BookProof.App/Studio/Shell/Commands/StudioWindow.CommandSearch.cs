namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SearchEverywhereWorkflow PlaceSearch => field ??= new( new FindHost( this ),
        _runtime.PlaceSearch.HasPlaces ? _runtime.PlaceSearch.FindAsync : null,
        _runtime.PlaceSearch.Categories )
    {
        CategoryKeyPrefix = ShortcutConvention.Current.MacOS ? ShellText.ShortcutMacOption : ShellText.ShortcutAltPrefix
    };

    internal SearchPalette? ActiveCommandPalette => PlaceSearch.Palette;

    internal IReadOnlyList<CommandMatch> SearchCommandsFor( string query )
    {
        List<CommandDefinition> extra = [ .. DockCommands.Definitions( ToolDock?.PaneIds ?? [], ToolTitle, ShellText.Panels ),
            .. _panelToggles.Aliases( ToolTitle, ShellText.View ),
            .. PrintRibbon.Commands.Values.Select( command => new CommandDefinition( command.Id, command.Title, UiText.PrintCategory, Icon: command.Icon ) ) ];
        if ( Session.Project.After is { } book )
        {
            extra.AddRange( BookStyles.Catalog( book ).SelectMany( NamedStyleCommands ) );
        }

        return [ .. _commandRouter.SearchPlaced( query, extra, Commands, UiText.Ribbon, SearchAlias ).Select( match =>
            match.Id == UniformTypographyCommand ? match with
            {
                Checked = ActiveUniformComparison is not null
            } : match ) ];
    }

    private static string? SearchAlias( string id ) => id switch
    {
        "focus-find" => RibbonText.RibbonSearchPanel,
        "source-find" => RibbonText.RibbonSearch,
        "document-view-preferences" => ShellText.Settings,
        "save-project-as" => UiText.SaveFileTitle,
        "clear-formatting" => RibbonText.RibbonDirectFormatting,
        _ => null
    };
}
