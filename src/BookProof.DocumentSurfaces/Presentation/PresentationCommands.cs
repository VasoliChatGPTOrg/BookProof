namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Window callbacks resolve the current book at invocation, even after a session replacement.</summary>
public sealed record PresentationHost( Func<DocumentPresentation> Current, Func<string?> Unavailable, Func<Task> Reflow,
    Func<ReadingPreferences, DocumentPresentation, Task<ReadingPreferences?>> Prompt );

/// <summary>Installed modules bind their presentation actions once per window, without retaining the host.</summary>
public interface IPresentationCommands
{
    void Register<T>( CommandRegistry<T> router, PresentationHost host ) where T : ICommandDeclaration;
}

internal sealed class FitWidthCommands : IPresentationCommands
{
    public void Register<T>( CommandRegistry<T> router, PresentationHost host ) where T : ICommandDeclaration =>
        router.RegisterContentGroup( () => router.Register( "reading-fit-width",
            () =>
        {
            host.Current().FitToPane = true;
            return host.Reflow();
        },
            host.Unavailable ) );
}
