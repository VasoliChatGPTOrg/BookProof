using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Manual suggestions and typing use the same vocabulary. The preference controls typing only.</summary>
public sealed class SourceCompletionCommands( Func<SourceEditingSession?> current, Func<BookSide, string, bool> hasEditor, Func<string, string> text )
{
    public const string Complete = "source-complete";
    public const string Automatic = "source-auto-complete";
    private const string Stylesheet = "stylesheet";

    public static SourceShortcut Shortcut { get; } = new( ConsoleKey.Spacebar );

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Manual { get; } = [
        ( Complete, "CompleteXHTMLNamesClassesIDsLinksAndResources", "code" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Typing { get; } = [
        ( Automatic, "CompleteWhileTypingCommand", "code" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Styles { get; } = [
        ( Stylesheet, "OpenStylesheetSource", "stylesheet" )
    ];

    public void Register<T>( CommandRegistry<T> router, Func<Task> suggest, Action<string> announce, Func<string, Task> openStylesheet )
        where T : ICommandDeclaration
    {
        router.Register( Complete, suggest, CompletionUnavailable );
        router.Register( Automatic, () => Toggle( announce ), () => current()?.Editing is null ? text( "WorkspaceNotIncluded" ) : null );
        router.Register( Stylesheet, () => FirstStylesheet is { } css ? openStylesheet( css ) : Task.CompletedTask,
            () => FirstStylesheet is null ? text( "ThisRevisionHasNoStylesheetResource" ) : null );
    }

    private string? FirstStylesheet => current()?.Editing?.Project.After?.StylesheetPaths.FirstOrDefault();

    private string? CompletionUnavailable()
    {
        if ( current()?.Editing is not { } session )
            return text( "WorkspaceNotIncluded" );
        if ( session.Workspace is { ActiveSide: BookSide.Revision, ActivePath: { } path } && hasEditor( BookSide.Revision, path ) &&
             session.Project.After is { } revision && SourceCompletionCatalog.HasOwnVocabulary( revision, path ) )
            return null;
        return SourceEditingSession.HasMarkupEditor( session, hasEditor ) ? null : text( "SelectWritableRevisionXHTMLInCodeOrSplitFirst" );
    }

    private void Toggle( Action<string> announce )
    {
        if ( current() is not { Editing.Workspace: { } state } view )
            return;
        state.ManualCompletionOnly = !state.ManualCompletionOnly;
        if ( state.ManualCompletionOnly )
        {
            view.CancelTyping();
        }
        announce( state.ManualCompletionOnly ? text( "CompletionOnRequestOnly" ) : text( "CompletionOfferedWhileTyping" ) );
    }
}
