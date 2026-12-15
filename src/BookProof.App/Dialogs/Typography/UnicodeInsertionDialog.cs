using System.Globalization;
using System.Text;
using System.Xml;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs.Typography;

internal sealed class UnicodeInsertionDialog : StudioDialog
{
    internal UnicodeInsertionDialog()
    {
        Title = FormattingText.RibbonSpecialCharacter;
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        var search = new TextBox
        {
            PlaceholderText = FormattingText.UnicodeSearch
        };
        var input = new TextBox
        {
            PlaceholderText = "U+00A7"
        };
        var choices = new ComboBox();
        var error = Text( FormattingText.InvalidUnicodeCodePoint );
        error.TextWrapping = TextWrapping.Wrap;
        var insert = PrimaryButton( UiText.Insert, Selected );
        var symbols = new[]
        {
            Choice( '§', FormattingText.UnicodeSection ),
            Choice( '¶', FormattingText.UnicodePilcrow ),
            Choice( '©', FormattingText.UnicodeCopyright ),
            Choice( '™', FormattingText.UnicodeTrademark ),
            Choice( '…', FormattingText.UnicodeEllipsis ),
            Choice( 'Ω', FormattingText.UnicodeOmega ),
            Choice( '→', FormattingText.UnicodeRightArrow ),
            Choice( '•', FormattingText.UnicodeBullet )
        };
        Describe( search, FormattingText.UnicodeSearch );
        Describe( input, FormattingText.UnicodeCodePoint );
        Describe( choices, UiText.RibbonSpecialCharacters );

        Content = ScrollingForm( [ DialogTitle( Title ) ], insert, new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                search, choices, Text( FormattingText.UnicodeCodePoint ), input, error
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
