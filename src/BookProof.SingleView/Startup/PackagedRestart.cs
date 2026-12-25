using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

/// <summary>
/// Issue #575, acceptance 3 ("recovery and preferences persist across restarts"): the script has ended the process that
/// <see cref="PackagedFiles"/> left with an unsaved edit. The new one starts as for a reader, offers the edit, keeps the appearance
/// and saves into the document of the earlier process without asking.
/// </summary>
internal sealed class PackagedRestart( StudioWindow workspace, Action<string> write ) : PackagedCheck( workspace, write )
{
    internal const string Argument = "--smoke-restart";

    private static readonly TimeSpan OfferLimit = TimeSpan.FromSeconds( 60 );
    private static readonly TimeSpan OfferPoll = TimeSpan.FromMilliseconds( 100 );

    protected override async Task CheckAsync()
    {
        Step( "preference" );
        Require( StudioThemes.IsDark( Workspace.ActualThemeVariant ), "The chosen appearance was lost." );
        Pass( "dark" );

        Step( "recovery" );
        var started = DateTime.UtcNow;
        while ( Offer() is null && DateTime.UtcNow - started < OfferLimit )
        {
            await Task.Delay( OfferPoll );
        }

        var offer = Offer();
        Require( offer is not null, "The unsaved edit was not offered." );
        offer!.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( StudioClasses.Primary ) )
            .RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        await Workspace.WhenIdleAsync();
        var editor = await ShowChapterAsync();
        Require( editor.Text.Contains( PackagedFiles.Unsaved, StringComparison.Ordinal ), "The recovered chapter does not contain the unsaved edit." );
        Pass( "the unsaved edit is back" );

        Step( "save" );
        await Workspace.ExecuteAsync( ProjectFileCommands.Save );
        await Workspace.WhenIdleAsync();
        Require( Workspace.Session is { Dirty: false, HasDrafts: false }, "The recovered project was not saved: " + Workspace.GlobalStatus.Text );
        Pass( "into the document of the earlier process" );

        Step( "reopen" );
        var project = Workspace.RecentFiles.Read().First( file => file.Kind == RecentFileKind.Project ).Path;
        await Workspace.LoadProjectLiveAsync( project );
        await Workspace.WhenIdleAsync();
        Require( Text( Workspace.Session.Project.After! ).Contains( PackagedFiles.Unsaved, StringComparison.Ordinal ), "The reopened project lost the edit." );
        Pass( Path.GetFileName( project ) );
    }

    private RecoveryDialog? Offer() => TopLevel.GetTopLevel( Workspace )?.GetVisualDescendants().OfType<RecoveryDialog>().FirstOrDefault();
}
