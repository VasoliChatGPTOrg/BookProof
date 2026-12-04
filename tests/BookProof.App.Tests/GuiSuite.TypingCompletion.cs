using Avalonia.Input;

namespace Vipl.BookProof.App.Tests;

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

    // Issue #407 (completion while typing): completion appears for a tag or attribute, stays silent in prose and comments,
    // inserts only a chosen suggestion, and the manual-only preference turns it off without changing the shortcut.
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
        var popup = Typed( "<" ) ?? throw new CheckFailedException( "Typing < offered nothing: " + studio.GlobalStatus.Text );
        Check( popup.CompletionList.CompletionData.Any( entry => entry.Text == "strong" ) && editor.Text == baseline.Insert( bodyEnd, "<" ), "The popup does not offer element names, or typing inserted more than the character" );
        Check( ReferenceEquals( Typed( "st" ), popup ) && editor.Text == baseline.Insert( bodyEnd, "<st" ), "Typing a prefix replaced or closed the popup" );
        SaveCapture( studio, "typing-completion.png" );
        var strong = popup.CompletionList.CompletionData.Single( entry => entry.Text == "strong" );
        popup.CompletionList.SelectedItem = strong;
        popup.CompletionList.RequestInsertion( EventArgs.Empty );
        Dispatcher.UIThread.RunJobs();
        Check( editor.Text == baseline.Insert( bodyEnd, "<strong" ) && editor.CaretOffset == bodyEnd + 7 && studio.ActiveSourceCompletion is null, "The chosen element did not replace exactly the typed prefix" );

        // A space inside the tag offers attribute names, and an opening quote offers the attribute's values.
        popup = Typed( " " ) ?? throw new CheckFailedException( "A space inside a tag offered no attribute names" );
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

    /// <summary>Opens <paramref name="path"/> of the Revision in its source editor, focused and with completion available.</summary>
    private ( StudioWindow Studio, AvaloniaEdit.TextEditor Editor ) OpenCompletableResource( Book book, string path )
    {
        var studio = OpenBooks( NavigationBook(), book, "edit" );
        studio.ActivateBookSource( BookSide.Revision, path );
        Pump( studio.RefreshLiveAsync() );
        var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
        editor.TextArea.Focus();
        Check( studio.CommandUnavailable( "source-complete" ) is null, $"Completion is unavailable in writable {path}: " + studio.CommandUnavailable( "source-complete" ) );
        return ( studio, editor );
    }

    /// <summary>Asks for completion at the caret and inserts the suggestion named <paramref name="text"/>.</summary>
    private static void CompleteWith( StudioWindow studio, string text )
    {
        Execute( studio, "source-complete" );
        var popup = studio.ActiveSourceCompletion ?? throw new CheckFailedException( "No completion: " + studio.GlobalStatus.Text );
        popup.CompletionList.SelectedItem = popup.CompletionList.CompletionData.Single( entry => entry.Text == text );
        popup.CompletionList.RequestInsertion( EventArgs.Empty );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Types <paramref name="text"/> at the caret and returns the completion that typing offered once it settled.</summary>
    private static AvaloniaEdit.CodeCompletion.CompletionWindow TypedCompletion( StudioWindow studio, AvaloniaEdit.TextEditor editor, string text )
    {
        editor.TextArea.Focus();
        studio.KeyTextInput( text );
        Dispatcher.UIThread.RunJobs();
        WaitForUi( () => studio.TypingCompletionTask.IsCompleted );
        Dispatcher.UIThread.RunJobs();
        return studio.ActiveSourceCompletion ?? throw new CheckFailedException( $"Typing '{text}' offered nothing: " + studio.GlobalStatus.Text );
    }

    private void PackageCompletion() => Test( "A writable package document completes its elements, attributes and manifest references through the same popup, with one Undo step and the committed package unchanged",
        () =>
    {
        const string packagePath = "book.opf";
        var book = NavigationBook();
        var committed = book.GetResourceSource( packagePath );
        var ( studio, editor ) = OpenCompletableResource( book, packagePath );
        var spine = committed.IndexOf( "<itemref", StringComparison.Ordinal );
        Check( spine > 0, "The fixture package has no spine item" );

        // An element allowed in the spine replaces the typed word; Undo takes it back in one step.
        editor.Text = committed.Insert( spine, "<ite" );
        editor.CaretOffset = spine + "<ite".Length;
        CompleteWith( studio, "itemref" );
        Check( editor.Text == committed.Insert( spine, "<itemref" ) && editor.CaretOffset == spine + "<itemref".Length, "The element did not replace exactly the typed word" );
        KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
        Check( editor.Text == committed.Insert( spine, "<ite" ), "Undo did not restore the package in one step" );

        // Typing the opening quote of idref offers the manifest IDs of the draft.
        editor.Text = committed.Insert( spine, "<itemref idref=/>" );
        editor.CaretOffset = spine + "<itemref idref=".Length;
        var popup = TypedCompletion( studio, editor, "\"" );
        var manifestIds = System.Xml.Linq.XDocument.Parse( committed ).Descendants().Where( element => element.Name.LocalName == "item" ).Select( element => element.Attribute( "id" )!.Value ).Order( StringComparer.Ordinal );
        Check( popup.CompletionList.CompletionData.Select( entry => entry.Text ).SequenceEqual( manifestIds ), "The manifest IDs are not offered for idref" );
        popup.Close();
        Check( book.GetResourceSource( packagePath ) == committed, "Completion changed the committed package" );
        studio.CloseTestSession();
    } );

    private void StylesheetCompletion() => Test( "A writable stylesheet completes properties and values by command and while typing through the same popup, with one Undo step and the committed stylesheet unchanged",
        () =>
    {
        var book = StylesheetNavigationBook();
        var committed = book.GetResourceSource( DraftStylesheet );
        var ( studio, editor ) = OpenCompletableResource( book, DraftStylesheet );

        // The command completes a property name over its exact word.
        editor.Text = "p { text-al }";
        editor.CaretOffset = "p { text-al".Length;
        CompleteWith( studio, "text-align" );
        Check( editor.Text == "p { text-align }" && editor.CaretOffset == "p { text-align".Length, "The property did not replace exactly the typed word: " + editor.Text );
        KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
        Check( editor.Text == "p { text-al }", "Undo did not restore the stylesheet in one step: " + editor.Text );

        // Typing the value's leading space offers the property's keywords.
        editor.Text = "p { text-align: }";
        editor.CaretOffset = "p { text-align:".Length;
        var popup = TypedCompletion( studio, editor, " " );
        Check( popup.CompletionList.CompletionData.Select( entry => entry.Text ).Contains( "justify" ) && editor.Text == "p { text-align:  }", "The value keywords are not offered, or typing inserted more than the space" );
        SaveCapture( studio, "stylesheet-completion.png" );
        popup.Close();

        // The read-only Original stylesheet offers nothing, and the committed Revision stylesheet is untouched.
        Check( book.GetResourceSource( DraftStylesheet ) == committed, "Completion changed the committed stylesheet" );
        studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
        Check( studio.CommandUnavailable( "source-complete" ) is not null, "Completion is offered on the read-only Original" );
        studio.CloseTestSession();
    } );
}
