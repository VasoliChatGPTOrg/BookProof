using System.Xml.Linq;
using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void FootnoteEditing()
    {
        foreach ( var mode in new[] { "view-code", "view-design" } )
        {
            Test( $"{mode} creates and edits reciprocal semantic footnotes through the normal shell and preserves Original and shared history",
                () => CheckFootnoteWorkflow( mode ) );
        }

        // Introduced by caf1dd50 "Implement reciprocal footnote editing across XHTML resources" (no issue cited): footnote
        // commands protect the Original, invalid drafts and restrictive profiles and discard a stale dialog after another
        // draft changes.
        // Issue #501 (TD-54): the refusing Code editor is not read, so it is a discard.
        Test( "Footnote commands protect Original invalid drafts and restrictive profiles and discard a stale dialog after another draft changes",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var original = LinkBook();
            var baseline = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            studio.DialogAnswers.Footnote = ( _, _ ) => throw new CheckFailedException( "A protected source opened the footnote editor" );
            var ( _, buffer, before, profile ) = RefuseOriginalAndInvalidDraft( studio, new( "insert-footnote", NoElementsAllowed ) );
            studio.DialogAnswers.Footnote = ( _, canSet ) =>
            {
                Check( !canSet );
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
            Check( buffer.Draft == before && other.Draft == newer && studio.GlobalStatus.Text == RichContentText.FootnoteEditContextChanged );
            Check( Preserved( original, baseline ) );
        } );

        Test( "The native footnote dialog exposes accessible fields and themed geometry and returns the complete edit",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var dialog = TrackView( new FootnoteDialog( new( false, "book.xhtml", "book.xhtml", "1", "", "↩", 0 ), true ) );
            var editing = dialog.ShowDialog<FootnoteEdit?>( studio );
            Dispatcher.UIThread.RunJobs();
            var label = dialog.FindControl<TextBox>( "FootnoteLabel" )!;
            var text = dialog.FindControl<TextBox>( "FootnoteText" )!;
            var backlink = dialog.FindControl<TextBox>( "FootnoteBacklink" )!;
            Check( AutomationProperties.GetName( label ) == RichContentText.FootnoteReferenceLabel );
            Check( AutomationProperties.GetName( text ) == RichContentText.FootnoteBodyText && AutomationProperties.GetName( backlink ) == RichContentText.FootnoteBacklinkLabel );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.FootnoteDialog.Width" )! );
            Check( text.Height == ( double ) dialog.FindResource( "Studio.Layout.FootnoteDialog.TextHeight" )! && text.AcceptsReturn );
            label.Text = "[1]";
            text.Text = "Č & 😀";
            backlink.Text = "return";
            var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, RichContentText.ApplyFootnote ) );
            apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( editing );
            Check( editing.GetAwaiter().GetResult() is { Label: "[1]", Text: "Č & 😀", Backlink: "return" } );
        } );
    }

    private void CheckFootnoteWorkflow( string mode )
    {
        var ( studio, original, baseline ) = OpenLinkBooks();
        PlaceLinkBookCaret( studio, mode, 2 );
        studio.DialogAnswers.Footnote = ( target, canSet ) =>
        {
            Check( !target.Existing && canSet );
            return Task.FromResult<FootnoteEdit?>( new( "[1]", "First note" ) );
        };
        var ( buffer, created, xml ) = ExecuteOnLinkBook( studio, "insert-footnote" );
        Check( xml.Descendants().Any( element => element.Attribute( "role" )?.Value == "doc-footnote" ), studio.GlobalStatus.Text ?? "Footnote was not inserted" );
        Check( buffer is { Modified: false, Error: null } );
        studio.DialogAnswers.Footnote = ( target, _ ) =>
        {
            Check( target is { Existing: true, Label: "[1]", Text: "First note", References: 1 } );
            return Task.FromResult<FootnoteEdit?>( new( "[2]", "Updated note", "return" ) );
        };
        Execute( studio, "insert-footnote" );
        ( var updated, xml ) = ParsedDraft( buffer );
        Check( xml.Descendants().Single( element => element.Attribute( "role" )?.Value == "doc-noteref" ).Value == "[2]" );
        Check( xml.Descendants().Single( element => element.Attribute( "role" )?.Value == "doc-footnote" ).Value == "Updated notereturn" );
        Check( KeepsEmphasisAndOldLink( xml ) );
        UndoThenRedoInSplit( studio, buffer, created, updated );
        Check( Preserved( original, baseline ) );
        Check( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == updated );
        studio.CloseTestSession();
    }
}
