using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Vipl.BookProof.Findings.Localization;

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
            Text = FindingsText.NoRevisionValidated,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness( ScopeInset ),
            Classes = { StudioClasses.Muted }
        } );
        Summary = RegisterControl( names, "StudioInspectorValidation", new TextBlock
        {
            Text = FindingsText.OpenARevisionToValidateIt,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        Inspector = new Expander
        {
            Header = ControlsText.Validation,
            IsExpanded = true,
            Content = Summary
        };
        Diagnostics = RegisterControl( names, "StudioSourceDiagnostics", new ListBox
        {
            Classes = { StudioClasses.SourceDiagnostics },
            ItemTemplate = new FuncDataTemplate<SourceDiagnosticRow>( ( row, _ ) => DiagnosticText( row ) )
        } );
        AutomationProperties.SetName( Diagnostics, UiText.SourceSyntaxDiagnostics );
        SourceDiagnostics = RegisterControl( names,
            "StudioSourceDiagnosticsPanel",
            new StackPanel
            {
                IsVisible = false,
                Children =
                {
                    new TextBlock
                {
                    Text = UiText.SourceSyntaxErrorsSelectToOpenTheExactRange, TextWrapping = TextWrapping.Wrap,
                    Classes = { StudioClasses.SourceDiagnosticsHeading }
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
            Classes = { StudioClasses.SourceDiagnostic }
        };
        AutomationProperties.SetName( text, row.ToString() );
        ToolTip.SetTip( text, row.ToString() );
        return text;
    }
}
