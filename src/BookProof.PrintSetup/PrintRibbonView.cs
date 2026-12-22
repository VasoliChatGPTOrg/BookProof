namespace Vipl.BookProof.PrintSetup;

/// <summary>Renders the print layout with the host's button styles and shortcut descriptions.</summary>
public sealed class PrintRibbonView( Func<PrintProfileEditor> editor,
    Action<string, Control> track,
    Func<PrintRibbonCommand, Button> large,
    Func<PrintRibbonCommand, Button> small,
    Func<PrintRibbonCommand, Button> icon,
    Func<string, string, bool?, string> describe )
{
    public IReadOnlyDictionary<string, PrintRibbonCommand> Commands { get; } =
        PrintRibbonCommands.Create().ToDictionary( command => command.Id, StringComparer.Ordinal );

    private PrintRibbonFields Fields => field ??= new( editor, ( id, control ) =>
    {
        track( id, control );
        DescribeControl( Commands[ id ], control );
    } );

    public Control Create( PrintRibbonPlacement placement )
    {
        var command = Commands[ placement.Command ];
        if ( placement.Size == PrintRibbonSize.Field )
            return Fields.Create( command );
        if ( command.Binding.Key == PrintMargins.SettingKey )
            return MarginMenu( command );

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
    /// The Margins button opens its presets (#416), as the V17 margin menu does; the command itself, which the command search
    /// and the menu's Custom margins run, reveals the editable edges in the inspector. A split button is not a command
    /// button, so the host does not also run the command when it is clicked.
    /// </summary>
    private SplitButton MarginMenu( PrintRibbonCommand command )
    {
        var custom = small( command with
        {
            ShortLabel = PrintSetupText.PrintMarginCustomCommand
        } );
        var gallery = new PrintMarginGallery( editor, custom );
        var button = new SplitButton
        {
            Name = "PrintMarginsMenu",
            Tag = command.Id,
            Content = Column( Glyph( command.Icon ), Text( command.Label ) ),
            Flyout = gallery.Flyout,
            Classes = { StudioClasses.RibbonLarge }
        };
        button.Click += ( _, _ ) => gallery.Flyout.ShowAt( button );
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
