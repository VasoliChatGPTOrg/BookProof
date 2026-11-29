namespace BookProof.App.Dialogs;

/// <summary>Edits the five book color roles against a page specimen before the author confirms.</summary>
internal sealed class BookPaletteDialog : StudioDialog
{
    internal BookPaletteDialog( IReadOnlyList<string> initial )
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
        var error = StudioControls.WrappedText( UiText.BookColorInvalid );
        var apply = PrimaryButton( UiText.Apply, () => true );
        for ( var i = 0; i < inputs.Length; i ++ )
        {
            fields.Children.Add( StudioControls.Row( StudioControls.Text( roles[ i ] ), inputs[ i ] ) );
            inputs[ i ].TextChanged += ( _, _ ) => Refresh();
        }
        fields.Children.AddRange( [ error, preview ] );
        Content = ScrollingForm( [ DialogTitle( Title ) ], apply, fields );
        Refresh();

        void Refresh()
        {
            var values = inputs.Select( field => field.Text ).ToArray();
            apply.IsEnabled = values.All( text => text is { Length: 7 } && text[ 0 ] == '#' && Color.TryParse( text, out _ ) );
            error.IsVisible = !apply.IsEnabled;
            if ( !apply.IsEnabled )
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
