namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #471 ("Build auditable coverage matrix ..., all command IDs ... and tests"; "verify no overlap and no
    // hidden-target mutations"): every command of the catalog is offered by the command search under its own title,
    // and a command that states why it cannot run changes neither the session, the book nor a draft when it is
    // invoked anyway, with and without a revision. The matrix itself is docs/design/workspaces-v17/command-matrix.md.
    private void CommandMatrixChecks() => Test( "Every catalog command is found by the command search under its title, and a command that is unavailable changes nothing when it is invoked",
        () =>
    {
        var studio = OpenStudio( "edit" );
        var definitions = StudioCommandCatalog.Definitions;
        Check( definitions.Select( definition => definition.Id ).Distinct().Count() == definitions.Length && definitions.All( definition => definition.Title.Trim().Length > 0 && definition.Category.Trim().Length > 0 ),
            "A catalog command repeats an identifier or has no title or category" );
        var unsearchable = definitions
            .Where( definition => studio.SearchCommandsFor( definition.Title ).All( match => match.Id != definition.Id ) )
            .Select( definition => definition.Id )
            .ToArray();
        Check( unsearchable.Length == 0, "Commands that the command search does not offer under their title: " + string.Join( ", ", unsearchable ) );

        var version = studio.Session.ChangeVersion;
        var refusedEmpty = Refused();
        foreach ( var command in refusedEmpty )
        {
            Execute( studio, command );
            Check( studio.Session.Project is { Before: null, After: null } && studio.Session.ChangeVersion == version && !string.IsNullOrWhiteSpace( studio.GlobalStatus.Text ),
                $"The unavailable command {command} changed the empty session or gave no reason" );
        }

        Check( refusedEmpty.Length > definitions.Length / 3, "Too few commands state a reason without a book for this check to mean anything: " + refusedEmpty.Length );

        // With a revision and a draft: every refused command leaves the book, the draft and the history as they are.
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        var ( buffer, draft, baseline ) = DraftParagraph( studio, "Drafted before the refused commands." );
        var history = studio.Session.HistoryCount;
        version = studio.Session.ChangeVersion;
        var refusedRevision = Refused();
        foreach ( var command in refusedRevision )
        {
            Execute( studio, command );
            Check( buffer.Draft == draft && buffer.Modified && studio.Session.HistoryCount == history && studio.Session.ChangeVersion == version && Preserved( studio.Session.Project.After!, baseline ),
                $"The unavailable command {command} changed the book, the draft or the history" );
        }

        Check( refusedRevision.Length > 0 && refusedRevision.Length < refusedEmpty.Length, $"A revision did not make commands available: {refusedEmpty.Length} refused without a book, {refusedRevision.Length} with one" );
        studio.CloseTestSession();
        return;

        // Without any book: every refused command leaves the empty session as it is and says why.
        string[] Refused() => [ .. definitions.Where( definition => studio.CommandUnavailable( definition.Id ) is not null ).Select( definition => definition.Id ) ];
    } );
}
