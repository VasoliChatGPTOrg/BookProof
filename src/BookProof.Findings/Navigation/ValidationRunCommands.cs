using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Findings.Navigation;

/// <summary>Run controls shared by the Validation and EPUB ribbons. The built-in inspector cannot stand in for EPUBCheck.</summary>
public static class ValidationRunCommands
{
    public const string EpubCheck = "validation-epubcheck";
    public const string CancelValidation = "validation-cancel";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( EpubCheck, "RunEpubCheck", "reviewed" ),
        ( CancelValidation, "CancelRunningValidation", "close" )
    ];

    /// <summary>Resolve availability at invocation. An absent backend always gives a localized refusal.</summary>
    public static ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<bool> running, Action cancel,
        Func<string, string> text, Func<Task>? epubCheck = null ) where T : ICommandDeclaration
    {
        return router.RegisterGroup( () =>
        {
            router.Register( EpubCheck, epubCheck ?? MissingBackend, () => epubCheck is null ? text( "EpubCheckUnavailable" ) : null );
            router.Register( CancelValidation, cancel, CommandExecutionMode.Cancellation, () => running() ? null : text( "NoValidationRunning" ) );
        } );

        Task MissingBackend() => Task.FromException( new InvalidOperationException( text( "EpubCheckUnavailable" ) ) );
    }
}
