using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.SourceEditing;

public enum SourceAction
{
    ToggleFold, CollapseFolds, ExpandFolds, MatchBracket, GoToLine, MatchTag, OpenReference, Find, Replace
}

public sealed record SourceShortcut( ConsoleKey Key, bool Command = true, bool Shift = false );

public sealed record SourceCommand( string Id, SourceAction Action, string TitleKey, string? Icon, SourceShortcut? Shortcut = null )
{
    public bool ChangesFolds => Action is SourceAction.ToggleFold or SourceAction.CollapseFolds or SourceAction.ExpandFolds;
}

/// <summary>All shortcuts belong to the source editor. The host maps Command to the platform modifier.</summary>
public sealed class SourceCommands( Func<SourceEditingSession?> current, Func<BookSide, string, bool> hasEditor,
    Func<SourceFolds?> folds, Func<string, string> text )
{
    public static ImmutableArray<SourceCommand> Definitions { get; } = [
        new( "source-toggle-fold", SourceAction.ToggleFold, "ToggleCurrentSourceFolding", null, new( ConsoleKey.F, Shift: true ) ),
        new( "source-collapse-folds", SourceAction.CollapseFolds, "CollapseSourceFolds", "chevron-down" ),
        new( "source-expand-folds", SourceAction.ExpandFolds, "ExpandSourceFolds", "chevron-right" ),
        new( "source-match-bracket", SourceAction.MatchBracket, "GoToMatchingXMLTagOrCSSBracket", "code", new( ConsoleKey.B, Shift: true ) ),
        new( "source-go-line", SourceAction.GoToLine, "GoToSourceLineAndColumn", "code", new( ConsoleKey.G ) ),
        new( "source-match-tag", SourceAction.MatchTag, "GoToMatchingXMLTag", "code", new( ConsoleKey.M, Shift: true ) ),
        new( "source-open-reference", SourceAction.OpenReference, "OpenLocalSourceReference", "link", new( ConsoleKey.F12, Command: false ) ),
        new( "source-find", SourceAction.Find, "FindInCurrentRawSource", "search", new( ConsoleKey.F ) ),
        new( "source-replace", SourceAction.Replace, "ReplaceInCurrentRawSource", "replace", new( ConsoleKey.H ) )
    ];

    public void Register<T>( CommandRegistry<T> router, Action<SourceAction> fold, Func<SourceAction, Task> navigate, Func<bool, Task> find )
        where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            foreach ( var command in Definitions )
            {
                router.Register( command.Id, () => Execute( command ), () => current() is { } view
                    ? view.Unavailable( command, hasEditor, folds, text ) : text( "WorkspaceNotIncluded" ) );
            }
        } );
        return;

        Task Execute( SourceCommand command )
        {
            if ( command.Action is SourceAction.Find or SourceAction.Replace )
                return find( command.Action == SourceAction.Replace );
            if ( !command.ChangesFolds )
                return navigate( command.Action );
            fold( command.Action );
            return Task.CompletedTask;
        }
    }
}
