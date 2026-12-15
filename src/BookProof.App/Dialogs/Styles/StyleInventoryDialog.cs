using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>The classes of the book, what a class does at its first use, and the class the dialog opens on.</summary>
internal sealed record StyleInventoryRequest( ImmutableArray<StyleClassEntry> Classes, Func<string, StyleClassEffect?> Effect, string? SelectedClass );

/// <summary>A place the inventory leads to: a rule in its stylesheet or document, or the first use of a class.</summary>
internal sealed record StyleInventoryChoice( string Resource, int? SourceOffset, int? BlockIndex = null );

/// <summary>
/// Lists every class of the book with its origin and uses (#466). The chosen class shows the rules that define it with
/// their places and what it does at its first use; a rule or that use can be opened. Nothing is changed here.
/// </summary>
internal sealed class StyleInventoryDialog : StudioDialog
{
    private readonly StyleInventoryRequest _request;
    private readonly ListBox _classes, _rules, _effect;
    private readonly TextBlock _note;
    private readonly Button _openRule, _goToUse;
    private StyleClassEffect? _shownEffect;

    internal StyleInventoryDialog( StyleInventoryRequest request )
    {
        _request = request;
        Title = FormattingText.StyleInventoryTitle;
        Classes.Add( StudioClasses.StyleInventoryDialog );
        _classes = Register( "StyleInventoryClasses",
            new ListBox
            {
                ItemsSource = request.Classes.Select( entry => new DialogOption<StyleClassEntry>( entry, Row( entry ) ) ).ToArray()
            },
            FormattingText.StyleInventoryClasses );
        _rules = Register( "StyleInventoryRules", new ListBox(), FormattingText.StyleInventoryRules );
        _effect = Register( "StyleInventoryEffect", new ListBox(), FormattingText.StyleInventoryEffect );
        _note = Register( "StyleInventoryNote", WrappedText( "" ) );
        _openRule = ActionButton( "StyleInventoryOpenRule",
            FormattingText.StyleInventoryOpenRule,
            () =>
        {
            if ( ( _rules.SelectedItem as DialogOption<StyleClassRule> )?.Value is { } rule )
            {
                Close( new StyleInventoryChoice( rule.Resource, rule.Offset ) );
            }
        } );
        _goToUse = ActionButton( "StyleInventoryGoToUse",
            FormattingText.StyleInventoryGoToUse,
            () =>
        {
            if ( _shownEffect?.Use is { } use )
            {
                Close( new StyleInventoryChoice( use.Path, use.SourceOffset, use.BlockIndex ) );
            }
        } );
        var close = ActionButton( "StyleInventoryClose", UiText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;
        var details = new Grid
        {
            RowDefinitions = new( "*,Auto,*" ),
            Classes = { StudioClasses.StyleInventoryDetails },
            Children = { _rules, _note, _effect }
        };
        Grid.SetRow( _note, 1 );
        Grid.SetRow( _effect, 2 );
        var body = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "StyleInventory.Columns" ),
            Classes = { StudioClasses.StyleInventory },
            Children = { _classes, details }
        };
        Grid.SetColumn( details, 1 );
        Content = ChoiceForm( [ DialogTitle( FormattingText.StyleInventoryTitle ), WrappedText( FormattingText.StyleInventoryHelp ) ], body, close, _openRule, _goToUse );
        _classes.SelectionChanged += ( _, _ ) => ShowClass();
        _rules.SelectionChanged += ( _, _ ) => _openRule.IsEnabled = _rules.SelectedItem is not null;
        _classes.SelectedIndex = request.Classes.IsEmpty ? - 1 : Math.Max( 0, request.Classes.ToList().FindIndex( entry => entry.ClassName == request.SelectedClass ) );
        ShowClass();
    }

    private static string Row( StyleClassEntry entry ) => UiText.Format( FormattingText.StyleInventoryRow, Origin( entry.Origin ), entry.ClassName, entry.Uses, entry.Documents.Length );

    private static string Origin( StyleClassOrigin origin ) => origin switch
    {
        StyleClassOrigin.Named => FormattingText.StyleOriginNamed,
        StyleClassOrigin.Generated => FormattingText.StyleOriginGenerated,
        StyleClassOrigin.Author => FormattingText.StyleOriginAuthor,
        _ => FormattingText.StyleOriginUndefined
    };

    private static string Rule( StyleClassRule rule )
    {
        var place = rule.Condition is { } condition
            ? UiText.Format( FormattingText.StyleInventoryRuleConditional, rule.Selector, rule.Resource, rule.Line, condition )
            : UiText.Format( FormattingText.StyleInventoryRule, rule.Selector, rule.Resource, rule.Line );
        return place + "\n" + string.Join( " ", rule.Declarations.Select( declaration => declaration.Property + ": " + declaration.Value + ( declaration.Important ? " !important;" : ";" ) ) );
    }

    private static string Property( CssPropertyInspection property )
    {
        var value = UiText.Format( UiText.CssPropertyComputed, property.Property, property.Computed );
        var source = property.InheritedFrom is { } ancestor ? UiText.Format( UiText.CssPropertyInherited, property.Specified, ancestor ) : UiText.Format( UiText.CssPropertySpecified, property.Specified );
        var winner = property.Declarations.FirstOrDefault( declaration => declaration.Applied );
        return winner is null ? value + " · " + source : UiText.Format( FormattingText.StyleInventoryProperty, value, source, winner.Selector, winner.Origin, winner.Line );
    }

    /// <summary>Shows the chosen class: its rules, and its effect at its first use or why there is none.</summary>
    private void ShowClass()
    {
        var entry = ( _classes.SelectedItem as DialogOption<StyleClassEntry> )?.Value;
        _rules.ItemsSource = entry?.Rules.Select( rule => new DialogOption<StyleClassRule>( rule, Rule( rule ) ) ).ToArray() ?? [];
        _rules.SelectedIndex = entry is { Rules.Length: > 0 } ? 0 : - 1;
        _openRule.IsEnabled = _rules.SelectedItem is not null;
        _shownEffect = entry is { Uses: > 0 } ? _request.Effect( entry.ClassName ) : null;
        _effect.ItemsSource = _shownEffect?.Properties.Select( Property ).ToArray() ?? [];
        _goToUse.IsEnabled = _shownEffect is not null;
        _note.Text = entry switch
        {
            null => FormattingText.StyleInventoryEmpty,
            _ when _shownEffect is { Use: var use } => UiText.Format( FormattingText.StyleInventoryEffectAt, UiText.Format( FormattingText.StyleUseRow, use.Path, use.BlockIndex + 1, use.Tag, use.Excerpt ) )
                + ( entry.Rules.IsEmpty ? " " + FormattingText.StyleInventoryNoRules : "" ),
            { Rules.IsEmpty: true } => FormattingText.StyleInventoryNoRules,
            _ => FormattingText.StyleInventoryNoUse
        };
        Describe( _note, _note.Text );
    }
}
