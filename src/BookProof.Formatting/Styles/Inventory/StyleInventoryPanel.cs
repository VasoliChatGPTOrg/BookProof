using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting;

/// <summary>What the Classes pane needs from the workspace that hosts it.</summary>
public interface IStyleInventoryHost : IPaneHost
{
    EditingSession Session { get; }
}

/// <summary>
/// The Classes pane (#466, #599): every class of the revision with where it comes from and how often it is used, the rules
/// that name the chosen one and what it does at its first use. While it is shown it follows valid drafts, Undo and a new book.
/// A rule or a use opens in the editor. The pane changes nothing itself: a definition is edited by the commands of the style
/// library, each of them one undoable step.
/// </summary>
public sealed class StyleInventoryPanel : DockedPane, IDisposable
{
    /// <summary>A class as the list shows it. It holds only its text, so an edit that changes no row leaves the list as it is.</summary>
    private sealed record ClassRow( string ClassName, string Name, string Details )
    {
        public override string ToString() => Name + " · " + Details;
    }

    private readonly IStyleInventoryHost _host;
    private readonly StyleLibraryWorkflows _library;
    // Session: reset by Reset.
    private readonly LatestOperation _reading = new();
    // Session: reset by Reset.
    private readonly LatestOperation _effectReading = new();
    private readonly TextBlock _note;
    private readonly ListBox _classes;
    private readonly StackPanel _details;
    private readonly Button _goToUse;
    private readonly Button _findInstances;
    private readonly Button _modify;
    private readonly ListBox _rules;
    private readonly TextBlock _noRules;
    private readonly Button _openRule;
    private readonly TextBlock _use;
    private readonly ListBox _effect;

    private string? _wantedStyle;
    private StyleInventory? _inventory;
    private StyleClassEntry? _chosen;

    /// <summary>The effect the pane shows, with the inventory whose sources hold its place.</summary>
    private ( StyleInventory Inventory, StyleClassEffect Effect )? _shownEffect;

