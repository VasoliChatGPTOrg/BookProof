using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.UI.Controls;
using Xunit;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite
{
    // #675, eef8f745. Verify the packaged generator against real Avalonia registrations as well as its source fixture.
    [ AvaloniaFact ]
    public void ParagraphPropertyRegistrations()
    {
        var editor = typeof( DesignParagraphTextBox );
        var decorations = Declaration( nameof( DesignParagraphTextBox.TextDecorations ) );
        Assert.Equal( typeof( TextBlock ), decorations.RegisteredBy );
        Assert.Same( TextBlock.TextDecorationsProperty, DesignParagraphTextBox.TextDecorationsProperty );

        var styles = Declaration( nameof( DesignParagraphTextBox.InlineStyles ) );
        Assert.NotNull( styles.DefaultMember );
        var member = editor.GetProperty( styles.DefaultMember, BindingFlags.NonPublic | BindingFlags.Static );
        var expected = Assert.IsType<IReadOnlyList<DesignInlineSpan>>( member?.GetValue( null ), exactMatch: false );
        Assert.Empty( expected );
        Assert.Equal( expected, DesignParagraphTextBox.InlineStylesProperty.GetDefaultValue( editor ) );
        return;

        StyledPropertyAttribute Declaration( string name ) =>
            Assert.IsType<StyledPropertyAttribute>( editor.GetProperty( name )?.GetCustomAttribute<StyledPropertyAttribute>() );
    }
}
