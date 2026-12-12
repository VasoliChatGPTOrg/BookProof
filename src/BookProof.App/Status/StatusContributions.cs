using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.Status;

/// <summary>Status providers read the current editor context without keeping the editor or document alive.</summary>
internal readonly record struct StatusContext( string? Language, ( int Reviewed, int Total )? Progress );

internal enum StatusPosition
{
    BeforeMessage, BeforePosition
}

internal sealed record StatusContribution( string Id, StatusPosition Position, int Order, string StyleClass, Func<StatusContext, string?> Read );

internal sealed class StatusContributions
{
    internal ImmutableArray<StatusContribution> Entries { get; }

    public StatusContributions( IEnumerable<StatusContribution> entries )
    {
        Entries = [ .. entries.OrderBy( item => item.Order ).ThenBy( item => item.Id, StringComparer.Ordinal ) ];
        var seen = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var entry in Entries )
        {
            if ( string.IsNullOrWhiteSpace( entry.Id ) || !Enum.IsDefined( entry.Position ) || !seen.Add( entry.Id ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.InvalidStatusRegistration, entry.Id ) );
            }
        }
    }

    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton<StatusContributions>();
        services.AddSingleton( new StatusContribution( "StudioStatusReviewed", StatusPosition.BeforeMessage, 10, StudioClasses.StatusReviewed,
            context => context.Progress is { } counts ? UiText.Format( UiText.StatusReviewedOfTotal, counts.Reviewed, counts.Total ) : null ) );
        services.AddSingleton( new StatusContribution( "StudioStatusLanguage", StatusPosition.BeforePosition, 10, StudioClasses.StatusLanguage,
            context => context.Language ) );
    }
}
