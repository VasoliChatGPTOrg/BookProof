using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

/// <summary>
/// Issue #575, acceptance 3 ("File open, save and export use the platform document pickers"): the commands of the application menu ask the real
/// pickers, which the script answers. The demo is saved as a project, exported and opened again, and a second save must not ask. An edit
/// that is not saved then stays for <see cref="PackagedRestart"/>.
/// </summary>
internal sealed class PackagedFiles( StudioWindow workspace, Action<string> write ) : PackagedCheck( workspace, write )
{
    internal const string Argument = "--smoke-files";
    internal const string Saved = "Saved on the phone. ";
    internal const string Unsaved = "Not saved yet. ";

    protected override async Task CheckAsync()
    {
        Step( "save" );
        await Workspace.StartupTask;
        await Workspace.WhenIdleAsync();
        var editor = await ShowChapterAsync();
        await TypeAsync( editor, FirstParagraph( editor ), Saved );
        Ask( "save" );
        await SaveAsync();
        var project = Workspace.RecentFiles.Read().First( file => file.Kind == RecentFileKind.Project ).Path;
        Pass( Path.GetFileName( project ) );

        Step( "save again" );
        editor = await ShowChapterAsync();
        await TypeAsync( editor, FirstParagraph( editor ), Saved );
        await SaveAsync();
        Require( Workspace.Storage.CanWrite( project ), "The second save did not reach the document." );
        Pass( "without a question" );

        Step( "export" );
        Ask( "save" );
        await Workspace.ExecuteAsync( ProjectFileCommands.Export );
        await Workspace.WhenIdleAsync();
        Pass( Workspace.GlobalStatus.Text ?? "" );

        Step( "open" );
        var edited = Workspace.Session.Project.After;
        Ask( "open epub" );
        await Workspace.ExecuteAsync( "open-revision" );
        await Workspace.WhenIdleAsync();
        var opened = Workspace.Session.Project.After!;
        Require( !ReferenceEquals( opened, edited ), "No book was opened: " + Workspace.GlobalStatus.Text );
        Require( Text( opened ).Contains( Saved + Saved, StringComparison.Ordinal ), "The opened book does not contain the edits." );
        Pass( Path.GetFileName( opened.SourcePath ) ?? "" );

        Step( "leave" );
        await Workspace.ExecuteAsync( "theme-dark" );
        await SaveAsync();
        editor = await ShowChapterAsync();
        await TypeAsync( editor, FirstParagraph( editor ), Unsaved );
        await Workspace.WriteRecoveryVersionAsync();
        Pass( "an edit without a save" );
    }

    private async Task SaveAsync()
    {
        await Workspace.ExecuteAsync( ProjectFileCommands.Save );
        await Workspace.WhenIdleAsync();
        Require( Workspace.Session is { Dirty: false, HasDrafts: false }, "The project was not saved: " + Workspace.GlobalStatus.Text );
    }
}
