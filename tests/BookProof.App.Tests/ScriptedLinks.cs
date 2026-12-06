namespace Vipl.BookProof.App.Tests;

/// <summary>Records the addresses a window asked the system to open instead of opening them.</summary>
internal sealed class ScriptedLinks : IExternalLinks
{
    internal List<Uri> Opened { get; } = [];
    internal bool Opens { get; set; } = true;

    public Task<bool> OpenAsync( TopLevel owner, Uri address )
    {
        Opened.Add( address );
        return Task.FromResult( Opens );
    }
}
