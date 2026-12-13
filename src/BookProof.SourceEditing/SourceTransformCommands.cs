using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.SourceEditing;

public enum SourceTagPrompt
{
    None, Wrap, Rename
}

public sealed record SourceTagEdit( string Id, SourceTagPrompt Prompt )
{
    public SourceStructureResult Apply( string draft, int anchor, int caret, string? tag )
    {
        if ( Prompt == SourceTagPrompt.None )
            return SourceStructure.Unwrap( draft, anchor, caret );
        ArgumentNullException.ThrowIfNull( tag );
        return Prompt == SourceTagPrompt.Wrap
            ? SourceStructure.Wrap( draft, anchor, caret, tag )
            : SourceStructure.Rename( draft, anchor, caret, tag );
    }
}

public sealed record SourceTransformActions( Func<Task> Format, Func<Task> Configure, Func<Task> Clean, Func<Task> ChooseScope,
    Action<string> SelectScope, Func<SourceTagEdit, Task> EditTag );

/// <summary>Inspect existing buffers only. Formatting may open a new draft, while tag changes require a native editor.</summary>
public sealed class SourceTransformCommands( Func<SourceEditingSession?> current, Func<bool> pdfFocused,
    Func<BookSide, string, bool> hasEditor, Func<string?> selectionUnavailable, Func<string, string> text )
{
    private const string Format = "format-source";
    private const string Scope = "source-scope";
    private const string Clean = "clean-html";
    private const string Wrap = "source-wrap";
    private const string Unwrap = "source-unwrap";
    private const string Rename = "source-rename";
    private const string Configure = "source-format-options";

    public const string Chapter = "scope-current-xhtml";
    public const string Book = "scope-source-book";
    public const string Selection = "scope-source-selection";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Formatting { get; } = [
        ( Format, "FormatXHTMLAttributesWithoutChangingText", "format-source" ),
        ( Scope, "RibbonSourceOperationScope", "document" ),
        ( Clean, "PreviewCleanHTMLTransformations", "clean-html" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Tags { get; } = [
        ( Wrap, "WrapSourceSelectionInAnInlineTag", "code" ),
        ( Unwrap, "UnwrapContainingSourceInlineElement", "code" ),
        ( Rename, "RenameContainingSourceTag", "edit" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Options { get; } = [
        ( Configure, "SourceFormattingOptions", "settings" )
    ];

    public void Register<T>( CommandRegistry<T> router, SourceTransformActions actions ) where T : ICommandDeclaration
    {
        router.Register( Format, actions.Format, () => TransformUnavailable( true ) );
        router.Register( Configure, actions.Configure, () => TransformUnavailable( true ) );
        router.Register( Clean, actions.Clean, () => TransformUnavailable( false ) );
        router.Register( Scope, actions.ChooseScope, ScopeUnavailable );
        router.Register( [ Chapter, Book, Selection ], actions.SelectScope, _ => ScopeUnavailable() );
        router.Register( Wrap, () => actions.EditTag( new( Wrap, SourceTagPrompt.Wrap ) ), TagUnavailable );
        router.Register( Unwrap, () => actions.EditTag( new( Unwrap, SourceTagPrompt.None ) ), TagUnavailable );
        router.Register( Rename, () => actions.EditTag( new( Rename, SourceTagPrompt.Rename ) ), TagUnavailable );
    }

    private string? ScopeUnavailable() => current()?.Editing is null ? text( "WorkspaceNotIncluded" ) : selectionUnavailable();

    private string? TransformUnavailable( bool allowCss )
    {
        if ( current()?.Editing is not { } session )
            return text( "WorkspaceNotIncluded" );
        if ( pdfFocused() || !RevisionXhtml( session ) && !( allowCss && WritableStylesheet( session ) ) )
            return text( "SelectAWritableRevisionXHTMLResourceFirst" );
        return ActiveBuffer( session )?.Error is null ? null : text( "FixTheInvalidSourceDraftBeforeTransformingIt" );
    }

    private string? TagUnavailable()
    {
        if ( current()?.Editing is not { } session )
            return text( "WorkspaceNotIncluded" );
        if ( pdfFocused() || !HasMarkupEditor( session, hasEditor ) )
            return text( "SelectWritableRevisionXHTMLInCodeOrSplitFirst" );
        return ActiveBuffer( session )?.Error is null ? null : text( "FixTheInvalidSourceDraftBeforeChangingStructure" );
    }

    public static bool HasMarkupEditor( EditingSession session, Func<BookSide, string, bool> hasEditor ) =>
        session.Workspace is { Editor: not EditorView.Design, ActivePath: { } path } && RevisionXhtml( session ) && hasEditor( BookSide.Revision, path );

    public static bool WritableStylesheet( EditingSession session ) =>
        ActiveBuffer( session ) is { Side: BookSide.Revision, ReadOnly: false } buffer &&
        session.Project.After?.FindResource( buffer.Path )?.Group == ResourceGroup.Styles;

    private static bool RevisionXhtml( EditingSession session ) => session.Workspace.ActiveSide == BookSide.Revision &&
        session.Project.After?.FindDocument( session.Workspace.ActivePath ) is not null;

    private static SourceBuffer? ActiveBuffer( EditingSession session ) =>
        session.FindBuffer( session.Workspace.ActiveSide, session.Workspace.ActivePath );
}
