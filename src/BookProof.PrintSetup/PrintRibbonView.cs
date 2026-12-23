namespace Vipl.BookProof.PrintSetup;

/// <summary>Renders the print layout with the host's button styles and shortcut descriptions.</summary>
public sealed class PrintRibbonView( Func<PrintProfileEditor> editor,
    Action<string, Control> track,
    Func<PrintRibbonCommand, Button> large,
    Func<PrintRibbonCommand, Button> small,
    Func<PrintRibbonCommand, Button> icon,
    Action<string, PaperCatalogStart> openPaperCatalog,
    Action<PrintSettingCategory, string?> reveal,
    Func<string, string, bool?, string> describe )
{
    public IReadOnlyDictionary<string, PrintRibbonCommand> Commands { get; } =
        PrintRibbonCommands.Create().ToDictionary( command => command.Id, StringComparer.Ordinal );

    private PrintRibbonFields Fields => field ??= new( editor, ( id, control ) =>
    {
        track( id, control );
        DescribeControl( Commands[ id ], control );
    }, reveal );

    public Control Create( PrintRibbonPlacement placement )
    {
        var command = Commands[ placement.Command ];
        if ( placement.Size == PrintRibbonSize.Field )
            return Fields.Create( command );
        if ( MenuOf( command ) is { } menu )
            return MenuButton( command, menu );

        var button = placement.Size switch
        {
            PrintRibbonSize.Large => large( command ),
            PrintRibbonSize.Small => small( command ),
            _ => icon( command )
        };
        DescribeControl( command, button );
        return button;
    }

    /// <summary>
    /// The menu a setting's command opens in the ribbon, as in V17: the margin presets (#416) and the paper sizes (#415), or
    /// null for a command that is a plain button.
    /// </summary>
    private Flyout? MenuOf( PrintRibbonCommand command ) => command.Binding.Setting?.Kind switch
    {
        PrintSettingKind.Margins => new PrintMarginGallery( editor, small( command with
        {
            ShortLabel = PrintSetupText.PrintMarginCustomCommand
        } ) ).Flyout,
        PrintSettingKind.Paper => new PrintPaperGallery( editor, command, openPaperCatalog ).Flyout,
        _ => null
    };

    /// <summary>
    /// A button that opens a menu of choices. The command itself, which the command search and the margin menu's last line
    /// run, reveals the setting in the inspector. A split button is not a command button, so the host does not also run the
    /// command when it is clicked.
    /// </summary>
    private SplitButton MenuButton( PrintRibbonCommand command, Flyout menu )
    {
        var button = new SplitButton
        {
            Tag = command.Id,
            Content = Column( Glyph( command.Icon ), Text( command.Label ) ),
            Flyout = menu,
            Classes = { StudioClasses.RibbonLarge, StudioClasses.PrintMenu }
        };
        button.Click += ( _, _ ) => menu.ShowAt( button );
        track( command.Id, button );
        DescribeControl( command, button );
        return button;
    }

    public Button Decorate( string id, Button button )
    {
        if ( Commands.TryGetValue( id, out var command ) )
        {
            DescribeControl( command, button );
        }
        return button;
    }

    public void RefreshFields( IReadOnlyDictionary<string, List<Control>> controls ) => Fields.Refresh( Commands.Values, controls );

    public void Refresh( PrintWorkspace workspace, IReadOnlyDictionary<string, List<Control>> controls, Action<string, bool?, string?> showToggle )
    {
        foreach ( var command in Commands.Values.Where( command => command.Checkable ) )
        {
            var state = workspace.CommandState( command );
            showToggle( command.Id, state, SettingTip( command, state ) );
        }
        RefreshFields( controls );
    }

    private void DescribeControl( PrintRibbonCommand command, Control control )
    {
        Describe( control, command.Title );
        ToolTip.SetTip( control, command.Waiting ?? SettingTip( command, null ) ?? describe( command.Id, command.Title, null ) );
        ToolTip.SetShowOnDisabled( control, true );
    }

    // #442 and #443. A stored setting that the engine ignores must disclose its effect even after a toggle.
    private string? SettingTip( PrintRibbonCommand command, bool? state )
    {
        if ( command.Waiting is not null || command.Binding.Setting is not { } definition || PrintSettingText.Effect( definition ) is not { } effect )
            return null;
        return ControlsText.Format( ControlsText.TwoPartDetail, describe( command.Id, command.Title, state ), effect );
    }
}
