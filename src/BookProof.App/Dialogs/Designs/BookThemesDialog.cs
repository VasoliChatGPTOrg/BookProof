namespace Vipl.BookProof.App.Dialogs;

internal sealed record BookThemeRequest( ImmutableArray<BookTheme> Themes, BookTheme Current );

internal sealed class BookThemesDialog : StudioDialog
{
    private readonly ComboBox _themes;
    private readonly TextBox _name;
    private readonly TextBox _preview;
    private readonly TextBlock _summary;
    private readonly Button _apply;
    private readonly Button _save;
    private readonly Button _delete;

    internal BookThemesDialog( BookThemeRequest request )
    {
        Title = UiText.BookThemes;
        Classes.Add( "studio-book-themes-dialog" );
        _themes = Register( "BookThemeChoice", new ComboBox
        {
            ItemsSource = request.Themes,
            SelectedItem = request.Themes.FirstOrDefault(),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
        }, UiText.AvailableBookThemes );
        _name = TextField( "BookThemeName", request.Current.Name, UiText.BookThemeName );
        _name.MaxLength = BookThemes.MaximumNameLength;
        _preview = Register( "BookThemePreview", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            Classes = { "studio-style-editor-css-preview" }
        }, UiText.Preview );
        _summary = Register( "BookThemeSummary", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        _apply = Register( "BookThemeApply", PrimaryButton( UiText.ApplyBookTheme,
            () => _themes.SelectedItem is BookTheme theme ? new BookThemeChange( BookThemeOperation.Apply, theme ) : null ), UiText.ApplyBookTheme );
        _save = ActionButton( "BookThemeSave", UiText.SaveBookThemeAs,
            () => Close( new BookThemeChange( BookThemeOperation.Save, request.Current with
            {
                Name = _name.Text!.Trim()
            } ) ) );
        _delete = ActionButton( "BookThemeDelete", UiText.DeleteBookTheme,
            () => Close( new BookThemeChange( BookThemeOperation.Delete, ( BookTheme ) _themes.SelectedItem! ) ) );
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children =
            {
                StudioControls.Text( UiText.AvailableBookThemes ), _themes, _summary,
                StudioControls.Text( UiText.BookThemeName ), _name, _save, _delete, _preview
            }
        };
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.BookThemesExplanation ) ], _apply, fields );
        _themes.SelectionChanged += ( _, _ ) => Refresh();
        _name.PropertyChanged += ( _, args ) =>
        {
            if ( args.Property == TextBox.TextProperty )
            {
                _save.IsEnabled = !string.IsNullOrWhiteSpace( _name.Text );
            }
        };
        Refresh();
    }

    private void Refresh()
    {
        var theme = _themes.SelectedItem as BookTheme;
        _apply.IsEnabled = theme is not null;
        _save.IsEnabled = !string.IsNullOrWhiteSpace( _name.Text );
        _delete.IsEnabled = theme is not null && !BookThemes.IsPreset( theme );
        _summary.Text = theme is null ? "" : UiText.Format( UiText.BookThemePreviewSummary, theme.Styles.Length );
        _preview.Text = theme is null ? "" : string.Join( "\n\n",
            theme.Styles.Select( style =>
            style + "\n" + string.Join( "\n", style.Properties.OrderBy( property => property.Key, StringComparer.Ordinal )
                .Select( property => property.Key + ": " + property.Value + ";" ) ) ) );
    }
}
