namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string FontFamilyCommandPrefix = "font-family:";
    private const string FontSizeCommandPrefix = "font-size:";

    /// <summary>The font sizes the ribbon offers, in CSS pixels; the selection's own size is listed first when it is not one of them.</summary>
    private static readonly ImmutableArray<string> OfferedFontSizes = [ "10px", "12px", "14px", "16px", "18px", "20px", "24px", "28px", "32px" ];

    private readonly ComboBox _fontFamilyControl = new()
    {
        Classes = { "studio-choice" }
    };

    private readonly ComboBox _fontSizeControl = new()
    {
        Classes = { "studio-choice" }
    };

    private Book? _fontChoicesBook;
    private ImmutableArray<FontChoice> _fontChoices = [];
    private bool _showingSelectionCharacters;

    /// <summary>The ribbon's font family choice: the book's declared families, the generic families and the installed families.</summary>
    private ComboBox FontFamilyChoice()
    {
        Avalonia.Automation.AutomationProperties.SetName( _fontFamilyControl, UiText.Font );
        _fontFamilyControl.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingSelectionCharacters && _fontFamilyControl.SelectedItem is FontChoice choice )
            {
                _fontFamilyControl.AfterDropDownCloses( async () => await ApplyChosenCharactersAsync( FontFamilyCommandPrefix + choice.Family ) );
            }
        };
        ShowSelectionCharacters( null, null, null );
        return Named( "StudioFontFamily", _fontFamilyControl );
    }

    private ComboBox FontSizeChoice()
    {
        Avalonia.Automation.AutomationProperties.SetName( _fontSizeControl, UiText.FontSize );
        _fontSizeControl.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingSelectionCharacters && _fontSizeControl.SelectedItem is string size )
            {
                _fontSizeControl.AfterDropDownCloses( async () => await ApplyChosenCharactersAsync( FontSizeCommandPrefix + size ) );
            }
        };
        return Named( "StudioFontSize", _fontSizeControl );
    }

    private void RegisterFontCommands()
    {
        _commandRouter.RegisterPrefix( FontFamilyCommandPrefix,
            command => ApplyCharacterStyleAsync( command, CssProperties.FontFamily, CharacterStyles.FamilyValue( command[ FontFamilyCommandPrefix.Length .. ] ) ),
            InlineFormattingUnavailable );
        _commandRouter.RegisterPrefix( FontSizeCommandPrefix,
            command => ApplyCharacterStyleAsync( command, CssProperties.FontSize, command[ FontSizeCommandPrefix.Length .. ] ),
            InlineFormattingUnavailable );
    }

    /// <summary>Applies a picked family or size; a refused or failed pick shows the selection's actual values again.</summary>
    private async Task ApplyChosenCharactersAsync( string command )
    {
        await ExecuteAsync( command );
        UpdateStyleInspector();
    }

    /// <summary>
    /// Gives the selected text the family or size as a managed class with its rule in the BookProof stylesheet. Pending drafts
    /// commit with the change as one undoable transaction, and the selection keeps covering the same text.
    /// </summary>
    private Task ApplyCharacterStyleAsync( string command, string property, string value ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( command ) )
            return;
        var input = CaptureContentSelection();
        var target = new CharacterTarget( input.Source.Buffer.Path, input.Source.Text, input.Range.Anchor, input.Range.Active );
        SourceStructureResult result;
        try
        {
            result = await Session.ApplyCharacterStyleAsync( target, property, value, work.Token );
        }
        catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException )
        {
            GlobalStatus.Text = UiText.Format( UiText.CharacterFormattingCouldNotBeApplied, error.Message );
            return;
        }
        await ShowContentTransactionAsync( input, result, UiText.CharacterFormattingApplied );
    } );

    /// <summary>
    /// Shows the family and size of the inspected text. A family or size that neither the book nor this system offers is listed
    /// first, so the authored value stays visible and is never replaced by a fallback.
    /// </summary>
    private void ShowSelectionCharacters( Book? book, string? family, string? size )
    {
        if ( !ReferenceEquals( book, _fontChoicesBook ) || _fontChoices.IsEmpty )
        {
            _fontChoicesBook = book;
            _fontChoices = FontCatalog.Choices( book );
        }
        var font = FontCatalog.Selected( _fontChoices, family );
        _showingSelectionCharacters = true;
        try
        {
            ShowChoice( _fontFamilyControl, _fontChoices, font, font is { Source: FontSource.Missing } );
            ShowChoice( _fontSizeControl, OfferedFontSizes, size, size is not null && !OfferedFontSizes.Contains( size ) );
        }
        finally
        {
            _showingSelectionCharacters = false;
        }
    }

    private static void ShowChoice<T>( ComboBox box, IReadOnlyList<T> offered, T? selected, bool unlisted )
    {
        IReadOnlyList<T> items = unlisted ? [ selected!, .. offered ] : offered;
        if ( box.ItemsSource is not IReadOnlyList<T> current || !current.SequenceEqual( items ) )
        {
            box.ItemsSource = items;
        }
        box.SelectedItem = selected;
    }
}
