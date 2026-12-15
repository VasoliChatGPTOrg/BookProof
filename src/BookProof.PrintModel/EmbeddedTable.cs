using System.Text.Json;

namespace Vipl.BookProof.PrintModel;

/// <summary>The JSON tables the print model is defined by, embedded in this assembly under their resource names.</summary>
internal static class EmbeddedTable
{
    /// <summary>Gives the table's root element to <paramref name="read"/>; a table that is not embedded is a build defect.</summary>
    internal static T Read<T>( string resource, Func<JsonElement, T> read )
    {
        using var table = typeof( EmbeddedTable ).Assembly.GetManifestResourceStream( resource )
            ?? throw new InvalidOperationException( "The table is not embedded: " + resource );
        using var parsed = JsonDocument.Parse( table );
        return read( parsed.RootElement );
    }
}
