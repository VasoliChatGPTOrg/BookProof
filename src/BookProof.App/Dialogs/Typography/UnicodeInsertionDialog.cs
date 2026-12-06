using System.Globalization;
using System.Text;
using System.Xml;

namespace Vipl.BookProof.App.Dialogs.Typography;

internal sealed class UnicodeInsertionDialog : StudioDialog
{
    internal UnicodeInsertionDialog()
    {
        Title = UiText.RibbonSpecialCharacter;
        Classes.Add( "studio-ribbon-notice" );
        SizeToContent = SizeToContent.WidthAndHeight;
        var search = new TextBox
        {
            PlaceholderText = UiText.UnicodeSearch
        };
        var input = new TextBox
        {
            PlaceholderText = "U+00A7"
        };
        var choices = new ComboBox();
        var error = StudioControls.Text( UiText.InvalidUnicodeCodePoint );
        error.TextWrapping = TextWrapping.Wrap;
        var insert = PrimaryButton( UiText.Insert, () => Selected() );
        var symbols = new[]
        {
            Choice( '§', UiText.UnicodeSection ),
            Choice( '¶', UiText.UnicodePilcrow ),
            Choice( '©', UiText.UnicodeCopyright ),
            Choice( '™', UiText.UnicodeTrademark ),
            Choice( '…', UiText.UnicodeEllipsis ),
            Choice( 'Ω', UiText.UnicodeOmega ),
            Choice( '→', UiText.UnicodeRightArrow ),
            Choice( '•', UiText.UnicodeBullet )
        };
        StudioControls.Describe( search, UiText.UnicodeSearch );
        StudioControls.Describe( input, UiText.UnicodeCodePoint );
        StudioControls.Describe( choices, UiText.RibbonSpecialCharacters );

        Content = ScrollingForm( [ DialogTitle( Title ) ], insert, new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children =
            {
                search, choices, StudioControls.Text( UiText.UnicodeCodePoint ), input, error
            }
        } );
        search.TextChanged += ( _, _ ) => Filter();
        input.TextChanged += ( _, _ ) => Update();
        choices.SelectionChanged += ( _, _ ) => Update();
        Filter();
        return;

        static ViewChoice<string> Choice( char symbol, string name ) => new( symbol.ToString(), $"U+{( int ) symbol:X4}  {symbol} · {name}" );
        string? Selected() => string.IsNullOrWhiteSpace( input.Text ) ? ( choices.SelectedItem as ViewChoice<string> )?.Value : CodePoint( input.Text );

        void Filter()
        {
            var query = search.Text?.Trim() ?? "";
            choices.ItemsSource = symbols.Where( symbol => symbol.Caption.Contains( query, StringComparison.CurrentCultureIgnoreCase ) ).ToArray();
            choices.SelectedIndex = 0;
            Update();
        }

        void Update()
        {
            insert.IsEnabled = Selected() is not null;
            error.IsVisible = !string.IsNullOrWhiteSpace( input.Text ) && !insert.IsEnabled;
        }
    }

    internal static string? CodePoint( string input )
    {
        var hex = input.Trim();
        if ( hex.StartsWith( "U+", StringComparison.OrdinalIgnoreCase ) )
        {
            hex = hex[ 2 .. ];
        }
        if ( !int.TryParse( hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value ) ||
            !Rune.TryCreate( value, out var scalar ) || scalar.IsBmp && !XmlConvert.IsXmlChar( ( char ) value ) )
            return null;
        return scalar.ToString();
    }
}
