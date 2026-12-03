using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void CheckProofingDictionariesPanel()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='sr-Latn'><head><title>Words</title></head><body><p>knjiga</p></body></html>";
        var studio = OpenRevisionWithProofingTerm( source, "sr-Cyrl", "слово" );
        PickProofingTerm( studio, "knjiga" );
        var ( entry, add ) = OpenTextDialog<ProofingTermDialog>( studio, "add-personal-word" );
        InvokeTextDialogButton( entry, UiText.Apply, add );
        Execute( studio, "panel-issues", "panel-dictionaries" );
        var dock = studio.ToolDock!;
        Check( dock.IsSelected( "issues" ) && dock.IsSelected( "dictionaries" ) );
        var project = Find<ListBox>( studio, "StudioProjectDictionaryTerms" );
        var personal = Find<ListBox>( studio, "StudioPersonalDictionaryTerms" );
        Check( project.Items.OfType<ViewChoice<ProofingTerm>>().Single().Value == new ProofingTerm( "sr-Cyrl", "слово" ) );
        Check( personal.Items.OfType<ViewChoice<ProofingTerm>>().Single().Value == new ProofingTerm( "sr-Latn", "knjiga" ) );
        Execute( studio, "panel-dictionaries" );
        Check( dock.IsHidden( "dictionaries" ) && dock.IsSelected( "issues" ) );
        Execute( studio, "panel-dictionaries" );
        Pump( studio.ChangeToolDockAsync( "float", "dictionaries" ) );
        ReopenProject( studio, "dictionary-panel.bookproof" );
        Check( studio.ToolDock!.IsFloating( "dictionaries" ) && studio.ToolDock.IsSelected( "issues" ) );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && !studio.Session.HasDrafts );
        studio.CloseTestSession();
    }
}
