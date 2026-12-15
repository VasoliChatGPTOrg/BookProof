using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>
/// Names a custom palette and edits its five color roles against a page specimen. Save stays disabled while a color is invalid or the
/// name is empty or already taken; Cancel changes nothing.
/// </summary>
internal sealed class BookPaletteDialog : StudioDialog
{
    internal BookPaletteDialog( IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames )
    {
        Title = FormattingText.BookColorEdit;
        Classes.Add( StudioClasses.PresentationDialog );
        var sample = new StackPanel
        {
            Classes = { StudioClasses.DialogPanel }
        };
        var preview = new Border
        {
            Child = sample,
            Classes = { StudioClasses.PaletteSample }
        };
        Describe( preview, FormattingText.BookPalettePreview );
        var heading = Text( FormattingText.GalleryChapterSample, StudioClasses.Brand );
        var body = Text( FormattingText.GalleryBodySample );
        var accent = new Separator();
        var link = Text( FormattingText.BookColorLink );
        link.TextDecorations = TextDecorations.Underline;
        sample.Children.AddRange( [ heading, body, accent, link ] );
        string[] roles = [ FormattingText.BookColorPaper, FormattingText.BookColorText, FormattingText.BookColorHeading, FormattingText.BookColorAccent, FormattingText.BookColorLink ];
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        var inputs = roles.Select( ( label, index ) => TextField( "BookColor" + index, initial[ index ], label ) ).ToArray();
        var name = TextField( "BookPaletteName", FormattingText.CustomBookPalette, FormattingText.BookPaletteName );
        var error = WrappedText( FormattingText.BookColorInvalid );
        var apply = Register( "BookPaletteSave", PrimaryButton( FormattingText.SaveBookPalette, () => new BookDesignPalette( name.Text!.Trim(), [ .. inputs.Select( field => field.Text! ) ] ) ) );
        fields.Children.Add( Row( Text( FormattingText.BookPaletteName ), name ) );
        name.TextChanged += ( _, _ ) => Refresh();
        for ( var i = 0; i < inputs.Length; i ++ )
        {
            fields.Children.Add( Row( Text( roles[ i ] ), inputs[ i ] ) );
            inputs[ i ].TextChanged += ( _, _ ) => Refresh();
        }
        fields.Children.AddRange( [ error, preview ] );
        Content = ScrollingForm( [ DialogTitle( Title ) ], apply, fields );
        Refresh();
        return;

        void Refresh()
        {
            var values = inputs.Select( field => field.Text ).ToArray();
            var colorsValid = values.All( text => text is [ '#', _, _, _, _, _, _ ] && Color.TryParse( text, out _ ) );
            var nameTaken = takenNames.Contains( name.Text?.Trim() ?? "", StringComparer.CurrentCultureIgnoreCase );
            apply.IsEnabled = colorsValid && !string.IsNullOrWhiteSpace( name.Text ) && !nameTaken;
            error.Text = nameTaken ? FormattingText.BookPaletteNameTaken : FormattingText.BookColorInvalid;
            error.IsVisible = !apply.IsEnabled;
            if ( !colorsValid )
                return;
            var inks = values.Select( value => Brush.Parse( value! ) ).ToArray();
            preview.Background = inks[ 0 ];
            body.Foreground = inks[ 1 ];
            heading.Foreground = inks[ 2 ];
            accent.Background = inks[ 3 ];
            link.Foreground = inks[ 4 ];
        }
    }
}
