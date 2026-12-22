using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using AvaloniaEdit.Editing;
using Vipl.BookProof.Ribbon.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    /// <summary>The link book compared with a second copy of itself in Edit; the original and its bytes are returned.</summary>
    private ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> Baseline ) OpenLinkBooks()
    {
        var ( studio, original, baseline ) = OpenLinkOriginal( "edit" );
        Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
        return ( studio, original, baseline );
    }

    private static void PlaceLinkBookCaret( StudioWindow studio, string mode, int offset )
    {
        Execute( studio, mode );
        if ( mode == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            PlaceCaretInText( code, "Alpha", offset );
        }
        else
        {
            var paragraph = RevisionDesignParagraph( studio, "a" );
            paragraph.OpenEditor( offset, offset );
        }
    }

    // Introduced by caf1dd50 "Implement reciprocal footnote editing across XHTML resources" (no issue cited): footnote
    // commands protect the Original, invalid drafts and restrictive profiles and discard a stale dialog after another
    // draft changes.
    // Issue #501 (TD-54): the refusing Code editor is not read, so it is a discard.
    [ AvaloniaFact( DisplayName = "Footnote commands protect Original invalid drafts and restrictive profiles and discard a stale dialog after another draft changes" ) ]
    public void FootnoteCommandsProtectOriginalInvalidDrafts()
    {
        var ( studio, original, baseline ) = OpenLinkOriginal( "edit" );
        studio.DialogAnswers.Footnote = ( _, _ ) => throw new CheckFailedException( "A protected source opened the footnote editor" );
        var ( _, buffer, before, profile ) = RefuseOriginalAndInvalidDraft( studio, new( "insert-footnote", NoElementsAllowed ) );
        studio.DialogAnswers.Footnote = ( _, canSet ) =>
        {
            Assert.False( canSet );
            return Task.FromResult<FootnoteEdit?>( new( "1", "Note" ) );
        };
        RestrictedCommandKeepsDraft( studio, "insert-footnote", buffer, before, profile );
        var held = new HeldAnswer<FootnoteEdit>();
        studio.DialogAnswers.Footnote = ( _, _ ) => held.Ask();
        var editing = held.Show( studio, "insert-footnote" );
        var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var newer = other.Draft + "<!-- newer unrelated draft -->";
        studio.Session.UpdateDraft( other, newer );
        held.Close( new( "1", "Note" ) );
        Pump( editing );
        // #678. The stale-context refusal now belongs to the shared note workflow.
        Assert.True( buffer.Draft == before && other.Draft == newer && studio.GlobalStatus.Text == RichContentText.FootnoteEditContextChanged );
        Assert.True( Preserved( original, baseline ) );
    }

    [ AvaloniaFact( DisplayName = "The native footnote dialog exposes accessible fields and themed geometry and returns the complete edit" ) ]
    public void NativeFootnoteDialogExposesAccessibleFields()
    {
        var studio = OpenStudio( "edit" );
        var dialog = TrackView( new FootnoteDialog( new( false, "book.xhtml", "book.xhtml", "1", "", "↩", 0 ), true ) );
        var editing = dialog.ShowDialog<FootnoteEdit?>( studio );
        Dispatcher.UIThread.RunJobs();
        var label = dialog.FindControl<TextBox>( "FootnoteLabel" )!;
        var text = dialog.FindControl<TextBox>( "FootnoteText" )!;
        var backlink = dialog.FindControl<TextBox>( "FootnoteBacklink" )!;
        Assert.True( AutomationProperties.GetName( label ) == RichContentText.FootnoteReferenceLabel );
        Assert.True( AutomationProperties.GetName( text ) == RichContentText.FootnoteBodyText && AutomationProperties.GetName( backlink ) == RichContentText.FootnoteBacklinkLabel );
        Assert.True( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.FootnoteDialog.Width" )! );
        Assert.True( text.Height == ( double ) dialog.FindResource( "Studio.Layout.FootnoteDialog.TextHeight" )! && text.AcceptsReturn );
        label.Text = "[1]";
        text.Text = "Č & 😀";
        backlink.Text = "return";
        var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, RichContentText.ApplyFootnote ) );
        apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( editing );
        Assert.True( editing.GetAwaiter().GetResult() is { Label: "[1]", Text: "Č & 😀", Backlink: "return" } );
    }

    [ AvaloniaTheory( DisplayName = "Reciprocal semantic footnotes are created and edited through the normal shell and Original and shared history are preserved" ) ]
    [ InlineData( "view-code" ), InlineData( "view-design" ) ]
    public void CheckFootnoteWorkflow( string mode )
    {
        var ( studio, original, baseline ) = OpenLinkBooks();
        PlaceLinkBookCaret( studio, mode, 2 );
        studio.DialogAnswers.Footnote = ( target, canSet ) =>
        {
            Assert.True( !target.Existing && canSet );
            return Task.FromResult<FootnoteEdit?>( new( "[1]", "First note" ) );
        };
        var ( buffer, created, xml ) = ExecuteOnLinkBook( studio, "insert-footnote" );
        Assert.True( xml.Descendants().Any( element => element.Attribute( "role" )?.Value == "doc-footnote" ), studio.GlobalStatus.Text ?? "Footnote was not inserted" );
        Assert.True( buffer is { Modified: false, Error: null } );
        studio.DialogAnswers.Footnote = ( target, _ ) =>
        {
            Assert.True( target is { Existing: true, Label: "[1]", Text: "First note", References: 1 } );
            return Task.FromResult<FootnoteEdit?>( new( "[2]", "Updated note", "return" ) );
        };
        Execute( studio, "insert-footnote" );
        ( var updated, xml ) = ParsedDraft( buffer );
        Assert.Equal( "[2]", xml.Descendants().Single( element => element.Attribute( "role" )?.Value == "doc-noteref" ).Value );
        Assert.Equal( "Updated notereturn", xml.Descendants().Single( element => element.Attribute( "role" )?.Value == "doc-footnote" ).Value );
        Assert.True( KeepsEmphasisAndOldLink( xml ) );
        UndoThenRedoInSplit( studio, buffer, created, updated );
        Assert.True( Preserved( original, baseline ) );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == updated );
    }
}
