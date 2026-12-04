using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void CheckAutocorrectList()
    {
        var studio = OpenRevision( LinkBook() );
        var book = studio.Session.Project.After!;
        var baseline = Snapshot( book );
        var path = Path.Combine( TempDirectory, "replacement-list.tsv" );
        File.WriteAllText( path, "sr-Latn\tknjgia\tknjiga" );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult<string?>( patterns.Contains( "*.tsv" ) ? path : null );
        var ( dialog, command ) = OpenTextDialog<AutocorrectListDialog>( studio, "autocorrect-list" );
        var input = Find<TextBox>( dialog, "AutocorrectRules" );
        var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, UiText.Apply ) );
        input.Text = "en\tteh\tthe\nen\tTEH\tten";
        Check( !apply.IsEnabled && studio.State.AutocorrectRules.Count == 0 );
        input.Text = "en\tteh\tthe";
        Find<Button>( dialog, "AutocorrectImport" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => studio.OwnedWindows.OfType<AutocorrectListDialog>().Any( window => !ReferenceEquals( dialog, window ) ) );
        var preview = studio.OwnedWindows.OfType<AutocorrectListDialog>().Single();
        Check( AutocorrectRule.Parse( Find<TextBox>( preview, "AutocorrectRules" ).Text! ).Count == 2 );
        InvokeTextDialogButton( preview, UiText.Apply, command );
        Check( studio.State.AutocorrectRules.Count == 2 && Preserved( book, baseline ) && studio.Session.HistoryCount == 0 );
        ReopenProject( studio, "autocorrect-list.bookproof" );
        Check( studio.State.AutocorrectRules.Any( rule => rule is { Language: "sr-Latn", Source: "knjgia", Replacement: "knjiga" } ) );
        studio.CloseTestSession();
    }

    private void CheckAutocorrectTyping()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Typing</title></head><body><p id='typing'>Teh</p></body></html>";
        var studio = OpenRevisionSource( source );
        studio.State.AutocorrectRules = [ new( "en", "teh", "the" ) ];
        var ( dialog, editing ) = OpenTextDialog<AutocorrectOptionsDialog>( studio, "autocorrect-options" );
        Find<CheckBox>( dialog, "AutocorrectEnabled" ).IsChecked = true;
        InvokeTextDialogButton( dialog, UiText.Apply, editing );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Teh", 3 );
        code.Document.Insert( code.CaretOffset, " " );
        Check( code.Text.Contains( "Teh ", StringComparison.Ordinal ) );
        Execute( studio, "undo" );
        code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Teh", 3 );
        Check( studio.State.Autocorrect.ForXhtmlBoundary( code.Text, code.CaretOffset, " ", "en", studio.State.AutocorrectRules )?.After == "The " );

        TypeSpace();
        Check( code.Text.Contains( "The ", StringComparison.Ordinal ), code.Text );
        Execute( studio, "undo" );
        Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == source );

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
        Check( ( paragraph.Editor.Text ?? "" ).StartsWith( "Teh", StringComparison.Ordinal ) );
        studio.CloseTestSession();

        void TypeSpace()
        {
            studio.KeyPress( Key.Space, RawInputModifiers.None, PhysicalKey.Space, " " );
            studio.KeyTextInput( " " );
            studio.KeyRelease( Key.Space, RawInputModifiers.None, PhysicalKey.Space, " " );
            Dispatcher.UIThread.RunJobs();
        }
    }
}
