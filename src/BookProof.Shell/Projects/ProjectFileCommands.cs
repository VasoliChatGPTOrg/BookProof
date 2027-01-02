using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using FileEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Shell;

public sealed record ProjectFileActions( Func<BookSide, Task> OpenBook,
    Func<BookSide, Task> RemoveBook,
    Func<Task> OpenPdf,
    Func<Task> OpenProject,
    Func<Task> Save,
    Func<Task> Export,
    Func<Task> ExportXhtml,
    Func<Task>? ShowReadiness,
    Func<string, Task> ShowBlock,
    Action<string> Notify );

/// <summary>All storage adapters share the active view, file writer and current revision validation.</summary>
public sealed class ProjectFileCommands( Func<ShellSession?> current, FileWriteState writes, Func<ValidationCheck> validation, FileCommandRules rules )
{
    public const string Save = "save";
    public const string Export = "export";
    internal const string ExportXhtml = "export-xhtml";
    public const string Readiness = "publication-readiness";

    internal const string OpenProject = "open-project";
    internal const string Original = "open-original";
    internal const string Revision = "open-revision";
    internal const string Pdf = "open-pdf";
    private const string RemoveOriginal = "remove-original-source";
    private const string RemoveRevision = "remove-revision-source";
    private const string ShowBlock = "show-blocking-error";

    public static ImmutableArray<FileEntry> Errors { get; } = [
        ( ShowBlock, "GoToBlockingSaveOrExportError", "error" )
    ];

    public static ImmutableArray<FileEntry> Before { get; } = [
        ( Original, "OpenOriginalBook", "open" )
    ];

    public static ImmutableArray<FileEntry> After { get; } = [
        ( Revision, "OpenEpub", "open" )
    ];

    public static ImmutableArray<FileEntry> Reference { get; } = [
        ( Pdf, "OpenOriginalPDF", "pdf-source" )
    ];

    public static ImmutableArray<FileEntry> Project { get; } = [
        ( OpenProject, "OpenProject", "folder" ),
        ( Save, "SaveProject", "save" ),
        ( Export, "ExportEPUB", "export-epub" ),
        ( ExportXhtml, "ExportXhtml", "code" ),
        ( Readiness, "PublicationReadinessCommandTitle", "validation" )
    ];

    public static ImmutableArray<FileEntry> Remove { get; } = [
        ( RemoveOriginal, "RibbonRemoveOriginalOcrSource", "trash" ),
        ( RemoveRevision, "RibbonRemoveCurrentEpubSource", "trash" )
    ];

    public static ConsoleKey? Shortcut( string id ) => id switch
    {
        Revision => ConsoleKey.O,
        Save => ConsoleKey.S,
        _ => null
    };

    public void Register<T>( CommandRegistry<T> router, ProjectFileActions actions ) where T : ICommandDeclaration
    {
        router.Register( Original, () => actions.OpenBook( BookSide.Original ), Unavailable );
        router.Register( Revision, () => actions.OpenBook( BookSide.Revision ), Unavailable );
        router.Register( Pdf, actions.OpenPdf, Unavailable );
        router.Register( RemoveOriginal, () => actions.RemoveBook( BookSide.Original ), () => RemovalUnavailable( BookSide.Original ) );
        router.Register( RemoveRevision, () => actions.RemoveBook( BookSide.Revision ), () => RemovalUnavailable( BookSide.Revision ) );
        router.Register( OpenProject, actions.OpenProject, Unavailable );
        router.Register( Save, actions.Save, () => WriteUnavailable( Save ) );
        router.Register( Export, actions.Export, () => WriteUnavailable( Export ) );
        router.Register( ExportXhtml, actions.ExportXhtml, XhtmlUnavailable );
        if ( actions.ShowReadiness is not null )
        {
            router.Register( Readiness, actions.ShowReadiness, Unavailable );
        }
        router.Register( ShowBlock, () => RevealAsync( actions ), () => Unavailable() ?? ( BlockingIssue() is null ? rules.NoBlock : null ) );
    }

    private string? XhtmlUnavailable()
    {
        if ( current()?.Editing is not { } session )
            return rules.Absent;
        if ( rules.WriteInProgress( writes.Active ) is { } blocked )
            return blocked;
        return session.ActiveBuffer is { Side: BookSide.Revision } buffer && session.Project.After?.FindDocument( buffer.Path ) is not null
            ? buffer.Error : ShellText.SelectRevisionXhtml;
    }

    private string? Unavailable() => current()?.Editing is null ? rules.Absent : null;

    private string? WriteUnavailable( string id ) => current()?.Editing is { } session
        ? rules.Unavailable( id, writes.Active, session, validation() ) : rules.Absent;

    private string? RemovalUnavailable( BookSide side ) => current()?.Editing is { } session
        ? rules.RemovalUnavailable( side, writes.Active, session ) : rules.Absent;

    private string? BlockingIssue() => current()?.Editing is { } session ? rules.BlockingIssue( writes.Active, session, validation() ) : null;

    private Task RevealAsync( ProjectFileActions actions )
    {
        if ( BlockingIssue() is { } block )
            return actions.ShowBlock( block );
        actions.Notify( rules.NoBlock );
        return Task.CompletedTask;
    }
}
