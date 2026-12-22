using Avalonia.Input.TextInput;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    [ AvaloniaFact( DisplayName = "Editing and importing autocorrect lists is explicit, rejects duplicate conflicts and preserves author text" ) ]
    public void CheckAutocorrectList()
    {
        var studio = OpenRevision( LinkBook() );
        var book = studio.Session.Project.After!;
        var baseline = Snapshot( book );
        var path = Path.Combine( TempDirectory, "replacement-list.tsv" );
        File.WriteAllText( path, "sr-Latn\tknjgia\tknjiga" );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult( patterns.Contains( "*.tsv" ) ? path : null );
        var ( dialog, command ) = OpenViewDialog<AutocorrectListDialog>( studio, "autocorrect-list" );
        var input = Find<TextBox>( dialog, "AutocorrectRules" );
        var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, ControlsText.Apply ) );
        input.Text = "en\tteh\tthe\nen\tTEH\tten";
        Assert.True( !apply.IsEnabled && studio.State.AutocorrectRules.Count == 0 );
        input.Text = "en\tteh\tthe";
        Find<Button>( dialog, "AutocorrectImport" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => ViewWindows<AutocorrectListDialog>( studio ).Any( window => !ReferenceEquals( dialog, window ) ) );
        var preview = ViewWindows<AutocorrectListDialog>( studio ).Single();
        Assert.Equal( 2, AutocorrectRule.Parse( Find<TextBox>( preview, "AutocorrectRules" ).Text! ).Count );
        InvokeTextDialogButton( preview, ControlsText.Apply, command );
        Assert.True( studio.State.AutocorrectRules.Count == 2 && Preserved( book, baseline ) && studio.Session.HistoryCount == 0 );
        ReopenProject( studio, "autocorrect-list.bookproof" );
        Assert.Contains( studio.State.AutocorrectRules, rule => rule is { Language: "sr-Latn", Source: "knjgia", Replacement: "knjiga" } );
    }

    [ AvaloniaFact( DisplayName = "Opt-in autocorrect changes typed boundaries only and restores the original token in one Undo" ) ]
    public void CheckAutocorrectTyping()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Typing</title></head><body><p id='typing'>Teh</p></body></html>";
        var studio = OpenRevisionSource( source );
        studio.State.AutocorrectRules = [ new( "en", "teh", "the" ) ];
        var ( dialog, editing ) = OpenViewDialog<AutocorrectOptionsDialog>( studio, "autocorrect-options" );
        Find<CheckBox>( dialog, "AutocorrectEnabled" ).IsChecked = true;
        InvokeTextDialogButton( dialog, ControlsText.Apply, editing );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Teh", 3 );
        code.Document.Insert( code.CaretOffset, " " );
        Assert.True( code.Text.Contains( "Teh ", StringComparison.Ordinal ) );
        Execute( studio, "undo" );
        code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Teh", 3 );
        Assert.Equal( "The ", studio.State.Autocorrect.ForXhtmlBoundary( code.Text, code.CaretOffset, " ", "en", studio.State.AutocorrectRules )?.After );

        TypeSpace();
        Assert.True( code.Text.Contains( "The ", StringComparison.Ordinal ), code.Text );
        Execute( studio, "undo" );
        Assert.True( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == source );

        Execute( studio, "view-design" );
        var paragraph = DesignParagraphWithId( studio, "typing" );
        paragraph.OpenEditor( 3, 3 );
        var request = new TextInputMethodClientRequestedEventArgs
        {
            RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
        };
        paragraph.Editor.RaiseEvent( request );
        request.Client!.SetPreeditText( "æ", 1 );
        TypeSpace();
        Assert.StartsWith( "Teh", paragraph.Editor.Text ?? "", StringComparison.Ordinal );
        studio.CloseTestSession();
        return;

        void TypeSpace()
        {
            studio.KeyPress( Key.Space, RawInputModifiers.None, PhysicalKey.Space, " " );
            studio.KeyTextInput( " " );
            studio.KeyRelease( Key.Space, RawInputModifiers.None, PhysicalKey.Space, " " );
            Dispatcher.UIThread.RunJobs();
        }
    }
}
