using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Localized command metadata contributed by a module to the product catalog.</summary>
public interface IStudioCommandModule
{
    IEnumerable<CommandDefinition> Definitions { get; }

    IEnumerable<( StudioCommandSurface Surface, string Id )> Placements { get; }
}

/// <summary>A workspace service that acts on the content selection captured at invocation.</summary>
public interface IStudioContentCommand : IContentCommandHandler
{
    Task ExecuteAsync( ContentCommandInvocation invocation );
}

/// <summary>Window-independent access to the active host's modal presentation, picker and browser.</summary>
public interface IContentCommandHost
{
    Task<T> ShowAsync<T>( DialogView view );

    Task<string?> PickAsync( string title, string[] patterns );

    Task<bool> OpenAsync( Uri address );
}

/// <summary>The source snapshot and dialog lifetime the shell hands to a content command.</summary>
public sealed record ContentCommandInvocation( IContentCommandHost Host, string Source, int Anchor, int Active, LatestOperation.Ticket Work,
    Func<bool> SourceIsCurrent, Action<string> PublishStatus );
