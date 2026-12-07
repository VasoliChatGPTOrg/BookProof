namespace Vipl.BookProof.Print;

/// <summary>The IDs the flow uses: the authors' own and the ones it generates, which never repeat one of them.</summary>
internal sealed class PrintIds( IEnumerable<string> authorIds )
{
    private readonly HashSet<string> _used = [ with( StringComparer.Ordinal ), .. authorIds ];
    private int _next;

    internal string Next( string prefix )
    {
        string id;
        do
        {
            id = prefix + ( _next ++ ).ToString( System.Globalization.CultureInfo.InvariantCulture );
        }
        while ( !_used.Add( id ) );
        return id;
    }
}
