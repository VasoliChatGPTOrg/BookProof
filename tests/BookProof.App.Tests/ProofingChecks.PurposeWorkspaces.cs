using Vipl.BookProof.EpubStructure;
using Vipl.BookProof.EpubStructure.Localization;
using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Publishing;
using Vipl.BookProof.Reading.Localization;

namespace Vipl.BookProof.App.Tests;

// Issue #420: Structure, Review and Publishing each open with the panels of their purpose and work on one editing session.
public sealed partial class ProofingChecks
{
    // Issue #420 ("Implement default ... Review/Proofing (... correction/issue navigation, comments ...), Publishing (...)"): the first visit and a
    // reset open the panels, every other visit keeps what the reader left there (#412), and a comment is written from the panel itself.
    [ AvaloniaFact( DisplayName = "Review opens with contents, comments and findings and Publishing with its publication panel, and both keep what the reader closes until a reset" ) ]
    public void PurposeWorkspacePanes()
    {
        var studio = OpenRevision( TwoChapterBook( "<h1>First</h1><p>ﬀ stands here.</p>", "<h1 id='target-heading'>Second</h1><p>Plain.</p>" ) );
        foreach ( var ( workspace, front, panes ) in new[]
        {
            ( "review", "issues", new[] { "book", "annotations", "issues" } ), ( "publishing", "publication", [ "publication" ] )
        } )
        {
            Execute( studio, "workspace-" + workspace );
            Opened();
            SaveCapture( studio, workspace + "-workspace.png" );
            Execute( studio, "toggle-panel:" + front, "workspace-edit", "workspace-" + workspace );
            Assert.True( studio.ToolDock!.IsHidden( front ), "The closed panel is open again in " + workspace );
            Execute( studio, "layout-reset" );
            Opened();
            continue;

            void Opened()
            {
                studio.UpdateLayout();
                var dock = studio.ToolDock!;
                Assert.DoesNotContain( panes, dock.IsHidden );
                Assert.True( dock.IsSelected( front ) && studio.InspectorHost.IsVisible && studio.DocumentHost.IsEffectivelyVisible, workspace + " does not show its panel beside the text" );
            }
        }

        Execute( studio, "workspace-review", "toggle-panel:annotations" );
        studio.UpdateLayout();
        var add = studio.Commands[ "annotate-note" ].OfType<Button>().Single( button => studio.InspectorHost.IsVisualAncestorOf( button ) );
        Press();
        Assert.True( studio.State.Annotations.IsEmpty && studio.GlobalStatus.Text == ReadingText.SelectTextToAnnotate, "Without a selection: " + studio.GlobalStatus.Text );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "stands", 0 );
        code.Select( code.CaretOffset, "stands".Length );
        Dispatcher.UIThread.RunJobs();
        studio.DialogAnswers.AnnotationNote = ( _, _, _ ) => Task.FromResult<AnnotationNoteChoice?>( new( "Check the verb", "green" ) );
        Press();
        Assert.True( studio.State.Annotations.Single() is { Excerpt: "stands", Note: "Check the verb" } && !studio.Session.HasDrafts, studio.GlobalStatus.Text ?? "" );
        studio.CloseTestSession();
        return;

