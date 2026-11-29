using BookProof.App.Dialogs.Proofing;

internal sealed partial class GuiSuite
{
    private void CheckProofingDictionaries()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Words</title></head><body><p>pаssage</p></body></html>";
        var studio = OpenRevisionSource( source );
        studio.State.ProjectDictionary.Add( ProofingTerm.Create( "en", "pаssage" ) );
        Check( ReadProofingCandidates( studio ).Length == 0 );
        var ( dialog, saving ) = OpenTextDialog<ProofingDictionariesDialog>( studio, "manage-dictionaries" );
        Find<ListBox>( dialog, "DictionaryEntries" ).SelectedIndex = 0;
        Find<TextBox>( dialog, "DictionaryTerm" ).Text = "accepted";
        Find<Button>( dialog, "DictionaryUpdate" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Find<ComboBox>( dialog, "DictionaryScope" ).SelectedIndex = 1;
        Find<TextBox>( dialog, "DictionaryLanguage" ).Text = "fr";
        Find<TextBox>( dialog, "DictionaryTerm" ).Text = "cafe\u0301";
        Find<Button>( dialog, "DictionaryUpdate" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        InvokeTextDialogButton( dialog, UiText.Apply, saving );
        Check( studio.State.ProjectDictionary.Single().Text == "accepted" );
        Check( ReadProofingCandidates( studio, "issue-navigation" ).Single().Evidence == "pаssage" );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && studio.Session.HistoryCount == 0 );
        studio.CloseTestSession();

        var second = OpenRevisionSource( source );
        var ( reopened, pending ) = OpenTextDialog<ProofingDictionariesDialog>( second, "manage-dictionaries" );
        var list = Find<ListBox>( reopened, "DictionaryEntries" );
        Check( list.Items.Count == 0 );
        Find<ComboBox>( reopened, "DictionaryScope" ).SelectedIndex = 1;
        Check( list.Items.OfType<ViewChoice<ProofingTerm>>().Single().Value == new ProofingTerm( "fr", "café" ) );
        list.SelectedIndex = 0;
        Find<Button>( reopened, "DictionaryRemove" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        InvokeTextDialogButton( reopened, UiText.Cancel, pending );
        var ( unchanged, cancelling ) = OpenTextDialog<ProofingDictionariesDialog>( second, "manage-dictionaries" );
        Find<ComboBox>( unchanged, "DictionaryScope" ).SelectedIndex = 1;
        Check( Find<ListBox>( unchanged, "DictionaryEntries" ).Items.Count == 1 );
        InvokeTextDialogButton( unchanged, UiText.Cancel, cancelling );
        second.CloseTestSession();
    }
}
