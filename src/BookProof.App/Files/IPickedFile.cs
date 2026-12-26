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

/// <summary>A document of the system that a picker gives without a path the application may use, as on a phone (#575).</summary>
internal interface IPickedDocument : IPickedFile
{
    /// <summary>The address of the document. The same document has the same address each time it is chosen.</summary>
    string Address { get; }

    Task<Stream> OpenReadAsync();

    /// <summary>Asks the system to keep the access after a restart; null when it does not.</summary>
    Task<string?> KeepAccessAsync();
}
