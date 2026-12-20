using System.Xml.Linq;
using Avalonia.Automation;
using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    private void PasteEditing()
    {
        foreach ( var mode in Enum.GetValues<PasteMode>() )
        {
            foreach ( var view in new[] { "view-code", "view-design" } )
            {
                Test( $"{view} pastes {mode} into the shared Revision draft while retaining inline IDs Original bytes and Undo",
                    () => CheckPasteWorkflow( view, mode ) );
            }
        }
        Test( "Paste protects Original and invalid drafts and discards a dialog result after the source changes",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var clipboard = ( ScriptedClipboard ) studio.ClipboardService;
            clipboard.Content = new( "NEW", "<em>NEW</em>" );
            Pump( studio.LoadBookAsync( BookSide.Original, LinkBook() ) );
            Execute( studio, "paste" );
            Check( clipboard.Reads == 0 );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            code.Text = "<html";
            Execute( studio, "paste" );
            Check( clipboard.Reads == 0 && buffer.Draft == "<html" );
            Execute( studio, "undo" );
            code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2, 0 );
            code.TextArea.Focus();
            var entered = new TaskCompletionSource();
            var answer = new TaskCompletionSource<PasteMode?>();
            studio.DialogAnswers.Paste = _ =>
            {
                entered.SetResult();
                return answer.Task;
            };
            var pasting = studio.ExecuteAsync( "paste" );
            Pump( entered.Task );
            code.Text += "<!-- newer source -->";
            var newer = buffer.Draft;
            answer.SetResult( PasteMode.SupportedFormatting );
            Pump( pasting );
            Check( buffer.Draft == newer && studio.GlobalStatus.Text == UiText.PasteContextChanged );
        } );
        // Introduced by fd52392b "Add sanitized paste choices with shared source ranges and clipboard injection" (no issue
        // cited): a superseded asynchronous clipboard read opens no paste dialog and cannot overwrite newer source.
        Test( "A superseded asynchronous clipboard read cannot open a paste dialog or overwrite newer source",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2, 0 );
            code.TextArea.Focus();
            var entered = new TaskCompletionSource();
            var content = new TaskCompletionSource<ClipboardContent>();
            ( ( ScriptedClipboard ) studio.ClipboardService ).Read = () =>
            {
                entered.SetResult();
                return content.Task;
            };
            studio.DialogAnswers.Paste = _ => throw new CheckFailedException( "A stale clipboard read opened a dialog" );
            var pasting = studio.ExecuteAsync( "paste" );
            Pump( entered.Task );
            code.Text += "<!-- newer source -->";
            var newer = code.Text;
            content.SetResult( new( "OLD", "<em>OLD</em>" ) );
            Pump( pasting );
            Check( code.Text == newer );
        } );
        Test( "The native Design Paste event routes through the injected clipboard and sanitized paste options exactly once",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            Execute( studio, "view-design" );
            var paragraph = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: "a" } ).Value;
            paragraph.OpenEditor( 2, 2 );
            var clipboard = ( ScriptedClipboard ) studio.ClipboardService;
            clipboard.Content = new( "NEW", "<script>run()</script><em>NEW</em>" );
            studio.DialogAnswers.Paste = _ => Task.FromResult<PasteMode?>( PasteMode.MatchTargetStyle );
            paragraph.Editor.Paste();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            WaitForUi( () => buffer.Draft.Contains( "NEW", StringComparison.Ordinal ) );
            Check( clipboard.Reads == 1 && !buffer.Draft.Contains( "run()", StringComparison.Ordinal ) );
            Check( XDocument.Parse( buffer.Draft ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "a" ).Value == "AlNEWpha bold" );
        } );
        Test( "Pasting identical text keeps the native editing caret and focus without adding draft history",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            Execute( studio, "view-design" );
            var paragraph = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: "a" } ).Value;
            paragraph.OpenEditor( 0, 5 );
            ( ( ScriptedClipboard ) studio.ClipboardService ).Content = new( "Alpha", null );
            studio.DialogAnswers.Paste = _ => Task.FromResult<PasteMode?>( PasteMode.MatchTargetStyle );
            Execute( studio, "paste" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            Check( buffer is { Modified: false, CanUndo: false } );
            Check( paragraph.Editor is { IsKeyboardFocusWithin: true, CaretIndex: 5 } && paragraph.Editor.SelectionStart == paragraph.Editor.SelectionEnd );
        } );
        Test( "The native paste dialog exposes all three accessible choices and an inert text preview with themed dimensions",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var dialog = Track( new DialogViewWindow( new PasteDialog( new( "<literal> č😀", "<em>preview</em>", true ) ) ) );
            var editing = dialog.ShowDialog<PasteMode?>( studio );
            Dispatcher.UIThread.RunJobs();
            var modes = dialog.FindControl<ComboBox>( "PasteMode" )!;
            var preview = dialog.FindControl<TextBox>( "PastePreview" )!;
            Check( modes.Items.Count == 3 && AutomationProperties.GetName( modes ) == SourceEditingText.PasteMode );
            Check( preview is { IsReadOnly: true, Text: "<literal> č😀" } && AutomationProperties.GetName( preview ) == SourceEditingText.PastePreview );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.PasteDialog.Width" )! );
            Check( preview.Height == ( double ) dialog.FindResource( "Studio.Layout.PasteDialog.PreviewHeight" )! );
            modes.SelectedIndex = 1;
            dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, SourceEditingText.Paste ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( editing );
            Check( editing.GetAwaiter().GetResult() == PasteMode.SupportedFormatting );
        } );
    }

    private void CheckPasteWorkflow( string view, PasteMode mode )
    {
        var studio = OpenStudio( "edit" );
        var original = LinkBook();
        var baseline = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
        Execute( studio, view );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var before = buffer.Draft;
        if ( view == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.Select( code.Text.IndexOf( "bold", StringComparison.Ordinal ) + 2, 0 );
            code.TextArea.Focus();
        }
        else
        {
            var paragraph = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: "a" } ).Value;
            paragraph.OpenEditor( 8, 8 );
        }
        var clipboard = ( ScriptedClipboard ) studio.ClipboardService;
        clipboard.Content = new( "NEW", "<em id='clipboard-id' onclick='run()'>NEW</em>" );
        studio.DialogAnswers.Paste = preview =>
        {
            Check( preview is { Text: "NEW", HasFormatting: true } );
            return Task.FromResult<PasteMode?>( mode );
        };
        Execute( studio, "paste" );
        var updated = buffer.Draft;
        var xml = XDocument.Parse( updated );
        Check( buffer is { Modified: true, Error: null } && GuiListElement( xml, "a" ).Value == "Alpha boNEWld", studio.GlobalStatus.Text ?? "Paste did not update the draft" );
        Check( xml.Descendants().Count( element => ( string? ) element.Attribute( "id" ) == "mark" ) == 1 );
        Check( !updated.Contains( "clipboard-id", StringComparison.Ordinal ) && !updated.Contains( "onclick", StringComparison.Ordinal ) );
        Check( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == before && clipboard.Reads == 1 );
        switch ( mode )
        {
            case PasteMode.MatchTargetStyle:
                Check( GuiListElement( xml, "mark" ).Value == "boNEWld" );
                break;
            case PasteMode.SupportedFormatting:
                Check( xml.Descendants().Single( element => element.Name.LocalName == "em" ).Value == "NEW" );
                break;
            case PasteMode.PlainText:
            default:
                break;
        }
        Execute( studio, "undo" );
        Check( buffer.Draft == before );
        Execute( studio, "redo", "apply-drafts", "view-split" );
        Check( buffer.Draft == updated && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == updated );
        Check( Preserved( original, baseline ) );
        studio.CloseTestSession();
    }
}
