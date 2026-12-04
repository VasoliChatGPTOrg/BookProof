namespace Vipl.BookProof.App.References;

/// <summary>
/// Where a secret the reader entered, such as an API key, is kept. A persistent store keeps it in the platform's
/// protected credential storage; nothing else in the application keeps a secret, and none is ever written to a project,
/// a book, a workspace definition, a preference file, a log or a message.
/// </summary>
internal interface ICredentialStore
{
    /// <summary>Whether a secret written here survives closing the application, in the platform's protected storage.</summary>
    bool Persistent { get; }

    /// <summary>The secret saved under <paramref name="name"/>, or null when none is.</summary>
    string? Read( string name );

    void Write( string name, string secret );

    /// <summary>Removes the secret saved under <paramref name="name"/>; removing one that is not there does nothing.</summary>
    void Delete( string name );
}

/// <summary>
/// Keeps secrets in memory until the application closes and never writes them anywhere. This build has no protected
/// credential storage for any platform, so it is the store of every platform: a key is entered again in each session
/// rather than written to a file.
/// </summary>
internal sealed class SessionCredentialStore : ICredentialStore
{
    private readonly Dictionary<string, string> _secrets = new( StringComparer.Ordinal );
    private readonly Lock _gate = new();

    public bool Persistent => false;

    public string? Read( string name )
    {
        lock ( _gate )
        {
            return _secrets.GetValueOrDefault( name );
        }
    }

    public void Write( string name, string secret )
    {
        lock ( _gate )
        {
            _secrets[ name ] = secret;
        }
    }

    public void Delete( string name )
    {
        lock ( _gate )
        {
            _secrets.Remove( name );
        }
    }
}
