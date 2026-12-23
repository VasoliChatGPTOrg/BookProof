using Avalonia.LogicalTree;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    // #687, transferred from #388: "Add Citation works against the actual editable document and exact selection in Edit and References/Research (and other eligible custom/Compare editable surfaces),
    // using the same command and transaction. It must never target a hidden editor or read-only reference". Edit and References have their checks in ReferenceChecks.CitationInsertion.
    [ AvaloniaFact( DisplayName = "Add citation beside a read-only edition cites at the selection of the revision, in the Compare workspace and from the ribbon of a workspace of the reader's own" ) ]
    public void AddCitationBesideAnEdition()
    {
        const string word = "shown";
        const string span = "<span id=\"bookproof-citation-1\">(Kant, 1790)</span>";
        var ( studio, original, baseline ) = OpenCitedEditions();
        CustomWorkspace citing = new( "citing",
            "Citing",
            WorkspaceKind.Compare,
            [ StudioRibbonTab.View ],
            [],
            "cite",
            [ new( "cite", "Cite", [ new( "citations", "Citations", [ new( "add-citation", RibbonCommandSize.Large ) ] ) ] ) ],
            EditingArrangement.Editing,
            WorkspaceLayoutKind.Compare,
            null );
        var file = Path.Combine( TempDirectory, "citing.bpworkspace" );
        File.WriteAllText( file, CustomWorkspaceFile.Serialize( citing ) );
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( file );
        Execute( studio, "workspace-import" );

        CiteIn( "workspace-compare", () => Execute( studio, "add-citation" ) );
        CiteIn( "workspace-custom:citing", CiteFromOwnRibbon );
        Assert.True( Preserved( original, baseline ), "The original changed" );
        studio.CloseTestSession();
        return;

        void CiteFromOwnRibbon()
        {
            var own = studio.Ribbon.Items.OfType<TabItem>().Single( tab => tab.Tag as string == "cite" );
            var button = own.GetLogicalDescendants().OfType<Button>().Single( button => button.Tag as string == "add-citation" );
            Assert.True( ReferenceEquals( studio.Ribbon.SelectedItem, own ) && button.IsEnabled );
            button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.WhenIdleAsync() );
        }

        void CiteIn( string workspace, Action cite )
        {
            Execute( studio, workspace );
            Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Compare && studio.Views[ BookSide.Original ].Host is not null && studio.Views[ BookSide.Revision ].Host is not null, workspace );
            PlaceCodeCaret( studio, BookSide.Original, "book.xhtml", word, 0 );
            Assert.Equal( SourceEditingText.SelectAWritableRevisionXHTMLResourceFirst, AddCitationRefusal( studio ) );

            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", word, 0 );
            var ( start, history ) = ( code.CaretOffset, studio.Session.HistoryCount );
            code.Select( start, word.Length );
            Dispatcher.UIThread.RunJobs();
            var offered = AnswerCitation( studio, CitationPlacement.AtCaret );
            cite();
            var view = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
            Assert.True( offered() is { SelectedText: word } && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == CitationInsertSource.Insert( start + word.Length, span )
                && studio.Session.HistoryCount == history + 1 && ( view.SelectionStart, view.SelectionEnd ) == ( start, start + word.Length ),
                $"{workspace} did not cite at the selection of the revision in one step: {studio.GlobalStatus.Text}" );
            Execute( studio, "undo" );
            Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == CitationInsertSource && studio.Session.Project.Citations.Occurrences.IsEmpty, workspace );
        }
    }

    /// <summary>The insertion source as a read-only original and as the revision beside it, with records to cite.</summary>
    private ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> Baseline ) OpenCitedEditions()
    {
        var ( original, revision ) = ( Sample( "revision.epub" ), Sample( "revision.epub" ) );
        foreach ( var book in new[] { original, revision } )
        {
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", CitationInsertSource ) );
        }

        var baseline = Snapshot( original );
        var studio = OpenBooks( original, revision );
        GiveCitationRecords( studio );
        return ( studio, original, baseline );
    }
}
