using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The inspector's list of what a profile keeps without applying: values this version refuses, settings it does not
/// support and fields a newer application wrote. Issue #444 (findings in the inspector): each finding names its place in
/// the file and what it means here; selecting a refused value shows its field, and Enter or a double click moves the focus there. The list
/// is hidden while there is none.
/// </summary>
public sealed class PrintProfileFindings
{
    private readonly TextBlock _heading = Heading( "" );
    private readonly Action<PrintSettingDefinition, bool> _reveal;
    private readonly SuppressionScope _showing = new();

    /// <param name="names">The name scope the findings list registers in.</param>
    /// <param name="reveal">Shows a setting's field in the inspector, and moves the focus to it when the flag is set.</param>
    internal PrintProfileFindings( INameScope names, Action<PrintSettingDefinition, bool> reveal )
    {
        _reveal = reveal;
        List = RegisterControl( names,
            "StudioPrintSettingsFindingsList",
            new ListBox
            {
                Classes = { StudioClasses.PrintSettingsFindingsList },
                ItemTemplate = new FuncDataTemplate<ViewChoice<PrintProfileFinding>?>( ( row, _ ) => Line( row?.Caption ?? "" ) )
            } );
        List.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showing.Suppressed && Selected?.Setting is { } setting )
            {
                _reveal( setting, false );
            }
        };
        List.AddHandler( InputElement.KeyDownEvent, ListKeyDown, RoutingStrategies.Tunnel );
        List.DoubleTapped += ( _, _ ) =>
        {
            if ( Selected?.Setting is { } setting )
            {
                _reveal( setting, true );
            }
        };
        var explained = WrappedText( PrintSetupText.PrintSettingsFindingsExplained );
        explained.Classes.Add( StudioClasses.Muted );
        Root = RegisterControl( names, "StudioPrintSettingsFindings", new StackPanel
        {
            Classes = { StudioClasses.PrintSettingsFindings },
            Children = { _heading, explained, List },
            IsVisible = false
        } );
    }

    public StackPanel Root { get; }

    /// <summary>The findings, one item each, in the order the file writes their fields.</summary>
    public ListBox List { get; }

    /// <summary>The findings listed now.</summary>
    public IReadOnlyList<PrintProfileFinding> Shown => Rows.Select( row => row.Value ).ToArray();

    /// <summary>What each listed finding says, as the list and assistive technology read it.</summary>
    public IReadOnlyList<string> Captions => Rows.Select( row => row.Caption ).ToArray();

    private ViewChoice<PrintProfileFinding>[] Rows => List.ItemsSource as ViewChoice<PrintProfileFinding>[] ?? [];

    private PrintProfileFinding? Selected => ( List.SelectedItem as ViewChoice<PrintProfileFinding> )?.Value;

    /// <summary>Lists the profile's findings; the same findings stay listed as they are, so a selection survives the field it revealed.</summary>
    public void Show( PrintProfile profile )
    {
        var findings = PrintProfileFile.Findings( profile );
        Root.IsVisible = findings.Length > 0;
        if ( Shown.SequenceEqual( findings ) )
            return;
        using ( _showing.Enter() )
        {
            _heading.Text = ControlsText.Format( PrintSetupText.PrintSettingsFindingsHeading, findings.Length );
            AutomationProperties.SetName( Root, _heading.Text );
            AutomationProperties.SetName( List, _heading.Text );
            using ListFocus keyboard = new( List );
            List.ItemsSource = findings.Select( finding => new ViewChoice<PrintProfileFinding>( finding, Caption( finding ) ) ).ToArray();
        }
    }

    /// <summary>
    /// What a finding means here, with its place in the file: a refused value names its setting and the value as written,
    /// and says that the field inherits; a field this version does not know is kept unchanged.
    /// </summary>
    private static string Caption( PrintProfileFinding finding ) => finding switch
    {
        { Kind: PrintProfileFindingKind.RefusedEmbeddedCover } => PrintModelText.PrintProfileEmbeddedCoverNotValid,
        { Setting: { } setting } => ControlsText.Format( PrintSetupText.PrintSettingsFindingRefusedValue, PrintSettingText.Label( setting ), finding.Path, PrintSettingText.WrittenValue( finding.WrittenValue ) ),
        { Kind: PrintProfileFindingKind.UnsupportedSetting } => ControlsText.Format( PrintSetupText.PrintSettingsFindingUnsupportedSetting, finding.Path ),
        _ => ControlsText.Format( PrintSetupText.PrintSettingsUnsupportedField, finding.Path )
    };

    /// <summary>Enter moves the focus from the list to the field of the selected refused value.</summary>
    private void ListKeyDown( object? sender, KeyEventArgs e )
    {
        if ( e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || Selected?.Setting is not { } setting )
            return;
        e.Handled = true;
        _reveal( setting, true );
    }

    private static TextBlock Line( string caption )
    {
        var line = WrappedText( caption );
        AutomationProperties.SetName( line, caption );
        return line;
    }
}
