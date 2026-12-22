using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Shell.Ribbon;

/// <summary>Connects the full edition's command inventory and localized diagnostics to the shared renderer.</summary>
internal static class RibbonHost
{
    internal static RibbonCatalog Catalog { get; } = new( UiText.Lookup,
        () => StudioCommandCatalog.Definitions.Select( command => command.Id ).ToHashSet( StringComparer.Ordinal ),
        tab => UiText.Format( UiText.InvalidRibbonRegistration, tab ),
        id => UiText.Format( UiText.InvalidMenuRegistration, id ),
        id => UiText.Format( UiText.InvalidPanelRegistration, id ) );

    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( Catalog );
        services.AddSingleton( new ApplicationMenuSection( "workspace", 50, () => ShellText.Workspace ) );
        Catalog.RegisterStudioPages( services );
    }
}
