using Avalonia.Automation;

namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>
/// The inspector's list of the fields a profile keeps without supporting, such as those a newer application wrote. Each
/// is named by its place in the file and said to have no effect here; the list is hidden while there is none.
/// </summary>
internal sealed class PrintProfileFindings
{
    private readonly TextBlock _heading = Heading( "" );
    private readonly StackPanel _paths = new()
    {
        Classes = { "studio-print-settings-findings-list" }
    };

    internal PrintProfileFindings( INameScope names )
    {
        var explained = WrappedText( UiText.PrintSettingsUnsupportedExplained );
        explained.Classes.Add( "studio-muted" );
        Root = RegisterControl( names, "StudioPrintSettingsFindings", new StackPanel
        {
            Classes = { "studio-print-settings-findings" },
            Children = { _heading, explained, _paths },
            IsVisible = false
        } );
    }

    internal StackPanel Root { get; }

    /// <summary>The places of the listed fields, in the order the file writes them.</summary>
    internal IReadOnlyList<string> Paths { get; private set; } = [];

    internal void Show( PrintProfile profile )
    {
        var findings = PrintProfileFile.Unsupported( profile );
        Paths = [ .. findings.Select( finding => finding.Path ) ];
        Root.IsVisible = findings.Length > 0;
        _heading.Text = UiText.Format( UiText.PrintSettingsUnsupportedHeading, findings.Length );
        AutomationProperties.SetName( Root, _heading.Text );
        _paths.Children.Clear();
        foreach ( var path in Paths )
        {
            var line = Text( path, "muted" );
            line.TextWrapping = TextWrapping.Wrap;
            AutomationProperties.SetName( line, UiText.Format( UiText.PrintSettingsUnsupportedField, path ) );
            _paths.Children.Add( line );
        }
    }
}
