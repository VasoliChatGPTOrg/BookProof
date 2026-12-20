namespace Vipl.BookProof.App.Files;

/// <summary>
/// The file a save picker gives where the application saves to no path, as in the browser (#686): a name and a stream to write,
/// nothing else. It is released when the write is over or given up.
/// </summary>
internal interface IPickedFile : IDisposable
{
    string Name { get; }

    Task<Stream> OpenWriteAsync();
}
