namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ComboBox _fontFamilyControl = new()
    {
        Classes = { "studio-choice" }
    };

    private Book? _fontChoicesBook;
    private ImmutableArray<FontChoice> _fontChoices = [];
    private bool _showingSelectionFont;

    /// <summary>The ribbon's font family choice: the book's declared families, the generic families and the installed families.</summary>
    private ComboBox FontFamilyChoice()
    {
        Avalonia.Automation.AutomationProperties.SetName( _fontFamilyControl, UiText.Font );
        ShowSelectionFont( null, null );
        return Named( "StudioFontFamily", _fontFamilyControl );
    }

    /// <summary>
    /// Shows the first family of the selected paragraphs' font. A family that neither the book nor this system offers is listed
    /// as missing at the top, so the authored value stays visible and is never replaced by a fallback.
    /// </summary>
    private void ShowSelectionFont( Book? book, SelectedCssValue? value )
    {
        if ( !ReferenceEquals( book, _fontChoicesBook ) || _fontChoices.IsEmpty )
        {
            _fontChoicesBook = book;
            _fontChoices = FontCatalog.Choices( book );
        }
        var selected = value is { Mixed: false, Value: { } css } ? FontCatalog.Selected( _fontChoices, css ) : null;
        IReadOnlyList<FontChoice> items = selected is { Source: FontSource.Missing } ? [ selected, .. _fontChoices ] : _fontChoices;
        _showingSelectionFont = true;
        try
        {
            if ( _fontFamilyControl.ItemsSource is not IReadOnlyList<FontChoice> current || !current.SequenceEqual( items ) )
            {
                _fontFamilyControl.ItemsSource = items;
            }
            _fontFamilyControl.SelectedItem = selected;
        }
        finally
        {
            _showingSelectionFont = false;
        }
    }
}
