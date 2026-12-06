namespace Vipl.BookProof.App.Dialogs;

/// <summary>
/// Names a custom palette and edits its five color roles against a page specimen. Save stays disabled while a color is invalid or the
/// name is empty or already taken; Cancel changes nothing.
/// </summary>
internal sealed class BookPaletteDialog : StudioDialog
{
    internal BookPaletteDialog( IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames )
    {
        Title = UiText.BookColorEdit;
        Classes.Add( "studio-presentation-dialog" );
        var sample = new StackPanel
        {
            Classes = { "studio-dialog-panel" }
        };
        var preview = new Border
        {
            Child = sample,
            Classes = { "studio-palette-sample" }
        };
        StudioControls.Describe( preview, UiText.BookPalettePreview );
        var heading = StudioControls.Text( UiText.GalleryChapterSample, "brand" );
        var body = StudioControls.Text( UiText.GalleryBodySample );
        var accent = new Separator();
        var link = StudioControls.Text( UiText.BookColorLink );
        link.TextDecorations = TextDecorations.Underline;
        sample.Children.AddRange( [ heading, body, accent, link ] );
        string[] roles = [ UiText.BookColorPaper, UiText.BookColorText, UiText.BookColorHeading, UiText.BookColorAccent, UiText.BookColorLink ];
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        var inputs = roles.Select( ( label, index ) => TextField( "BookColor" + index, initial[ index ], label ) ).ToArray();
        var name = TextField( "BookPaletteName", UiText.CustomBookPalette, UiText.BookPaletteName );
        var error = StudioControls.WrappedText( UiText.BookColorInvalid );
        var apply = Register( "BookPaletteSave", PrimaryButton( UiText.SaveBookPalette, () => new BookDesignPalette( name.Text!.Trim(), [ .. inputs.Select( field => field.Text! ) ] ) ) );
        fields.Children.Add( StudioControls.Row( StudioControls.Text( UiText.BookPaletteName ), name ) );
        name.TextChanged += ( _, _ ) => Refresh();
        for ( var i = 0; i < inputs.Length; i ++ )
        {
            fields.Children.Add( StudioControls.Row( StudioControls.Text( roles[ i ] ), inputs[ i ] ) );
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
            error.Text = nameTaken ? UiText.BookPaletteNameTaken : UiText.BookColorInvalid;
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