        void Press()
        {
            add.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            PumpCommand( studio );
        }
    }

    // Issue #420 ("Each workflow must work with one editing session and protect drafts/originals"; "Test workspace-specific availability, normal
    // editing, validation scope, export"): one session goes through the three workspaces with a valid draft and an invalid one. What cannot be done
    // says why and changes nothing, each command acts on the file it names, and the exported book holds the work of all three.
    [ AvaloniaFact( DisplayName = "One session structures, proofreads and publishes a book with a valid and an invalid draft, refuses with a reason and exports the work of all three workspaces" ) ]
    public void PurposeWorkspacesShareOneSession()
    {
        var studio = OpenRevision( TwoChapterBook( "<h1>First</h1><p>ﬀ stands here.</p>", "<h1 id='target-heading'>Second</h1><p>Plain.</p>" ) );
        var session = studio.Session;
        var committed = Snapshot( session.Project.After! );
        var first = session.Open( BookSide.Revision, "book.xhtml" );
        var second = session.Open( BookSide.Revision, "second.xhtml" );
        var sound = second.Draft;
        session.UpdateDraft( first, first.Draft.Replace( "here", "there", StringComparison.Ordinal ) );
        session.UpdateDraft( second, sound.Replace( "</p>", "", StringComparison.Ordinal ) );
        var ( valid, invalid, history ) = ( first.Draft, second.Draft, session.HistoryCount );
        var refusal = UiText.Format( ProjectsErrors.FixOrDiscardTheInvalidDraftOf, "second.xhtml" );

        // Structure: the invalid draft stops the change of the reading order.
        Execute( studio, "workspace-structure", "file-move-down:book.xhtml" );
        Assert.True( studio.GlobalStatus.Text!.Contains( refusal, StringComparison.Ordinal ), "Structure: " + studio.GlobalStatus.Text );
        Untouched();

        // Publishing: the panel names the invalid draft as what blocks the export, and the export is not offered.
        Execute( studio, "workspace-publishing" );
        Settle( studio );
        var drafts = studio.ShownPublicationReadiness!.Checks.Single( check => check.Kind == PublicationCheckKind.Drafts );
        Assert.True( drafts is { Level: PublicationCheckLevel.Blocking, Finding: PublicationFinding.InvalidDrafts }, "Publishing: " + drafts );
        Assert.False( Find<Button>( studio, "StudioPublicationExport" ).IsEnabled );
        Assert.True( studio.CommandUnavailable( "export" ) is { Length: > 0 } );
        Untouched();

        // Structure again, with both drafts sound: the named file moves, and the valid drafts are part of the change.
        session.UpdateDraft( second, sound.Replace( "Plain", "Simple", StringComparison.Ordinal ) );
        Execute( studio, "workspace-structure", "file-move-down:book.xhtml" );
        Assert.Equal( [ "second.xhtml", "book.xhtml" ], BookStructure.Read( session.Project.After! ).Spine.Select( node => node.Path ) );
        Assert.True( !session.HasDrafts && session.Project.After!.GetDocumentSource( "book.xhtml" ) == valid, "The valid draft is not in the moved book" );

        // Review: the finding is corrected in its own chapter and the other chapter stays.
        Execute( studio, "workspace-review" );
        Assert.Single( ReadProofingCandidates( studio, "proof-typography" ) );
        Find<ListBox>( studio, "StudioProofingIssues" ).SelectedIndex = 0;
        var ( confirmation, replacing ) = OpenViewDialog<ConfirmationDialog>( studio, "replace-proof-issue" );
        InvokeTextDialogButton( confirmation, ControlsText.Apply, replacing );
        CheckTwoChapterSources( studio, valid.Replace( "ﬀ", "ff", StringComparison.Ordinal ), sound.Replace( "Plain", "Simple", StringComparison.Ordinal ) );

        // Publishing: validation covers the whole committed book, and the export writes it.
        Execute( studio, "validation", "workspace-publishing" );
        Settle( studio );
        Assert.True( ReferenceEquals( session, studio.Session ) && studio.CommandUnavailable( "export" ) is null, studio.CommandUnavailable( "export" ) );
        var path = Path.Combine( TempDirectory, "three-workspaces.epub" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        Find<Button>( studio, "StudioPublicationExport" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => File.Exists( path ), () => studio.GlobalStatus.Text ?? "" );
        Settle( studio );
        var exported = Task.Run( () => Book.LoadAsync( path ) ).GetAwaiter().GetResult();
        Assert.True( Preserved( exported, Snapshot( session.Project.After! ) ), "The exported book differs from the revision" );

        for ( var step = session.HistoryCount; step > history; step -- )
        {
            Execute( studio, "undo" );
        }
        Assert.True( !session.CanUndo && Preserved( session.Project.After!, committed ), "Undo does not lead back to the opened book" );
        studio.CloseTestSession();
        return;

        void Untouched() => Assert.True( first.Draft == valid && second.Draft == invalid && session.HistoryCount == history && Preserved( session.Project.After!, committed ),
            "A refused command changed the book, a draft or the history" );
    }
}
