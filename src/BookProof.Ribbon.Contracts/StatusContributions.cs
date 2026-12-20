using System.Collections.Immutable;

namespace Vipl.BookProof.Ribbon;

/// <summary>Status providers read the current editor context without keeping the editor or document alive.</summary>
public readonly record struct StatusContext( string? Language, ( int Reviewed, int Total )? Progress );

public enum StatusPosition
{
    BeforeMessage, BeforePosition
}

public sealed record StatusContribution( string Id, StatusPosition Position, int Order, string StyleClass, Func<StatusContext, string?> Read );

public sealed class StatusContributions
{
    public ImmutableArray<StatusContribution> Entries { get; }

    public StatusContributions( IEnumerable<StatusContribution> entries, Func<string, string> invalid )
    {
        Entries = [ .. entries.OrderBy( item => item.Order ).ThenBy( item => item.Id, StringComparer.Ordinal ) ];
        var seen = new HashSet<string>( StringComparer.Ordinal );
        if ( Entries.FirstOrDefault( entry => string.IsNullOrWhiteSpace( entry.Id ) ||
            !Enum.IsDefined( entry.Position ) || !seen.Add( entry.Id ) ) is { } conflict )
        {
            throw new InvalidOperationException( invalid( conflict.Id ) );
        }
    }
}
