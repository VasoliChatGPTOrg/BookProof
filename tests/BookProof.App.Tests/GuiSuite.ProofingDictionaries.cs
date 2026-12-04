using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void CheckProofingDictionaries()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Words</title></head><body><p>pаssage</p></body></html>";
        var studio = OpenRevisionWithProofingTerm( source, "en", "pаssage" );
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

        var buffer = second.Session.Open( BookSide.Revision, "book.xhtml" );
        const string draft = "<html><p>";
        second.Session.UpdateDraft( buffer, draft );
        var version = second.Session.ChangeVersion;
        var ( stale, editing ) = OpenTextDialog<ProofingDictionariesDialog>( second, "manage-dictionaries" );
        Find<ComboBox>( stale, "DictionaryScope" ).SelectedIndex = 1;
        Find<ListBox>( stale, "DictionaryEntries" ).SelectedIndex = 0;
        Find<Button>( stale, "DictionaryRemove" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        var settings = Path.Combine( Path.GetDirectoryName( second.Appearance.SettingsPath )!, "proofing-dictionary.json" );
        ProofingTerm[] external = [ new( "fr", "café" ), new( "fr", "livre" ) ];
        PreferenceFile.WriteJson( settings, external );
        InvokeTextDialogButton( stale, UiText.Apply, editing );
        Check( second.GlobalStatus.Text?.Contains( UiText.PersonalDictionaryChanged, StringComparison.Ordinal ) == true );
        Check( File.ReadAllText( settings ).Contains( "livre", StringComparison.Ordinal ) && second.State.ProjectDictionary.Count == 0 );
        Check( buffer.Draft == draft && buffer.Error is not null && second.Session.ChangeVersion == version &&
            second.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        second.CloseTestSession();
    }

    private void CheckAddProjectProofingTerm()
    {
        const string term = "pаssage";
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Words</title></head><body><p>" + term + "</p></body></html>";
        var studio = OpenRevisionSource( source );
        Check( ReadProofingCandidates( studio ).Length == 1 );
        PickProofingTerm( studio, term );
        foreach ( var answer in new[] { UiText.Cancel, UiText.Apply } )
        {
            var ( dialog, adding ) = OpenTextDialog<ProofingTermDialog>( studio, "add-project-word" );
            Check( Find<TextBox>( dialog, "ProofingTermLanguage" ).Text == "en" );
            Check( Find<TextBox>( dialog, "ProofingNewTerm" ).Text == term );
            InvokeTextDialogButton( dialog, answer, adding );
            Check( studio.State.ProjectDictionary.Count == ( answer == UiText.Cancel ? 0 : 1 ) );
        }
        Check( ReadProofingCandidates( studio, "issue-navigation" ).Length == 0 );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();

        var other = OpenRevisionSource( source );
        Check( other.State.ProjectDictionary.Count == 0 && ReadProofingCandidates( other ).Length == 1 );
        other.CloseTestSession();
    }

    private void CheckAddPersonalProofingTerm()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='sr-Latn'><head><title>Words</title></head><body><p>čita čita</p></body></html>";
        var studio = OpenRevisionSource( source );
        studio.Session.MarkSaved();
        foreach ( var ( word, language ) in new[]
        {
            ( "čita", "sr-Latn" ), ( "čita", "sr-Latn" ), ( "čita", "sr-Cyrl" )
        } )
        {
            PickProofingTerm( studio, word );
            var ( dialog, command ) = OpenTextDialog<ProofingTermDialog>( studio, "add-personal-word" );
            Find<TextBox>( dialog, "ProofingTermLanguage" ).Text = language;
            InvokeTextDialogButton( dialog, UiText.Apply, command );
        }
        Check( !studio.Session.Dirty && studio.State.ProjectDictionary.Count == 0 && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();

        var other = OpenRevisionSource( source );
        var ( dictionary, showing ) = OpenTextDialog<ProofingDictionariesDialog>( other, "manage-dictionaries" );
        Find<ComboBox>( dictionary, "DictionaryScope" ).SelectedIndex = 1;
        var terms = Find<ListBox>( dictionary, "DictionaryEntries" ).Items.OfType<ViewChoice<ProofingTerm>>().Select( row => row.Value ).ToArray();
        Check( terms.ToHashSet().SetEquals( [ new( "sr-Latn", "čita" ), new( "sr-Cyrl", "čita" ) ] ) );
        InvokeTextDialogButton( dictionary, UiText.Cancel, showing );
        Check( other.State.ProjectDictionary.Count == 0 );
        other.CloseTestSession();
    }

    private static void PickProofingTerm( StudioWindow studio, string term )
    {
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", term, 0 );
        var anchor = code.CaretOffset;
        new SourceSelection( anchor, anchor + term.Length ).Restore( code, true );
    }

    private StudioWindow OpenRevisionWithProofingTerm( string source, string language, string term )
    {
        var studio = OpenRevisionSource( source );
        studio.State.ProjectDictionary.Add( ProofingTerm.Create( language, term ) );
        return studio;
    }
}
