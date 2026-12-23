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

/// <summary>A content command that also answers a plain click or tap on a word while the book is read (#440).</summary>
public interface ITextClickCommand : IStudioContentCommand
{
    /// <summary>Whether a click belongs to this command now; otherwise it opens the paragraph for typing as always.</summary>
    bool AnswersClicks { get; }

    /// <summary>What the text tells the reader about a click while this command answers it.</summary>
    string ClickHelp { get; }

    /// <summary>Runs at the clicked place. The text keeps the focus.</summary>
    Task AnswerClickAsync( ContentCommandInvocation invocation );
}

/// <summary>A choice a module keeps for the reader. Every window offers it, without needing a document (#440).</summary>
public interface IStudioChoiceCommand
{
    /// <summary>The command, or the prefix of one command for each value when it ends with a colon.</summary>
    string Id { get; }

    /// <summary>Whether each value has a command of its own; otherwise the one command turns the choice over.</summary>
    bool HasValues => Id.EndsWith( ':' );

    bool Owns( string id ) => HasValues ? id.StartsWith( Id, StringComparison.Ordinal ) : id == Id;

    bool IsChosen( string id );

    /// <summary>Keeps the value the command names, or turns a choice without values over.</summary>
    void Choose( string id );
}

/// <summary>Window-independent access to the active host's modal presentation, picker and browser.</summary>
public interface IContentCommandHost
{
    Task<T> ShowAsync<T>( DialogView view );

    Task<string?> PickAsync( string title, string[] patterns );

    Task<bool> OpenAsync( Uri address );
}

/// <summary>Optional support for commands beside the text. Existing hosts can keep their modal interface (#668).</summary>
public interface IAnchoredContentCommandHost : IContentCommandHost
{
    /// <summary>
    /// Shows a view beside a range of the source, in place of the one shown before. The window stays usable. The view closes when the reader leaves it
    /// and when the source, its document or the workspace changes.
    /// </summary>
    void ShowBeside( DialogView view, ( int Start, int End ) range );

    /// <summary>Whether the window can run another command now.</summary>
    bool Offers( string command );

    /// <summary>Starts another command, on a range of the source when one is given.</summary>
    void Start( string command, ( int Start, int End )? range = null );
}

/// <summary>
/// The source snapshot and dialog lifetime the shell hands to a content command. The source is no longer the current one
/// after it changed, after another document became active and after a newer command started.
/// </summary>
public sealed record ContentCommandInvocation( IContentCommandHost Host, string Source, int Anchor, int Active, Func<bool> SourceIsCurrent,
    Action<string> PublishStatus, CancellationToken Cancellation );
