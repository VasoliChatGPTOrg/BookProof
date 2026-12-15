using Avalonia.Media;

using Avalonia.Layout;

namespace Vipl.BookProof.Formatting;

public sealed class BookThemesDialog : DialogView
{
    private readonly ComboBox _themes;
    private readonly TextBox _name;
    private readonly TextBox _preview;
    private readonly TextBlock _summary;
    private readonly Button _apply;
    private readonly Button _save;
    private readonly Button _delete;

    public BookThemesDialog( BookThemeRequest request )
    {
        Title = FormattingText.BookThemes;
        Classes.Add( StudioClasses.BookThemesDialog );
        _themes = Forms.Register( "BookThemeChoice", new ComboBox
        {
            ItemsSource = request.Themes,
            SelectedItem = request.Themes.FirstOrDefault(),
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, FormattingText.AvailableBookThemes );
        _name = Forms.TextField( "BookThemeName", request.Current.Name, FormattingText.BookThemeName );
        _name.MaxLength = BookThemes.MaximumNameLength;
        _preview = Forms.Register( "BookThemePreview", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            Classes = { StudioClasses.StyleEditorCssPreview }
        }, ControlsText.Preview );
        _summary = Forms.Register( "BookThemeSummary", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        _apply = Forms.Register( "BookThemeApply", Forms.PrimaryButton( FormattingText.ApplyBookTheme,
            () => _themes.SelectedItem is BookTheme theme ? new BookThemeChange( BookThemeOperation.Apply, theme ) : null ), FormattingText.ApplyBookTheme );
        _save = Forms.ActionButton( "BookThemeSave", FormattingText.SaveBookThemeAs,
            () => Close( new BookThemeChange( BookThemeOperation.Save, request.Current with
            {
                Name = _name.Text!.Trim()
            } ) ) );
        _delete = Forms.ActionButton( "BookThemeDelete", FormattingText.DeleteBookTheme,
            () => Close( new BookThemeChange( BookThemeOperation.Delete, ( BookTheme ) _themes.SelectedItem! ) ) );
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                Text( FormattingText.AvailableBookThemes ), _themes, _summary,
                Text( FormattingText.BookThemeName ), _name, _save, _delete, _preview
            }
        };
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( FormattingText.BookThemesExplanation ) ], _apply, fields );
        _themes.SelectionChanged += ( _, _ ) => Refresh();
        _name.WhenTextChanges( () => _save.IsEnabled = !string.IsNullOrWhiteSpace( _name.Text ) );
        Refresh();
    }

    private void Refresh()
    {
        var theme = _themes.SelectedItem as BookTheme;
        _apply.IsEnabled = theme is not null;
        _save.IsEnabled = !string.IsNullOrWhiteSpace( _name.Text );
        _delete.IsEnabled = theme is not null && !BookThemes.IsPreset( theme );
        _summary.Text = theme is null ? "" : FormattingText.Format( FormattingText.BookThemePreviewSummary, theme.Styles.Length );
        _preview.Text = theme is null ? "" : string.Join( "\n\n",
            theme.Styles.Select( style =>
            style + "\n" + string.Join( "\n", style.Properties.OrderBy( property => property.Key, StringComparer.Ordinal )
                .Select( property => property.Key + ": " + property.Value + ";" ) ) ) );
    }
}
