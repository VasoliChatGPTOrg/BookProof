using System.Xml.Linq;
using Avalonia.Automation;
using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    // Shared by the Design paste checks: the link book in Design with the editor of its first paragraph open on a selection. One
    // owner for the opening, required by the duplicate-code gate (CodeMetrics clones); owner request 2026-12-06 to refactor instead
    // of extending the test clone list.
    private ( StudioWindow Studio, EditableDesignParagraph Paragraph ) OpenLinkBookDesignEditor( int selectionStart, int selectionEnd )
    {
        var studio = OpenRevision( LinkBook() );
        Execute( studio, "view-design" );
        var paragraph = RevisionDesignParagraph( studio, "a" );
        paragraph.OpenEditor( selectionStart, selectionEnd );
        return ( studio, paragraph );
    }

    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    [ AvaloniaFact( DisplayName = "Paste protects Original and invalid drafts and discards a dialog result after the source changes" ) ]
    public void PasteProtectsOriginalAndInvalidDrafts()
    {
        var studio = OpenStudio( "edit" );
        var clipboard = ( ScriptedClipboard ) studio.ClipboardService;
        clipboard.Content = new( "NEW", "<em>NEW</em>" );
        Pump( studio.LoadBookAsync( BookSide.Original, LinkBook() ) );
        Execute( studio, "paste" );
        Assert.Equal( 0, clipboard.Reads );
        var ( code, buffer ) = ShowRevisionCode( studio, LinkBook() );
        code.Text = "<html";
        Execute( studio, "paste" );
        Assert.True( clipboard.Reads == 0 && buffer.Draft == "<html" );
        Execute( studio, "undo" );
        PlaceCaretInText( code, "Alpha", 2 );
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
        Assert.True( buffer.Draft == newer && studio.GlobalStatus.Text == SourceEditingText.PasteContextChanged );
    }

    // Introduced by fd52392b "Add sanitized paste choices with shared source ranges and clipboard injection" (no issue
    // cited): a superseded asynchronous clipboard read opens no paste dialog and cannot overwrite newer source.
    [ AvaloniaFact( DisplayName = "A superseded asynchronous clipboard read cannot open a paste dialog or overwrite newer source" ) ]
    public void SupersededClipboardReadOpensNoDialog()
    {
        var ( studio, code ) = OpenLinkBookCode();
        PlaceCaretInText( code, "Alpha", 2 );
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
        Assert.True( code.Text == newer );
    }

    [ AvaloniaFact( DisplayName = "The native Design Paste event routes through the injected clipboard and sanitized paste options exactly once" ) ]
    public void NativeDesignPasteEventRoutesThroughInjectedClipboard()
    {
        var ( studio, paragraph ) = OpenLinkBookDesignEditor( 2, 2 );
        var clipboard = ( ScriptedClipboard ) studio.ClipboardService;
        clipboard.Content = new( "NEW", "<script>run()</script><em>NEW</em>" );
        studio.DialogAnswers.Paste = _ => Task.FromResult<PasteMode?>( PasteMode.MatchTargetStyle );
        paragraph.Editor.Paste();
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        WaitForUi( () => buffer.Draft.Contains( "NEW", StringComparison.Ordinal ) );
        Assert.True( clipboard.Reads == 1 && !buffer.Draft.Contains( "run()", StringComparison.Ordinal ) );
        Assert.Equal( "AlNEWpha bold", XDocument.Parse( buffer.Draft ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "a" ).Value );
    }

    [ AvaloniaFact( DisplayName = "Pasting identical text keeps the native editing caret and focus without adding draft history" ) ]
    public void PastingIdenticalTextKeepsNativeEditingCaret()
    {
        var ( studio, paragraph ) = OpenLinkBookDesignEditor( 0, 5 );
        ( ( ScriptedClipboard ) studio.ClipboardService ).Content = new( "Alpha", null );
        studio.DialogAnswers.Paste = _ => Task.FromResult<PasteMode?>( PasteMode.MatchTargetStyle );
        Execute( studio, "paste" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Assert.True( buffer is { Modified: false, CanUndo: false } );
        Assert.True( paragraph.Editor is { IsKeyboardFocusWithin: true, CaretIndex: 5 } && paragraph.Editor.SelectionStart == paragraph.Editor.SelectionEnd );
    }

    [ AvaloniaFact( DisplayName = "The native paste dialog exposes all three accessible choices and an inert text preview with themed dimensions" ) ]
    public void NativePasteDialogExposesAllThreeAccessibleChoices()
    {
        var studio = OpenStudio( "edit" );
        var dialog = Track( new DialogViewWindow( new PasteDialog( new( "<literal> č😀", "<em>preview</em>", true ) ) ) );
        var editing = dialog.ShowDialog<PasteMode?>( studio );
        Dispatcher.UIThread.RunJobs();
        var modes = dialog.FindControl<ComboBox>( "PasteMode" )!;
        var preview = dialog.FindControl<TextBox>( "PastePreview" )!;
        Assert.True( modes.Items.Count == 3 && AutomationProperties.GetName( modes ) == SourceEditingText.PasteMode );
        Assert.True( preview is { IsReadOnly: true, Text: "<literal> č😀" } && AutomationProperties.GetName( preview ) == SourceEditingText.PastePreview );
        Assert.True( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.PasteDialog.Width" )! );
        Assert.True( preview.Height == ( double ) dialog.FindResource( "Studio.Layout.PasteDialog.PreviewHeight" )! );
        modes.SelectedIndex = 1;
        dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, SourceEditingText.Paste ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( editing );
        Assert.Equal( PasteMode.SupportedFormatting, editing.GetAwaiter().GetResult() );
    }

    public static MatrixTheoryData<string, PasteMode> PasteWorkflows { get; } = new( [ "view-code", "view-design" ], Enum.GetValues<PasteMode>() );

    [ AvaloniaTheory( DisplayName = "Pasting into the shared Revision draft retains inline IDs Original bytes and Undo" ) ]
    [ MemberData( nameof( PasteWorkflows ) ) ]
    public void CheckPasteWorkflow( string view, PasteMode mode )
    {
        var ( studio, original, baseline ) = OpenLinkBooks();
        Execute( studio, view );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var before = buffer.Draft;
        if ( view == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            PlaceCaretInText( code, "bold", 2 );
        }
        else
        {
            var paragraph = RevisionDesignParagraph( studio, "a" );
            paragraph.OpenEditor( 8, 8 );
        }
        var clipboard = ( ScriptedClipboard ) studio.ClipboardService;
        clipboard.Content = new( "NEW", "<em id='clipboard-id' onclick='run()'>NEW</em>" );
        var pasting = new AskedDialog<SanitizedClipboard>();
        studio.DialogAnswers.Paste = preview => pasting.Answer<PasteMode?>( preview, mode );
        Execute( studio, "paste" );
        Assert.True( pasting.Request is { Text: "NEW", HasFormatting: true } );
        var updated = buffer.Draft;
        var xml = XDocument.Parse( updated );
        Assert.True( buffer is { Modified: true, Error: null } && GuiListElement( xml, "a" ).Value == "Alpha boNEWld", studio.GlobalStatus.Text ?? "Paste did not update the draft" );
        Assert.Single( xml.Descendants(), element => ( string? ) element.Attribute( "id" ) == "mark" );
        Assert.True( !updated.Contains( "clipboard-id", StringComparison.Ordinal ) && !updated.Contains( "onclick", StringComparison.Ordinal ) );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == before && clipboard.Reads == 1 );
        switch ( mode )
        {
            case PasteMode.MatchTargetStyle:
                Assert.Equal( "boNEWld", GuiListElement( xml, "mark" ).Value );
                break;
            case PasteMode.SupportedFormatting:
                Assert.Equal( "NEW", xml.Descendants().Single( element => element.Name.LocalName == "em" ).Value );
                break;
            case PasteMode.PlainText:
            default:
                break;
        }
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == before );
        Execute( studio, "redo", "apply-drafts", "view-split" );
        Assert.True( buffer.Draft == updated && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == updated );
        Assert.True( Preserved( original, baseline ) );
    }
}
