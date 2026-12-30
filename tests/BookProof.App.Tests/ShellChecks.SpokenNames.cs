using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #709, "native screen readers, focus announcements" (WCAG 2.2, 4.1.2). A number field hands the focus to the text inside it, which had no name, and its two
    // step buttons had none either. A field that is explained again after a change of the book keeps its parts up to date.
    [ AvaloniaFact( DisplayName = "The text and the step buttons of a number field are named after the field" ) ]
    public void NumberFieldsNameTheirParts()
    {
        NumericUpDown field = new();
        AutomationProperties.SetName( field, "Margin" );
        AutomationProperties.SetHelpText( field, "Millimetres" );
        Window window = new()
        {
            Content = field
        };
        window.Show();
        window.UpdateLayout();
        field.Focus();
        var focused = ControlAutomationPeer.CreatePeerForElement( ( Control ) window.FocusManager.GetFocusedElement()! );
        Assert.True( focused.GetName() == "Margin" && focused.GetHelpText() == "Millimetres", "The focus is in a part without a name." );
        Assert.Equal( [ "Increase Margin", "Decrease Margin" ], Steps() );
        AutomationProperties.SetName( field, "Gutter" );
        Assert.Equal( "Gutter", focused.GetName() );
        Assert.Equal( [ "Increase Gutter", "Decrease Gutter" ], Steps() );
        window.Close();
        return;

        string[] Steps() => [ .. field.GetVisualDescendants().OfType<RepeatButton>().Select( step => ControlAutomationPeer.CreatePeerForElement( step ).GetName() ) ];
    }
}
