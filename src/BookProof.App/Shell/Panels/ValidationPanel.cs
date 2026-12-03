using Avalonia.Automation;
using Avalonia.Controls.Templates;

namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>Owns validation summaries and the source diagnostic controls for one workspace.</summary>
internal sealed class ValidationPanel
{
    private const int ScopeInset = 8;

    internal TextBlock Scope { get; }
    internal TextBlock Summary { get; }
    internal Expander Inspector { get; }
    internal ListBox Diagnostics { get; }
    internal StackPanel SourceDiagnostics { get; }

    internal ValidationPanel( INameScope names )
    {
        Scope = RegisterControl( names, "StudioValidationScope", new TextBlock
        {
            Text = UiText.NoRevisionValidated,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness( ScopeInset ),
            Classes = { "studio-muted" }
        } );
        Summary = RegisterControl( names, "StudioInspectorValidation", new TextBlock
        {
            Text = UiText.OpenARevisionToValidateIt,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        } );
        Inspector = new Expander
        {
            Header = UiText.Validation,
            IsExpanded = true,
            Content = Summary
        };
        Diagnostics = RegisterControl( names, "StudioSourceDiagnostics", new ListBox
        {
            Classes = { "studio-source-diagnostics" },
            ItemTemplate = new FuncDataTemplate<SourceDiagnosticRow>( ( row, _ ) => DiagnosticText( row ) )
        } );
        AutomationProperties.SetName( Diagnostics, UiText.SourceSyntaxDiagnostics );
        SourceDiagnostics = RegisterControl( names, "StudioSourceDiagnosticsPanel", new StackPanel
        {
            IsVisible = false,
            Children =
            {
                new TextBlock
                {
                    Text = UiText.SourceSyntaxErrorsSelectToOpenTheExactRange, TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-source-diagnostics-heading" }
                }, Diagnostics
            }
        } );
    }

    private static TextBlock DiagnosticText( SourceDiagnosticRow? row )
    {
        if ( row is null )
            return new TextBlock();
        var text = new TextBlock
        {
            Text = row.ToString(),
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-source-diagnostic" }
        };
        AutomationProperties.SetName( text, row.ToString() );
        ToolTip.SetTip( text, row.ToString() );
        return text;
    }
}
