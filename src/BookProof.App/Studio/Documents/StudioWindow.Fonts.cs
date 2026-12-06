namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string FontFamilyCommandPrefix = "font-family:";
    private const string FontSizeCommandPrefix = "font-size:";

    /// <summary>The font sizes the ribbon offers, in CSS pixels; the selection's own size is listed first when it is not one of them.</summary>
    private static readonly ImmutableArray<string> OfferedFontSizes = [ "10px", "12px", "14px", "16px", "18px", "20px", "24px", "28px", "32px" ];

    private readonly List<ComboBox> _fontFamilyControls = [];
    private readonly List<ComboBox> _fontSizeControls = [];

    private Book? _fontChoicesBook;
    private ImmutableArray<FontChoice> _fontChoices = [];
    private readonly SuppressionScope _showingSelectionCharacters = new();

    /// <summary>A font family choice of the ribbon or the Inspector: the book's declared families, the generic families and the installed families.</summary>
    private ComboBox FontFamilyChoice( string name )
    {
        var choice = CharacterChoice( name, UiText.Font, _fontFamilyControls, item => item is FontChoice font ? FontFamilyCommandPrefix + font.Family : null );
        choice.Classes.Add( "studio-font-family-choice" );
        return choice;
    }

    /// <summary>A font size choice of the ribbon or the Inspector.</summary>
    private ComboBox FontSizeChoice( string name )
    {
        var choice = CharacterChoice( name, UiText.FontSize, _fontSizeControls, item => item is string size ? FontSizeCommandPrefix + size : null );
        choice.Classes.Add( "studio-font-size-choice" );
        return choice;
    }

    /// <summary>A choice that shows the inspected text's value and applies a picked value to the selected text once its drop-down closes.</summary>
    private ComboBox CharacterChoice( string name, string label, List<ComboBox> owners, Func<object?, string?> command )
    {
        var box = new ComboBox
        {
            Classes = { "studio-choice" }
        };
        Avalonia.Automation.AutomationProperties.SetName( box, label );
        box.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingSelectionCharacters.Suppressed && command( box.SelectedItem ) is { } id )
            {
                box.AfterDropDownCloses( () => Events.Start( () => ApplyChosenCharactersAsync( id ) ) );
            }
        };
        owners.Add( box );
        ShowSelectionCharacters( _fontChoicesBook, null, null );
        return Named( name, box );
    }

    private void RegisterFontCommands()
    {
        _commandRouter.RegisterPrefix( FontFamilyCommandPrefix,
            command => ApplyCharacterStyleAsync( command, CssProperties.FontFamily, CharacterStyles.FamilyValue( command[ FontFamilyCommandPrefix.Length .. ] ) ),
            InlineFormattingUnavailable );
        _commandRouter.RegisterPrefix( FontSizeCommandPrefix,
            command => ApplyCharacterStyleAsync( command, CssProperties.FontSize, command[ FontSizeCommandPrefix.Length .. ] ),
            InlineFormattingUnavailable );
        _commandRouter.Register( [ "font-size-increase", "font-size-decrease" ],
            async command =>
        {
            await ApplyCharacterStyleAsync( command, CssProperties.FontSize, FontSizeSteps.Step( _inspectedCharacters?.GetValueOrDefault( CssProperties.FontSize ), command == "font-size-increase" ) ).ConfigureAwait(false);
            UpdateStyleInspector();
        },
            _ => InlineFormattingUnavailable() );
        _commandRouter.Register( "small-caps",
            async () =>
        {
            await ApplyCharacterStyleAsync( "small-caps", CssProperties.FontVariantCaps, SmallCapsShown ? "normal" : SmallCapsValue ).ConfigureAwait(false);
            UpdateStyleInspector();
        },
            InlineFormattingUnavailable );
    }

    private const string SmallCapsValue = "small-caps";

    /// <summary>The computed character formatting of the one inspected element; null for no or a mixed selection.</summary>
    private IReadOnlyDictionary<string, string>? _inspectedCharacters;

    private bool SmallCapsShown => _inspectedCharacters is { } characters &&
        ( characters.GetValueOrDefault( CssProperties.FontVariantCaps ) == SmallCapsValue || characters.GetValueOrDefault( CssProperties.FontVariant ) == SmallCapsValue );

    /// <summary>Applies a picked family or size; a refused or failed pick shows the selection's actual values again.</summary>
    private async Task ApplyChosenCharactersAsync( string command )
    {
        await ExecuteAsync( command ).ConfigureAwait(false);
        UpdateStyleInspector();
    }

    /// <summary>
    /// Gives the selected text the family or size through the isolated direct-formatting stylesheet. Pending drafts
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
            result = await Session.ApplyCharacterStyleAsync( target, property, value, work.Token ).ConfigureAwait(false);
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Font, UiText.CharacterFormattingCouldNotBeApplied );
            return;
        }
        await ShowContentTransactionAsync( input, result, UiText.CharacterFormattingApplied ).ConfigureAwait(false);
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
        using ( _showingSelectionCharacters.Enter() )
        {
            foreach ( var box in _fontFamilyControls )
            {
                ShowChoice( box, _fontChoices, font, font is { Source: FontSource.Missing } );
            }
            foreach ( var box in _fontSizeControls )
            {
                ShowChoice( box, OfferedFontSizes, size, size is not null && !OfferedFontSizes.Contains( size ) );
            }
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
