using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using AvaloniaEdit.Editing;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Ribbon.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    // Shared by the proofing rule, exclusion, ignore, navigation and dictionary tests: one owner for the closing check
    // that the Revision's book.xhtml is still the opened source with no history step, and for closing the session,
    // required by the duplicate-code gate (tools/BookProof.CodeMetrics);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static void CloseUnchangedSource( StudioWindow studio, string source )
    {
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && studio.Session.HistoryCount == 0 );
        studio.CloseTestSession();
    }

    [ AvaloniaFact( DisplayName = "Dictionary management edits project terms and keeps personal dictionary entries across projects" ) ]
    public void CheckProofingDictionaries()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Words</title></head><body><p>pаssage</p></body></html>";
        var studio = OpenRevisionWithProofingTerm( source, "en", "pаssage" );
        Assert.Empty( ReadProofingCandidates( studio ) );
        var ( dialog, saving ) = OpenViewDialog<ProofingDictionariesDialog>( studio, "manage-dictionaries" );
        Find<ListBox>( dialog, "DictionaryEntries" ).SelectedIndex = 0;
        Find<TextBox>( dialog, "DictionaryTerm" ).Text = "accepted";
        Find<Button>( dialog, "DictionaryUpdate" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Find<ComboBox>( dialog, "DictionaryScope" ).SelectedIndex = 1;
        Find<TextBox>( dialog, "DictionaryLanguage" ).Text = "fr";
        Find<TextBox>( dialog, "DictionaryTerm" ).Text = "cafe\u0301";
        Find<Button>( dialog, "DictionaryUpdate" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        InvokeTextDialogButton( dialog, ControlsText.Apply, saving );
        Assert.Equal( "accepted", studio.State.ProjectDictionary.Single().Text );
        Assert.Equal( "pаssage", ReadProofingCandidates( studio, "issue-navigation" ).Single().Evidence );
        CloseUnchangedSource( studio, source );

        var second = OpenRevisionSource( source );
        var ( reopened, pending ) = OpenViewDialog<ProofingDictionariesDialog>( second, "manage-dictionaries" );
        var list = Find<ListBox>( reopened, "DictionaryEntries" );
        Assert.Empty( list.Items );
        Find<ComboBox>( reopened, "DictionaryScope" ).SelectedIndex = 1;
        Assert.True( list.Items.OfType<ViewChoice<ProofingTerm>>().Single().Value == new ProofingTerm( "fr", "café" ) );
        list.SelectedIndex = 0;
        Find<Button>( reopened, "DictionaryRemove" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        InvokeTextDialogButton( reopened, ControlsText.Cancel, pending );
        var ( unchanged, cancelling ) = OpenViewDialog<ProofingDictionariesDialog>( second, "manage-dictionaries" );
        Find<ComboBox>( unchanged, "DictionaryScope" ).SelectedIndex = 1;
        Assert.Single( Find<ListBox>( unchanged, "DictionaryEntries" ).Items );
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
        Assert.Contains( ProofingText.PersonalDictionaryChanged, second.GlobalStatus.Text, StringComparison.Ordinal );
        Assert.True( File.ReadAllText( settings ).Contains( "livre", StringComparison.Ordinal ) && second.State.ProjectDictionary.Count == 0 );
        Assert.True( buffer is { Draft: draft, Error: not null } && second.Session.ChangeVersion == version &&
               second.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
    }

    [ AvaloniaFact( DisplayName = "Adding an accepted term only updates the selected project dictionary and its findings" ) ]
    public void CheckAddProjectProofingTerm()
    {
        const string term = "pаssage";
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Words</title></head><body><p>" + term + "</p></body></html>";
        var studio = OpenRevisionSource( source );
        Assert.Single( ReadProofingCandidates( studio ) );
        PickProofingTerm( studio, term );
        foreach ( var answer in new[] { ControlsText.Cancel, ControlsText.Apply } )
        {
            var ( dialog, adding ) = OpenViewDialog<ProofingTermDialog>( studio, "add-project-word" );
            Assert.Equal( "en", Find<TextBox>( dialog, "ProofingTermLanguage" ).Text );
            Assert.True( Find<TextBox>( dialog, "ProofingNewTerm" ).Text == term );
            InvokeTextDialogButton( dialog, answer, adding );
            Assert.True( studio.State.ProjectDictionary.Count == ( answer == ControlsText.Cancel ? 0 : 1 ) );
        }
        Assert.Empty( ReadProofingCandidates( studio, "issue-navigation" ) );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();

        var other = OpenRevisionSource( source );
        Assert.True( other.State.ProjectDictionary.Count == 0 && ReadProofingCandidates( other ).Length == 1 );
    }

    [ AvaloniaFact( DisplayName = "The personal dictionary deduplicates canonical Unicode and retains distinct script tags across projects" ) ]
    public void CheckAddPersonalProofingTerm()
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
        Assert.True( !studio.Session.Dirty && studio.State.ProjectDictionary.Count == 0 && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();

        var other = OpenRevisionSource( source );
        var ( dictionary, showing ) = OpenViewDialog<ProofingDictionariesDialog>( other, "manage-dictionaries" );
        Find<ComboBox>( dictionary, "DictionaryScope" ).SelectedIndex = 1;
        var terms = Find<ListBox>( dictionary, "DictionaryEntries" ).Items.OfType<ViewChoice<ProofingTerm>>().Select( row => row.Value ).ToArray();
        Assert.True( terms.ToHashSet().SetEquals( [ new( "sr-Latn", "čita" ), new( "sr-Cyrl", "čita" ) ] ) );
        InvokeTextDialogButton( dictionary, ControlsText.Cancel, showing );
        Assert.Empty( other.State.ProjectDictionary );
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
