using Avalonia.Automation;
using Vipl.BookProof.DocumentSurfaces.Localization;
using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Formatting;

/// <summary>One selection drives both the ribbon and inspector without turning their refreshes into edits.</summary>
public sealed class CharacterChoices( INameScope names, EventWork events, Func<string, Task> apply )
{
    public const string FontFamilyCommandPrefix = "font-family:";
    public const string FontSizeCommandPrefix = "font-size:";

    /// <summary>The font sizes the ribbon offers, in CSS pixels; the selection's own size is listed first when it is not one of them.</summary>
    private static readonly ImmutableArray<string> OfferedFontSizes = [ "10px", "12px", "14px", "16px", "18px", "20px", "24px", "28px", "32px" ];

    private readonly List<ComboBox> _fontFamilyControls = [];
    private readonly List<ComboBox> _fontSizeControls = [];

    private Book? _fontChoicesBook;
    private ImmutableArray<FontChoice> _fontChoices = [];
    private readonly SuppressionScope _showingSelectionCharacters = new();

    /// <summary>A font family choice of the ribbon or the Inspector: the book's declared families, the generic families and the installed families.</summary>
    public ComboBox FontFamilyChoice( string name )
    {
        var choice = CharacterChoice( name, DocumentSurfacesText.Font, _fontFamilyControls, item => item is FontChoice font ? FontFamilyCommandPrefix + font.Family : null );
        choice.Classes.Add( StudioClasses.FontFamilyChoice );
        return choice;
    }

    /// <summary>A font size choice of the ribbon or the Inspector.</summary>
    public ComboBox FontSizeChoice( string name )
    {
        var choice = CharacterChoice( name, FormattingText.FontSize, _fontSizeControls, item => item is string size ? FontSizeCommandPrefix + size : null );
        choice.Classes.Add( StudioClasses.FontSizeChoice );
        return choice;
    }

    /// <summary>A choice that shows the inspected text's value and applies a picked value to the selected text once its drop-down closes.</summary>
    private ComboBox CharacterChoice( string name, string label, List<ComboBox> owners, Func<object?, string?> command )
    {
        var box = new ComboBox
        {
            Classes = { StudioClasses.Choice }
        };
        AutomationProperties.SetName( box, label );
        box.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingSelectionCharacters.Suppressed && command( box.SelectedItem ) is { } id )
            {
                box.AfterDropDownCloses( () => events.Start( () => apply( id ) ) );
            }
        };
        owners.Add( box );
        ShowSelectionCharacters( _fontChoicesBook, null, null );
        return RegisterControl( names, name, box );
    }

    public const string SmallCapsValue = "small-caps";

    /// <summary>The computed character formatting of the one inspected element; null for no or a mixed selection.</summary>
    private IReadOnlyDictionary<string, string>? _inspectedCharacters;

    public bool SmallCapsShown => _inspectedCharacters is { } characters &&
        ( characters.GetValueOrDefault( CssProperties.FontVariantCaps ) == SmallCapsValue || characters.GetValueOrDefault( CssProperties.FontVariant ) == SmallCapsValue );

    public string StepSize( bool larger ) => FontSizeSteps.Step( _inspectedCharacters?.GetValueOrDefault( CssProperties.FontSize ), larger );

    public void Show( IReadOnlyDictionary<string, string>? characters, Book? book, string? family, string? size )
    {
        _inspectedCharacters = characters;
        ShowSelectionCharacters( book, family, size );
    }

    public void Clear() => Show( null, _fontChoicesBook, null, null );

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
        var items = unlisted ? [ selected!, .. offered ] : offered;
        if ( box.ItemsSource is not IReadOnlyList<T> current || !current.SequenceEqual( items ) )
        {
            box.ItemsSource = items;
        }
        box.SelectedItem = selected;
    }
}
