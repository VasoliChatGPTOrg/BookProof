using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #709, "native screen readers, focus announcements" (WCAG 2.2, 4.1.2): AvaloniaEdit draws the text itself and reports a control that no screen
    // reader stops at, so the main editor of the program was silent: no name, no role, no text.
    [ Fact( DisplayName = "A screen reader meets Code as an edit field and hears the line the caret moves to" ) ]
    public async Task CodeSpeaksItsLine() => await WithCodeAsync( "<p>first</p>\n<p>second</p>\n<p>third</p>",
        ( _, editor, buffer ) =>
    {
        var field = ControlAutomationPeer.CreatePeerForElement( editor.TextArea );
        Assert.True( field.IsControlElement() && field.GetAutomationControlType() == AutomationControlType.Edit, "Code is not an edit field." );
        Assert.Equal( "Code", field.GetName() );
        var line = Assert.IsType<IValueProvider>( field, exactMatch: false );
        List<object?> spoken = [];
        field.PropertyChanged += ( _, change ) => spoken.Add( change.Property == ValuePatternIdentifiers.ValueProperty ? change.NewValue : change.Property );

        editor.TextArea.Caret.Line = 2;
        editor.TextArea.Caret.Column = 4;
        editor.TextArea.Caret.Line = 3;
        Assert.Equal( [ "<p>second</p>", "<p>third</p>" ], spoken );

        line.SetValue( "<p>dictated</p>" );
        Assert.Equal( "<p>first</p>\n<p>second</p>\n<p>dictated</p>", buffer.Draft );
        Assert.Equal( "<p>dictated</p>", line.Value );
        editor.IsReadOnly = true;
        line.SetValue( "lost" );
        Assert.True( line is { IsReadOnly: true, Value: "<p>dictated</p>" }, "A tool wrote into a source that is only for reading." );
    } );
}
