using Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the scripted test services and exposes them on the windows the suite opens with them.</summary>
internal static class ScriptedServices
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton<IWorkspaceStorage, ScriptedStorage>();
        services.AddSingleton<IStudioChoices, ScriptedChoices>();
    }

    extension( StudioWindow studio )
    {
        /// <summary>Scripted pickers and writers.</summary>
        internal ScriptedStorage Files => Scripted<ScriptedStorage>( studio.Storage );

        /// <summary>Scripted answers to confirmation prompts.</summary>
        internal ScriptedChoices Answers => Scripted<ScriptedChoices>( studio.Choices );
    }

    private static T Scripted<T>( object service ) where T : class => service as T ?? throw new InvalidOperationException( "Open the window with scripted services." );
}
