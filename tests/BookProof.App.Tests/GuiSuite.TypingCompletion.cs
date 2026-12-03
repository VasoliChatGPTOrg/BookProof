using Avalonia.Input;

internal sealed partial class GuiSuite
{
    /// <summary>Both sides hold the navigation book and the Revision's first document is open in Code.</summary>
    private ( StudioWindow Studio, Book Revision, AvaloniaEdit.TextEditor Editor ) OpenNavigationCode()
    {
        var ( studio, book ) = OpenEditedNavigationBooks();
        Execute( studio, "view-code" );
        return ( studio, book, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] );
    }

    /// <summary>The Edit workspace with the navigation book on both sides; the Revision is returned for inspection.</summary>
    private ( StudioWindow Studio, Book Revision ) OpenEditedNavigationBooks()
    {
        var revision = NavigationBook();
        return ( OpenBooks( NavigationBook(), revision, "edit" ), revision );
    }

    private void TypingCompletion() => Test( "Completion is offered while typing a tag or attribute, stays silent in prose and comments, inserts only a chosen suggestion, and the manual-only preference turns it off without touching the shortcut",
        () =>
    {
        var ( studio, book, editor ) = OpenNavigationCode();
        var baseline = editor.Text;
        var bodyEnd = baseline.LastIndexOf( "</body>", StringComparison.Ordinal );
        editor.TextArea.Focus();

        // What typing leaves behind: the popup once the pause has passed, or nothing.
        AvaloniaEdit.CodeCompletion.CompletionWindow? Typed( string text )
        {
            foreach ( var character in text )
            {
                studio.KeyTextInput( character.ToString() );
            }

            Dispatcher.UIThread.RunJobs();
            WaitForUi( () => studio.TypingCompletionTask.IsCompleted );
            Dispatcher.UIThread.RunJobs();
            return studio.ActiveSourceCompletion;
        }

        void Restart( string text, int caret )
        {
            studio.ActiveSourceCompletion?.Close();
            editor.Text = text;
            editor.CaretOffset = caret;
            editor.TextArea.Focus();
            Dispatcher.UIThread.RunJobs();
        }

        // Opening a tag offers element names; the prefix typed next filters the same popup and nothing is inserted unasked.
        Restart( baseline, bodyEnd );
        var popup = Typed( "<" ) ?? throw new Exception( "Typing < offered nothing: " + studio.GlobalStatus.Text );
        Check( popup.CompletionList.CompletionData.Any( entry => entry.Text == "strong" ) && editor.Text == baseline.Insert( bodyEnd, "<" ), "The popup does not offer element names, or typing inserted more than the character" );
        Check( ReferenceEquals( Typed( "st" ), popup ) && editor.Text == baseline.Insert( bodyEnd, "<st" ), "Typing a prefix replaced or closed the popup" );
        SaveCapture( studio, "typing-completion.png" );
        var strong = popup.CompletionList.CompletionData.Single( entry => entry.Text == "strong" );
        popup.CompletionList.SelectedItem = strong;
        popup.CompletionList.RequestInsertion( EventArgs.Empty );
        Dispatcher.UIThread.RunJobs();
        Check( editor.Text == baseline.Insert( bodyEnd, "<strong" ) && editor.CaretOffset == bodyEnd + 7 && studio.ActiveSourceCompletion is null, "The chosen element did not replace exactly the typed prefix" );

        // A space inside the tag offers attribute names, and an opening quote offers the attribute's values.
        popup = Typed( " " ) ?? throw new Exception( "A space inside a tag offered no attribute names" );
        Check( popup.CompletionList.CompletionData.Any( entry => entry.Text == "class" ), "Attribute names are not offered inside a tag" );
        KeyStroke( studio, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Check( studio.ActiveSourceCompletion is null && Typed( "cla" ) is null, "Escape did not dismiss completion until the next trigger" );
        Check( Typed( "ss='" ) is not null, "An opening quote did not offer attribute values" );

        // Prose, comments and a caret that moved away stay silent, and the status line is left alone.
        Restart( baseline, baseline.IndexOf( "judgement", StringComparison.Ordinal ) );
        Check( Typed( "a b/ \"" ) is null && studio.GlobalStatus.Text != UiText.NoLocalXHTMLCompletionsInThisSourceContext && studio.GlobalStatus.Text != UiText.CollectingLocalXHTMLSuggestions,
            "Typing prose offered completion or reported on it: " + studio.GlobalStatus.Text );
        Restart( baseline.Insert( bodyEnd, "<!-- note" ), bodyEnd + 9 );
        Check( Typed( " <" ) is null, "Typing inside a comment offered completion" );
        Restart( baseline, bodyEnd );
        studio.KeyTextInput( "<" );
        editor.CaretOffset = 0;
        WaitForUi( () => studio.TypingCompletionTask.IsCompleted );
        Check( studio.ActiveSourceCompletion is null, "Completion opened after the caret left the typed character" );

        // Manual-only is a kept preference: typing offers nothing, the shortcut command still does.
        Restart( baseline, bodyEnd );
        Execute( studio, "source-auto-complete" );
        Check( studio.State.ManualCompletionOnly && studio.GlobalStatus.Text == UiText.CompletionOnRequestOnly && Typed( "<" ) is null, "Manual-only completion still opens while typing" );
        Execute( studio, "source-complete" );
        Check( studio.ActiveSourceCompletion is not null, "The completion command does not work in manual-only mode" );
        studio.ActiveSourceCompletion?.Close();
        Execute( studio, "source-auto-complete" );
        Check( !studio.State.ManualCompletionOnly && studio.GlobalStatus.Text == UiText.CompletionOfferedWhileTyping && book.GetDocumentSource( "book.xhtml" ) == baseline, "The preference did not switch back, or the committed book changed" );
        studio.CloseTestSession();
    } );
}