    public StyleInventoryPanel( IStyleInventoryHost host, StyleLibraryWorkflows library, INameScope names ) : base( host, names, "StudioStyleInventory" )
    {
        ArgumentNullException.ThrowIfNull( library );
        _host = host;
        _library = library;
        _note = Named( "Note", Muted( FormattingText.StyleInventoryReading ) );
        _goToUse = Action( "GoToUse", FormattingText.StyleInventoryGoToUse, GoToUse );
        _findInstances = Action( "FindInstances", FormattingText.StyleInventoryFindInstances, () => Start( ForStyle( StyleCommands.InstancesPrefix ) ) );
        _modify = Action( "Modify", FormattingText.StyleInventoryModify, () => Start( ForStyle( StyleCommands.ModifyPrefix ) ) );
        _openRule = Action( "OpenRule", FormattingText.StyleInventoryOpenRule, OpenRule );
        _classes = Rows<ClassRow>( "Classes",
            StudioLayout.Number( "StyleInventory.ClassesHeight" ),
            FormattingText.StyleInventoryClasses,
            ShowChosenClass,
            GoToUse,
            row => new StackPanel
            {
                Children =
                {
                    ChromeText( row.Name, StudioClasses.Strong ), Muted( row.Details )
                }
            } );
        Describe( _classes, FormattingText.StyleInventoryClasses, FormattingText.StyleInventoryHelp );
        _classes.ContextMenu = StyleMenu();
        _rules = Rows<ViewChoice<StyleClassRule>>( "Rules", StudioLayout.Number( "StyleInventory.RulesHeight" ), FormattingText.StyleInventoryRules, ShowAvailability, OpenRule, rule => WrappedText( rule.Caption ) );
        _noRules = Named( "NoRules", Muted( FormattingText.StyleInventoryNoRules ) );
        _use = Named( "Use", Muted( "" ) );
        _effect = Rows<string>( "Effect", StudioLayout.Number( "StyleInventory.EffectHeight" ), FormattingText.StyleInventoryEffect, null, null, WrappedText );
        _details = new()
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                Wrap( _goToUse, _findInstances, _modify ),
                Heading( FormattingText.StyleInventoryRules ),
                _noRules,
                _rules,
                Wrap( _openRule ),
                Heading( FormattingText.StyleInventoryEffect ),
                _use,
                _effect
            }
        };
        Content.Children.AddRange( [ _note, _classes, _details ] );
        ShowClasses( FormattingText.StyleInventoryReading );
    }

    protected override object Source => ( _host.Session, _host.Session.Project.After, _host.Session.ChangeVersion );

    /// <summary>Chooses the class of a style of the book as soon as the classes are read.</summary>
    public void Choose( string styleId )
    {
        _wantedStyle = styleId;
        ReadAgain();
    }

    /// <summary>Lets go of a replaced book, so none of its classes and places is offered while those of the next one are read.</summary>
    public void Reset()
    {
        _reading.Cancel();
        _effectReading.Cancel();
        _inventory = null;
        ShowClasses( FormattingText.StyleInventoryReading );
        ReadAgain();
    }

    protected override Task ReadAsync() => _reading.RunAsync( ReadClassesAsync );

    private async Task ReadClassesAsync( LatestOperation.Ticket ticket )
    {
        if ( _inventory is not null && _wantedStyle is null )
        {
            await _host.WaitForPauseAsync( ticket.Token );
        }

        if ( _host.Session.Project.After is not { } book )
        {
            _inventory = null;
            ShowClasses( ControlsText.OpenARevisionEPUBFirst );
            return;
        }

        var sources = new StyleSources( _host.Session, book );
        var previous = _inventory;
        var inventory = await Task.Run( () => StyleInventory.Read( sources, previous, ticket.Token ), ticket.Token );
        if ( ticket.IsCurrent )
        {
            _inventory = inventory;
            ShowClasses( FormattingText.StyleInventoryEmpty );
        }
    }

    /// <summary>
    /// Lists the classes that were read, or says why there are none. The chosen class stays chosen; when it is gone, the one
    /// that took its place is.
    /// </summary>
    private void ShowClasses( string withoutClasses )
    {
        var classes = _inventory?.Classes ?? [];
        var chosen = ( _wantedStyle is { } wanted ? classes.FirstOrDefault( entry => entry.Style?.Id == wanted )?.ClassName : null ) ?? _chosen?.ClassName;
        _wantedStyle = _inventory is null ? _wantedStyle : null;
        ClassRow[] rows = [ .. classes.Select( Row ) ];
        var index = Array.FindIndex( rows, row => row.ClassName == chosen );
        Show( _classes, rows, index >= 0 ? index : Math.Max( 0, _classes.SelectedIndex ) );
        _note.Text = withoutClasses;
        _note.IsVisible = rows.Length == 0;
        _classes.IsVisible = rows.Length > 0;
        ShowChosenClass();
    }

    /// <summary>Shows the rules of the chosen class at once, and its effect as soon as the cascade at its first use is read.</summary>
    private void ShowChosenClass()
    {
        var entry = _classes.SelectedItem is ClassRow row ? _inventory?.Classes.FirstOrDefault( candidate => candidate.ClassName == row.ClassName ) : null;
        var same = entry is not null && entry.ClassName == _chosen?.ClassName;
        _chosen = entry;
        _details.IsVisible = entry is not null;
        _rules.IsVisible = entry is { Rules.IsEmpty: false };
        _noRules.IsVisible = entry is { Rules.IsEmpty: true };
        ViewChoice<StyleClassRule>[] rules = [ .. entry?.Rules.Select( rule => new ViewChoice<StyleClassRule>( rule, Caption( rule ) ) ) ?? [] ];
        Show( _rules, rules, same ? Math.Max( 0, _rules.SelectedIndex ) : 0 );
        if ( !same )
        {
            ShowEffect( null, "" );
        }

        ShowAvailability();
        if ( _inventory is { } inventory && entry is not null )
        {
            _host.Events.Start( () => _effectReading.RunAsync( ticket => ReadEffectAsync( inventory, entry, ticket ) ) );
        }
    }

    private async Task ReadEffectAsync( StyleInventory inventory, StyleClassEntry entry, LatestOperation.Ticket ticket )
    {
        var effect = await Task.Run( () => inventory.Effect( entry ), ticket.Token );
        if ( ticket.IsCurrent )
        {
            ShowEffect( effect is null ? null : ( inventory, effect ), effect?.Use.Caption ?? FormattingText.StyleInventoryNoUse );
        }
    }

    private void ShowEffect( ( StyleInventory Inventory, StyleClassEffect Effect )? shown, string use )
    {
        _shownEffect = shown;
        _use.Text = use;
        string[] properties = [ .. shown?.Effect.Properties.Select( Caption ) ?? [] ];
        Show( _effect, properties, _effect.SelectedIndex );
        _effect.IsVisible = properties.Length > 0;
        ShowAvailability();
    }

    protected override void Follow() => ShowAvailability();

    private void ShowAvailability()
    {
        _goToUse.IsEnabled = _shownEffect is not null;
        _openRule.IsEnabled = _rules.SelectedItem is not null;
        OfferForStyle( _findInstances, StyleCommands.InstancesPrefix, FormattingText.StyleInventoryFindInstances );
        OfferForStyle( _modify, StyleCommands.ModifyPrefix, FormattingText.StyleInventoryModify );
        return;

        void OfferForStyle( Button button, string prefix, string label )
        {
            Offer( button, ForStyle( prefix ) );
            Describe( button, label, _chosen is { Style: null } ? FormattingText.StyleInventoryNoStyle : label );
        }
    }

    private string? ForStyle( string prefix ) => _chosen?.Style is { } style ? prefix + style.Id : null;

    private void GoToUse()
    {
        if ( _shownEffect is var ( inventory, effect ) )
        {
            Open( inventory, effect.Use.Location );
        }
    }

    private void OpenRule()
    {
        if ( _inventory is { } inventory && _rules.SelectedItem is ViewChoice<StyleClassRule> { Value: var rule } )
        {
            Open( inventory, new( BookSide.Revision, rule.Resource )
            {
                SourceOffset = rule.Offset
            } );
        }
    }

    private void Open( StyleInventory inventory, DocumentLocation location ) => _host.Events.Start( () => _library.OpenAsync( inventory.Sources, location,
        ControlsText.Format( FormattingText.StyleInventoryOpened, location.Path ), ControlsText.Format( FormattingText.StyleInventoryPlaceChanged, location.Path ) ) );

    /// <summary>What the style galleries offer for a style, here for the style of the chosen class.</summary>
    private ContextMenu StyleMenu()
    {
        var menu = new ContextMenu();
        menu.Opening += ( _, args ) =>
        {
            menu.Items.Clear();
            if ( _chosen?.Style is not { } style )
            {
                args.Cancel = true;
                return;
            }

            foreach ( var ( command, title ) in FormattingGallery.StyleActions( style ) )
            {
                var item = new MenuItem
                {
                    Header = title,
                    IsEnabled = _host.Available( command )
                };
                item.Click += ( _, _ ) => _host.StartCommand( command );
                menu.Items.Add( item );
            }
        };
        return menu;
    }

    /// <summary>A style of the catalog shows its name, any other class its selector.</summary>
    private static ClassRow Row( StyleClassEntry entry ) => new( entry.ClassName,
        entry is { Origin: StyleClassOrigin.Named or StyleClassOrigin.BuiltIn, Style: { } style } ? BookStyles.DisplayName( style ) : "." + entry.ClassName,
        ControlsText.Format( FormattingText.StyleInventoryRow, Caption( entry.Origin ), entry.Uses, entry.Documents.Length ) );

    private static string Caption( StyleClassOrigin origin ) => origin switch
    {
        StyleClassOrigin.Named => FormattingText.StyleOriginNamed,
        StyleClassOrigin.BuiltIn => FormattingText.StyleOriginBuiltIn,
        StyleClassOrigin.Author => FormattingText.StyleOriginAuthor,
        StyleClassOrigin.Generated => FormattingText.StyleOriginGenerated,
        _ => FormattingText.StyleOriginUndefined
    };

    private static string Caption( StyleClassRule rule )
    {
        var place = rule.Condition is { } condition
            ? ControlsText.Format( FormattingText.StyleInventoryRuleConditional, rule.Selector, rule.Resource, rule.Line, condition )
            : ControlsText.Format( FormattingText.StyleInventoryRule, rule.Selector, rule.Resource, rule.Line );
        return place + "\n" + string.Join( " ", rule.Declarations.Select( declaration => declaration.Property + ": " + declaration.Value + ( declaration.Important ? " !important;" : ";" ) ) );
    }

    private static string Caption( CssPropertyInspection property )
    {
        var value = ControlsText.Format( FormattingText.CssPropertyComputed, property.Property, property.Computed );
        var source = property.InheritedFrom is { } ancestor ? ControlsText.Format( FormattingText.CssPropertyInherited, property.Specified, ancestor ) : ControlsText.Format( FormattingText.CssPropertySpecified, property.Specified );
        var winner = property.Declarations.FirstOrDefault( declaration => declaration.Applied );
        return winner is null ? value + " · " + source : ControlsText.Format( FormattingText.StyleInventoryProperty, value, source, winner.Selector, winner.Origin, winner.Line );
    }

    public void Dispose()
    {
        _reading.Dispose();
        _effectReading.Dispose();
    }
}
