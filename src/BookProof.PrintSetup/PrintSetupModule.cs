using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.PrintSetup.Themes;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.PrintSetup;

/// <summary>The print controls, their captions and their layout are available with or without a print engine or workspace.</summary>
public sealed class PrintSetupModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "print-setup" ) );

    public ResourceManager Texts => PrintSetupText.Resources;

    public Styles CreateStyles() => new PrintSetupLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton( provider => new PrintProfileStore( PreferencePath( provider, PrintProfileStore.SettingsFileName ) ) );
        services.AddSingleton( provider => new PaperFavorites( PreferencePath( provider, PaperFavorites.SettingsFileName ) ) );
    }

    private static string PreferencePath( IServiceProvider provider, string fileName )
    {
        var settings = provider.GetRequiredService<IWorkspacePreferences>();
        return Path.Combine( Path.GetDirectoryName( settings.SettingsPath )!, fileName );
    }
}
