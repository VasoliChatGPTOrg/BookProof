using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void CheckProofingDictionaries()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Words</title></head><body><p>pаssage</p></body></html>";
        var studio = OpenRevisionWithProofingTerm( source, "en", "pаssage" );
        Check( ReadProofingCandidates( studio ).Length == 0 );
        var ( dialog, saving ) = OpenViewDialog<ProofingDictionariesDialog>( studio, "manage-dictionaries" );
        Find<ListBox>( dialog, "DictionaryEntries" ).SelectedIndex = 0;
        Find<TextBox>( dialog, "DictionaryTerm" ).Text = "accepted";
        Find<Button>( dialog, "DictionaryUpdate" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Find<ComboBox>( dialog, "DictionaryScope" ).SelectedIndex = 1;
        Find<TextBox>( dialog, "DictionaryLanguage" ).Text = "fr";
        Find<TextBox>( dialog, "DictionaryTerm" ).Text = "cafe\u0301";
        Find<Button>( dialog, "DictionaryUpdate" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        InvokeTextDialogButton( dialog, ControlsText.Apply, saving );
        Check( studio.State.ProjectDictionary.Single().Text == "accepted" );
        Check( ReadProofingCandidates( studio, "issue-navigation" ).Single().Evidence == "pаssage" );
        CloseUnchangedSource( studio, source );

        var second = OpenRevisionSource( source );
        var ( reopened, pending ) = OpenViewDialog<ProofingDictionariesDialog>( second, "manage-dictionaries" );
        var list = Find<ListBox>( reopened, "DictionaryEntries" );
        Check( list.Items.Count == 0 );
        Find<ComboBox>( reopened, "DictionaryScope" ).SelectedIndex = 1;
        Check( list.Items.OfType<ViewChoice<ProofingTerm>>().Single().Value == new ProofingTerm( "fr", "café" ) );
        list.SelectedIndex = 0;
        Find<Button>( reopened, "DictionaryRemove" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        InvokeTextDialogButton( reopened, ControlsText.Cancel, pending );
        var ( unchanged, cancelling ) = OpenViewDialog<ProofingDictionariesDialog>( second, "manage-dictionaries" );
        Find<ComboBox>( unchanged, "DictionaryScope" ).SelectedIndex = 1;
        Check( Find<ListBox>( unchanged, "DictionaryEntries" ).Items.Count == 1 );
        InvokeTextDialogButton( unchanged, ControlsText.Cancel, cancelling );

        var buffer = second.Session.Open( BookSide.Revision, "book.xhtml" );
        const string draft = "<html><p>";
        second.Session.UpdateDraft( buffer, draft );
        var version = second.Session.ChangeVersion;
        var ( stale, editing ) = OpenViewDialog<ProofingDictionariesDialog>( second, "manage-dictionaries" );
        Find<ComboBox>( stale, "DictionaryScope" ).SelectedIndex = 1;
        Find<ListBox>( stale, "DictionaryEntries" ).SelectedIndex = 0;
        Find<Button>( stale, "DictionaryRemove" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        var settings = Path.Combine( Path.GetDirectoryName( second.Appearance.SettingsPath )!, "proofing-dictionary.json" );
        ImmutableArray<ProofingTerm> external = [ new( "fr", "café" ), new( "fr", "livre" ) ];
        var competing = new PersonalProofingDictionary( settings );
        Pump( competing.ReplaceAsync( competing.Current, external, CancellationToken.None ) );
        InvokeTextDialogButton( stale, ControlsText.Apply, editing );
        Check( second.GlobalStatus.Text?.Contains( ProofingText.PersonalDictionaryChanged, StringComparison.Ordinal ) == true );
        Check( File.ReadAllText( settings ).Contains( "livre", StringComparison.Ordinal ) && second.State.ProjectDictionary.Count == 0 );
        Check( buffer is { Draft: draft, Error: not null } && second.Session.ChangeVersion == version &&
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
        foreach ( var answer in new[] { ControlsText.Cancel, ControlsText.Apply } )
        {
            var ( dialog, adding ) = OpenViewDialog<ProofingTermDialog>( studio, "add-project-word" );
            Check( Find<TextBox>( dialog, "ProofingTermLanguage" ).Text == "en" );
            Check( Find<TextBox>( dialog, "ProofingNewTerm" ).Text == term );
            InvokeTextDialogButton( dialog, answer, adding );
            Check( studio.State.ProjectDictionary.Count == ( answer == ControlsText.Cancel ? 0 : 1 ) );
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
            var ( dialog, command ) = OpenViewDialog<ProofingTermDialog>( studio, "add-personal-word" );
            Find<TextBox>( dialog, "ProofingTermLanguage" ).Text = language;
            InvokeTextDialogButton( dialog, ControlsText.Apply, command );
        }
        Check( !studio.Session.Dirty && studio.State.ProjectDictionary.Count == 0 && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();

        var other = OpenRevisionSource( source );
        var ( dictionary, showing ) = OpenViewDialog<ProofingDictionariesDialog>( other, "manage-dictionaries" );
        Find<ComboBox>( dictionary, "DictionaryScope" ).SelectedIndex = 1;
        var terms = Find<ListBox>( dictionary, "DictionaryEntries" ).Items.OfType<ViewChoice<ProofingTerm>>().Select( row => row.Value ).ToArray();
        Check( terms.ToHashSet().SetEquals( [ new( "sr-Latn", "čita" ), new( "sr-Cyrl", "čita" ) ] ) );
        InvokeTextDialogButton( dictionary, ControlsText.Cancel, showing );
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
