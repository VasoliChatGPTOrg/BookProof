namespace Vipl.BookProof.Findings;

/// <summary>The current validation summary in the Problems panel, inspector and status fields.</summary>
public sealed class ValidationPanel
{
    private const int ScopeInset = 8;

    public TextBlock Scope { get; }
    private TextBlock Summary { get; }
    public Expander Inspector { get; }

    public ValidationPanel( INameScope names )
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
    }

    public void Show( ValidationPresentation status, TextBlock statusText, TextBlock counter )
    {
        ApplyValidationLabel( Scope, status.Detail, status.Stale );
        ApplyValidationLabel( Summary, status.Summary, status.Stale );
        ApplyValidationLabel( statusText, status.Global, status.Stale );
        ApplyValidationLabel( counter, status.Global, status.Stale );
    }

    private static void ApplyValidationLabel( TextBlock label, string text, bool stale )
    {
        label.Text = text;
        Describe( label, text );
        label.Classes.Set( StudioClasses.ValidationStale, stale );
    }
}
