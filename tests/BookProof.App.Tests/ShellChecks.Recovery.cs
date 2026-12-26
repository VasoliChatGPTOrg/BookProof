using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #651. Keep the project status checks against the same localized keys now owned by Shell.
    private const string RecoveryLockFile = "session.lock";

    [ AvaloniaFact( DisplayName = "Recovery versions keep valid and invalid drafts without saving, and the next start restores the selected version as unsaved work, keeps it for later or discards it" ) ]
    public void RecoveryVersionsKeepDrafts()
    {
        var root = Path.Combine( TempDirectory, "recovery" );
        var projectPath = Path.Combine( TempDirectory, "work.bookproof" );
        var studio = OpenRevision( NavigationBook() );
        Pump( studio.SaveProjectToAsync( projectPath ) );
        var saved = File.ReadAllBytes( projectPath );
        var running = studio.RecoveryDirectory!;
        Assert.False( Directory.EnumerateDirectories( running ).Any(), "Saving the project left recovery versions" );

        var book = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var valid = book.Draft.Replace( "</body>", "<p>Recovered paragraph</p></body>", StringComparison.Ordinal );
        studio.Session.UpdateDraft( book, valid );
        studio.Session.UpdateDraft( studio.Session.Open( BookSide.Revision, "second.xhtml" ), "<invalid" );
        Pump( studio.WriteRecoveryVersionAsync() );
        Pump( studio.WriteRecoveryVersionAsync() );
        Assert.True( Directory.EnumerateDirectories( running ).Count() == 1, "An unchanged workspace wrote another recovery version" );
        Assert.True( studio.SaveLabel.Text == ShellText.Unsaved && studio.Session.HasDrafts && File.ReadAllBytes( projectPath ).SequenceEqual( saved ),
            "Writing a recovery version saved the project or changed its saved state" );
        Assert.True( RecoverySession.FindAbandoned( root ).Count == 0, "A running workspace offered its own recovery versions" );

        // A process that ends without closing leaves its versions without a held lock.
        AbandonRecoveryCopy( running, Path.Combine( root, "crashed" ) );
        studio.CloseTestSession();
        Assert.False( Directory.Exists( running ), "Closing a workspace normally kept its recovery versions" );

        var next = OpenStudio( "edit" );
        Pump( next.OfferRecoveryAsync() );
        var offered = next.DialogAnswers.RecoveryOffers.Single();
        Assert.True( offered.Single() is { Drafts: 2, InvalidDrafts: 1 } version && version.ProjectPath == projectPath && RecoveryDialog.Caption( version ).Contains( "work.bookproof", StringComparison.Ordinal ),
            "The recovery prompt did not describe the abandoned version" );
        Assert.True( RecoverySession.FindAbandoned( root ).Count == 1 && next.Session.Project.After is null, "Deciding later changed the workspace or removed the versions" );

        next.DialogAnswers.Recovery = versions => new( RecoveryAction.Restore, versions[ 0 ] );
        Pump( next.OfferRecoveryAsync() );
        Assert.True( next.Session.FindBuffer( BookSide.Revision, "book.xhtml" )?.Draft == valid && next.Session.FindBuffer( BookSide.Revision, "second.xhtml" )?.Draft == "<invalid",
            "Restoring lost a valid or invalid draft" );
        // SAVE-09 (#52): the views were built before the drafts arrived, so Design showed the book without the recovered text, ready to be typed over.
        Assert.True( next.State.Editor == EditorView.Design && next.EditorHost.GetVisualDescendants().OfType<EditableDesignParagraph>().Any( paragraph => paragraph.Editor.Text == "Recovered paragraph" ),
            "Design does not show the recovered text" );
        Assert.True( next.Session.Dirty && next.SaveLabel.Text == ShellText.Unsaved && File.ReadAllBytes( projectPath ).SequenceEqual( saved ),
            "Restoring a recovery version saved the project or claimed it was saved" );
        Assert.True( RecoverySession.FindAbandoned( root ).Count == 0 && !Directory.Exists( Path.Combine( root, "crashed" ) ), "Restored versions were offered again" );

        Pump( next.WriteRecoveryVersionAsync() );
        AbandonRecoveryCopy( next.RecoveryDirectory!, Path.Combine( root, "crashed-again" ) );
        next.CloseTestSession();
        var third = OpenStudio( "edit" );
        third.DialogAnswers.Recovery = _ => new( RecoveryAction.Discard );
        Pump( third.OfferRecoveryAsync() );
        Assert.True( third.DialogAnswers.RecoveryOffers.Single().Count == 1 && RecoverySession.FindAbandoned( root ).Count == 0 && !Directory.Exists( Path.Combine( root, "crashed-again" ) ),
            "Discarding kept recovery versions" );
        Assert.True( third.Session.Project.After is null && third.GlobalStatus.Text == ShellText.RecoveryVersionsDiscarded );
    }

    /// <summary>Copies a workspace's recovery versions without its lock, as a workspace that ended unexpectedly leaves them.</summary>
    private static void AbandonRecoveryCopy( string source, string destination )
    {
        foreach ( var file in Directory.EnumerateFiles( source, "*", SearchOption.AllDirectories ).Where( path => Path.GetFileName( path ) != RecoveryLockFile ) )
        {
            var target = Path.Combine( destination, Path.GetRelativePath( source, file ) );
            Directory.CreateDirectory( Path.GetDirectoryName( target )! );
            File.Copy( file, target, true );
        }
    }
}
