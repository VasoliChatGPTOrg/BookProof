using Avalonia.Platform.Storage;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Commands;

/// <summary>Localized command metadata contributed by a module to the product catalog.</summary>
internal interface IStudioCommandModule
{
    IEnumerable<CommandDefinition> Definitions { get; }

    IEnumerable<( StudioCommandSurface Surface, string Id )> Placements { get; }
}

/// <summary>A workspace service that acts on the content selection captured at invocation.</summary>
internal interface IStudioContentCommand : IContentCommandHandler
{
    Task ExecuteAsync( ContentCommandInvocation invocation );
}

/// <summary>The source snapshot and dialog lifetime the shell hands to a content command.</summary>
internal sealed record ContentCommandInvocation( Window Owner, string Source, int Anchor, int Active, LatestOperation.Ticket Work,
    Func<bool> SourceIsCurrent, Func<IStorageProvider> GetStorageProvider, Action<string> PublishStatus );
