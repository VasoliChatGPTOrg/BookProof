using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // V18 (#709, docs/design/workspaces-v18/BookProof-v18.html): the buttons of dialogs and panels are outlined on the surface, also while they cannot be
    // used, and the primary button is one filled shape. Fluent paints a translucent gray without a frame, and a light frame around the primary button.
    // A field that cannot be used keeps the surface of the one beside it and only its frame fades, where Fluent draws a gray box.
    [ AvaloniaFact( DisplayName = "Every palette outlines buttons and toggles on the surface, marks a chosen one with the selection and leaves primary, tab close and spinner buttons and unavailable fields without a gray fill" ) ]
    public void ButtonFrames()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Button plain = new()
        {
            Content = "Plain"
        };
        Button off = new()
        {
            Content = "Off",
            IsEnabled = false
        };
        Button primary = new()
        {
            Content = "Primary",
            Classes = { "studio-primary" }
        };
        ToggleButton toggle = new()
        {
            Content = "Toggle"
        };
        ToggleButton chosen = new()
        {
            Content = "Chosen",
            IsChecked = true
        };
        NumericUpDown number = new()
        {
            Minimum = 0,
            Value = 0
        };
        var choices = Pair<ComboBox>();
        var texts = Pair<TextBox>();
        var dialog = Track( new Window
        {
            Classes = { "studio" },
            Content = new StackPanel
            {
                Children =
                {
                    plain, off, primary, toggle, chosen, number, choices[ 0 ], choices[ 1 ], texts[ 0 ], texts[ 1 ]
                }
            }
        } );
        dialog.Show( studio );
        foreach ( var variant in ShowPalettes( studio, dialog ) )
        {
            foreach ( var button in new[] { plain, off, toggle } )
            {
                var face = Face( button );
                Assert.True( face.BorderThickness == new Thickness( 1 ) && SolidColor( face.Background ) == Palette( "Studio.Surface" ) && SolidColor( face.BorderBrush ) == Palette( "Studio.Border" ),
                    $"{variant}: {button.Content} is {face.Background} in a frame of {face.BorderBrush} {face.BorderThickness}" );
            }

            Assert.True( SolidColor( Face( primary ).Background ) == Palette( "Studio.PrimaryBackground" ) && SolidColor( Face( primary ).BorderBrush ) == Palette( "Studio.PrimaryBackground" ),
                $"{variant}: the primary button is {Face( primary ).Background} in a frame of {Face( primary ).BorderBrush}" );

            Assert.True( SolidColor( Face( chosen ).Background ) == Palette( "Studio.Selection" ) && SolidColor( Face( chosen ).BorderBrush ) == Palette( "Studio.Accent" ),
                $"{variant}: a chosen toggle is {Face( chosen ).Background} in a frame of {Face( chosen ).BorderBrush}" );
            var arrow = number.GetVisualDescendants().OfType<RepeatButton>().First( button => !button.IsEffectivelyEnabled );
            Assert.True( SolidColor( Face( arrow ).Background ).A == 0, $"{variant}: the arrow of a number at its limit is filled with {Face( arrow ).Background}" );

            FieldKeepsItsSurface( choices, "Background" );
            FieldKeepsItsSurface( texts, "PART_BorderElement" );

            var close = studio.GetVisualDescendants().OfType<Button>().First( button => button is { Name: "CloseDocumentButton", IsEffectivelyVisible: true } );
            Assert.True( Face( close ).BorderThickness == default && SolidColor( Face( close ).Background ).A == 0, $"{variant}: the close button of a document tab has a frame or a fill" );
            continue;

            Color Palette( string key ) => SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, key )! );

            void FieldKeepsItsSurface( IReadOnlyList<Control> fields, string part )
            {
                var faces = fields.Select( field => field.GetVisualDescendants().OfType<Border>().First( border => border.Name == part ) ).ToArray();
                Assert.True( SolidColor( faces[ 1 ].Background ) == SolidColor( faces[ 0 ].Background ) && SolidColor( faces[ 1 ].BorderBrush ) == Palette( "Studio.Border" ),
                    $"{variant}: an unavailable {fields[ 1 ].GetType().Name} is {faces[ 1 ].Background} in a frame of {faces[ 1 ].BorderBrush}, beside {faces[ 0 ].Background}" );
            }
        }

        dialog.Close();
        studio.CloseTestSession();
        return;

        // The same field twice, the second one unavailable.
        static IReadOnlyList<T> Pair<T>() where T : Control, new() => [ new(), new()
        {
            IsEnabled = false
        } ];

        static ContentPresenter Face( Button button ) => button.GetVisualDescendants().OfType<ContentPresenter>().First( part => part.Name == "PART_ContentPresenter" );
    }
}
