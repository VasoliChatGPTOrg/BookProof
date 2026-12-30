using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Xunit;
using InkMode = Vipl.BookProof.DocumentSurfaces.DesignInkController.InkMode;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite
{
    // #709, "native screen readers, focus announcements" (WCAG 2.2, 1.3.1 and 4.1.2): the headings of a book looked like headings and were read as plain text, so
    // nobody could go from one to the next, and the layer that takes the focus while a pen is on was no element of the page.
    [ AvaloniaFact( DisplayName = "A screen reader meets the headings of the book with their levels, and the ink layer while a pen is on" ) ]
    public void PageSpeaksItsStructure()
    {
        using InkPage page = new( "<h1>Critique</h1><p>First <em>words</em>.</p><h3>Note</h3>" );
        var texts = page.Flow.GetVisualDescendants().OfType<SelectableTextBlock>().Select( ControlAutomationPeer.CreatePeerForElement ).ToArray();
        Assert.Equal( [ ( "Critique", 1 ), ( "First words.", 0 ), ( "Note", 3 ) ], texts.Select( text => ( text.GetName(), text.GetHeadingLevel() ) ) );
        page.Take( InkMode.Pen );
        var ink = ControlAutomationPeer.CreatePeerForElement( page.Flow.InkLayer );
        Assert.True( page.Flow.InkLayer.Focusable && ink.IsControlElement() && ink.GetName().Length > 0 );
    }
}
