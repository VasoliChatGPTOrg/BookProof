

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    [ AvaloniaFact( DisplayName = "Dictionary panels show both lexicons and retain independent docking from proofing issues" ) ]
    public void CheckProofingDictionariesPanel()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='sr-Latn'><head><title>Words</title></head><body><p>knjiga</p></body></html>";
        var studio = OpenRevisionWithProofingTerm( source, "sr-Cyrl", "слово" );
        PickProofingTerm( studio, "knjiga" );
        var ( entry, add ) = OpenViewDialog<ProofingTermDialog>( studio, "add-personal-word" );
        InvokeTextDialogButton( entry, ControlsText.Apply, add );
        Execute( studio, "panel-issues", "panel-dictionaries" );
        var dock = studio.ToolDock!;
        Assert.True( dock.IsSelected( "issues" ) && dock.IsSelected( "dictionaries" ) );
        var project = Find<ListBox>( studio, "StudioProjectDictionaryTerms" );
        var personal = Find<ListBox>( studio, "StudioPersonalDictionaryTerms" );
        Assert.True( project.Items.OfType<ViewChoice<ProofingTerm>>().Single().Value == new ProofingTerm( "sr-Cyrl", "слово" ) );
        Assert.True( personal.Items.OfType<ViewChoice<ProofingTerm>>().Single().Value == new ProofingTerm( "sr-Latn", "knjiga" ) );
        Execute( studio, "panel-dictionaries" );
        Assert.True( dock.IsHidden( "dictionaries" ) && dock.IsSelected( "issues" ) );
        Execute( studio, "panel-dictionaries" );
        Pump( studio.ChangeToolDockAsync( "float", "dictionaries" ) );
        ReopenProject( studio, "dictionary-panel.bookproof" );
        Assert.True( studio.ToolDock!.IsFloating( "dictionaries" ) && studio.ToolDock.IsSelected( "issues" ) );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && !studio.Session.HasDrafts );
    }
}
