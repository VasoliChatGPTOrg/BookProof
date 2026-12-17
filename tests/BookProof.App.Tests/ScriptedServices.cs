using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Lexicon;

namespace Vipl.BookProof.App.Tests;

/// <summary>Registers the scripted test services and exposes them on the windows the suite opens with them.</summary>
internal static class ScriptedServices
{
    /// <summary>Registers the scripted services and keeps appearance, interface language and recovery data in <paramref name="directory"/>.</summary>
    internal static void Register( IServiceCollection services, string directory )
    {
        services.AddSingleton( new StudioAppearance( Path.Combine( directory, "appearance.json" ) ) );
        services.AddSingleton( new InterfaceLanguageSetting( Path.Combine( directory, "interface-language.json" ) ) );
        services.AddSingleton( new RecoveryLocation( Path.Combine( directory, "recovery" ) ) );
        // #585: each window keeps its own rules library, so rules one test keeps never become another test's starting rules.
        services.AddSingleton( new RuleLibraryStore( Path.Combine( directory, "rules", Guid.NewGuid().ToString( "N" ) + ".json" ) ) );
        services.AddSingleton<IWorkspaceStorage, ScriptedStorage>();
        services.AddSingleton<IStudioChoices, ScriptedChoices>();
        services.AddSingleton<ScriptedDialogs>();
        services.AddSingleton<IStudioDialogs>( provider => provider.GetRequiredService<ScriptedDialogs>() );
        services.AddSingleton<IReferenceDialogs<Window>>( provider => provider.GetRequiredService<ScriptedDialogs>() );
        services.AddSingleton<IDictionaryLookupDialogs>( provider => provider.GetRequiredService<ScriptedDialogs>() );
        services.AddSingleton<IWorkspaceClipboard, ScriptedClipboard>();
        services.AddSingleton<IExternalLinks, ScriptedLinks>();
        services.AddSingleton( ZoteroModule.Desktop( Path.Combine( directory, ZoteroPreferenceJson.DesktopSettingsFile ), () => new( new ScriptedZotero() ) ) );
        services.AddSingleton<ICredentialStore>( _ => ScriptedZoteroWeb.Credentials = new() );
        services.AddSingleton( provider => ZoteroModule.Web( provider.GetRequiredService<ICredentialStore>(), Path.Combine( directory, ZoteroPreferenceJson.WebSettingsFile ),
            () => new( new ScriptedZoteroWeb() ) ) );
    }

    extension( StudioWindow studio )
    {
        /// <summary>Scripted pickers and writers.</summary>
        internal ScriptedStorage Files => Scripted<ScriptedStorage>( studio.Storage );

        /// <summary>Scripted answers to confirmation prompts.</summary>
        internal ScriptedChoices Answers => Scripted<ScriptedChoices>( studio.Choices );

        /// <summary>The addresses the window asked the system to open.</summary>
        internal ScriptedLinks Links => Scripted<ScriptedLinks>( studio.ExternalLinks );

        /// <summary>Scripted results of source, view, style and PDF editors.</summary>
        internal ScriptedDialogs DialogAnswers => Scripted<ScriptedDialogs>( studio.Dialogs );
    }

    private static T Scripted<T>( object service ) where T : class => service as T ?? throw new InvalidOperationException( "Open the window with scripted services." );
}
