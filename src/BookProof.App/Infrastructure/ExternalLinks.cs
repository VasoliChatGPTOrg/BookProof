namespace Vipl.BookProof.App.Infrastructure;

/// <summary>Opens an address in the system's browser, only when a command explicitly asks for it.</summary>
internal interface IExternalLinks
{
    /// <summary>False when the system could not open the address. The owner is any visual of the asking surface,
    /// because the studio is a window on the desktop and a view inside the host's top level elsewhere.</summary>
    Task<bool> OpenAsync( Visual owner, Uri address );
}

internal sealed class ExternalLinks : IExternalLinks
{
    public Task<bool> OpenAsync( Visual owner, Uri address )
        => TopLevel.GetTopLevel( owner ) is { } host ? host.Launcher.LaunchUriAsync( address ) : Task.FromResult( false );
}
