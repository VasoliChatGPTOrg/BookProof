using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AvaloniaEdit.CodeCompletion;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.BlockEditing.Localization;
using Vipl.BookProof.Formatting.Localization;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    private protected static void SelectCharacterText( StudioWindow studio, string view, string id, string word, int anchor, int active )
    {
        if ( view == "view-code" )
        {
            var code = studio.Views[ studio.State.ActiveSide ].Editors[ "book.xhtml" ];
            var offset = code.Text.IndexOf( word, StringComparison.Ordinal );
            new SourceSelection( offset + anchor, offset + active ).Restore( code, true );
            return;
        }
        var paragraph = ( EditableDesignParagraph ) studio.Views[ studio.State.ActiveSide ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation location && location.ElementId == id ).Value;
        paragraph.OpenEditor( anchor, active );
    }

    private protected const string DraftStylesheet = "style.css";

    private protected static T Completed<T>( Task<T> task )
    {
        Pump( task );
        return task.Result;
    }

    /// <summary>The navigation book with an editable stylesheet in its manifest.</summary>
    private protected Book StylesheetNavigationBook()
    {
        var book = NavigationBook();
        AddManifestResource( book, "style", DraftStylesheet, "text/css", "p { margin: 0 }" );
        return Completed( Book.LoadBytesAsync( book.Name, Completed( book.ExportBytesAsync() ) ) );
    }

    private protected const string TypographySource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Marks</title></head><body><p>Say <em>hello</em> now</p></body></html>";

    /// <summary>The typography fixture in Code view with the caret before "hello".</summary>
    private protected ( StudioWindow Studio, TextEditor Code, string Source, int Start ) OpenHelloInCode()
    {
        var studio = OpenRevisionSource( TypographySource );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "hello", 0 );
        return ( studio, code, code.Text, code.CaretOffset );
    }

    /// <summary>Opens a text choice command and returns its choices with the pending operation.</summary>
    private protected static ( Window Dialog, ComboBox Choices, Task Operation ) OpenTextChoices( StudioWindow studio, string command )
    {
        var ( dialog, operation ) = OpenViewDialog<TextChoiceDialog>( studio, command );
        return ( dialog, dialog.GetVisualDescendants().OfType<ComboBox>().Single(), operation );
    }

    private protected static void InsertTextChoice( StudioWindow studio, string command, int index )
    {
        var ( dialog, choices, operation ) = OpenTextChoices( studio, command );
        choices.SelectedIndex = index;
        InvokeTextDialogButton( dialog, ControlsText.Insert, operation );
    }

    /// <summary>Whether the only paragraph reads <paramref name="text"/> and its one child element holds <paramref name="inner"/>.</summary>
    private protected static bool ReplacedInsideElement( string xhtml, string text, string inner )
    {
        var paragraph = XDocument.Parse( xhtml ).Descendants().Single( element => element.Name.LocalName == "p" );
        return paragraph.Value == text && paragraph.Elements().Single().Value == inner;
    }

    private protected static void UndoRestores( StudioWindow studio, Func<bool> restored, string message )
    {
        Execute( studio, "undo" );
        Assert.True( restored(), message );
    }

    private protected const string GuiImagePng = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAADCAIAAAA2iEnWAAAAEElEQVR4nGMwDi0HIgYUCgA9PgX7e7qCYAAAAABJRU5ErkJggg==";

    private protected static EditableDesignParagraph InlineParagraph( StudioWindow studio ) => studio.Views[ BookSide.Revision ].DesignBlocks
        .Select( entry => entry.Value ).OfType<EditableDesignParagraph>().Single();

    private protected Book LinkBook()
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Links</title></head><body><p id='a'>Alpha <strong id='mark'>bold</strong></p><p id='target'>Target <a id='old' href='#a'>existing</a></p></body></html>" ) );
        return book;
    }

    private protected static XElement GuiListElement( XContainer xml, string id ) => xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == id );

    /// <summary>A revision with one source document open in the code editor, the caret inside the marker and the source as opened.</summary>
    private protected ( StudioWindow Studio, TextEditor Code, string Original ) OpenSourceAt( string source, string marker, int into )
    {
        var studio = OpenRevisionSource( source );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, into );
        return ( studio, code, code.Text );
    }

    /// <summary>The source opened in the code editor with <paramref name="length"/> characters selected from the start of <paramref name="text"/>.</summary>
    private protected ( StudioWindow Studio, TextEditor Code, string Original ) OpenSourceSelection( string source, string text, int length )
    {
        var opened = OpenSourceAt( source, text, 0 );
        opened.Code.Select( opened.Code.Text.IndexOf( text, StringComparison.Ordinal ), length );
        Dispatcher.UIThread.RunJobs();
        return opened;
    }

    /// <summary>Both sides hold the navigation book and the Revision's first document is open in Code.</summary>
    private protected ( StudioWindow Studio, Book Revision, TextEditor Editor ) OpenNavigationCode()
    {
        var ( studio, book ) = OpenEditedNavigationBooks();
        Execute( studio, "view-code" );
        return ( studio, book, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] );
    }

    /// <summary>The Edit workspace with the navigation book on both sides; the Revision is returned for inspection.</summary>
    private protected ( StudioWindow Studio, Book Revision ) OpenEditedNavigationBooks()
    {
        var revision = NavigationBook();
        return ( OpenBooks( NavigationBook(), revision, "edit" ), revision );
    }
}
