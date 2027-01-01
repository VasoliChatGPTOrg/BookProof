using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.Shell.Status;
using Vipl.BookProof.Shell.Themes;

namespace Vipl.BookProof.Shell;

/// <summary>Each document view owns the lifetime of its workspace transitions.</summary>
public sealed class ShellModule : IBookProofModule, ILocalizedModule, IStyledModule, IStudioCommandModule
{
    public const string AssistantPrivacy = "assistant-privacy";

    public ModuleDescriptor Descriptor { get; } = new( new( "shell" ) );

    public IEnumerable<CommandDefinition> Definitions => AppearanceCommands.Definitions()
        .Append( new CommandDefinition( AssistantPrivacy, ShellText.AssistantPrivacy, ShellText.Settings, RefreshOnContentChange: true ) );

    public IEnumerable<( StudioCommandSurface Surface, string Id )> Placements => [];

    public ResourceManager Texts => ShellText.Resources;

    public Styles CreateStyles() => new ShellLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<PanelDefinition>( new PanelDefinition<PanelHost<INameScope, Button>, Control>( "history", () => ShellText.History, HistoryPanel.Create ) );
        ShellMenu.Register( services );
        services.AddScoped<ISessionParticipant<EditingSession>, ShellSession>();
        services.AddSingleton( provider => new InterfaceLanguageSetting( provider.GetRequiredService<IWorkspacePreferences>().PathFor( "interface-language.json" ) ) );
        services.AddSingleton( provider => new RecentWorkspaceFiles( provider.GetRequiredService<IWorkspacePreferences>().PathFor( "recent-files.json" ) ) );
        services.AddSingleton( provider => new NamedLayoutStore( provider.GetRequiredService<IWorkspacePreferences>().PathFor( "layouts.json" ) ) );
        services.AddSingleton( provider => new CustomWorkspaceStore( provider.GetRequiredService<IWorkspacePreferences>().PathFor( "workspaces.json" ) ) );
        DocumentStatusFields.Register( services );
    }
}
