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

    /// <summary>The script builds and starts what taps in the pickers first. This is shorter than FILES_MS of scripts/smoke-ios.cjs.</summary>
    protected override TimeSpan Limit => TimeSpan.FromSeconds( 440 );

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
        RequireOneExtension( project );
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
        RequireOneExtension( opened.SourcePath! );
        Pass( Path.GetFileName( opened.SourcePath )! );

        Step( "leave" );
        await Workspace.ExecuteAsync( "theme-dark" );
        await SaveAsync();
        editor = await ShowChapterAsync();
        await TypeAsync( editor, FirstParagraph( editor ), Unsaved );
        await Workspace.WriteRecoveryVersionAsync();
        Pass( "an edit without a save" );
    }

    /// <summary>Run 2725: the picker of Android offered "revision.bookproof.bookproof".</summary>
    private static void RequireOneExtension( string path )
    {
        var extension = Path.GetExtension( path );
        Require( extension.Length > 0 && !Path.GetFileNameWithoutExtension( path ).EndsWith( extension, StringComparison.OrdinalIgnoreCase ),
            "The document has no name with one extension: " + Path.GetFileName( path ) );
    }
}
