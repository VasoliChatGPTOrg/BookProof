namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string ValidationStaleClass = "studio-validation-stale";
    private const int ValidationScopeInset = 8;
    private readonly ReviewAnalysis _analysis;
    private TextBlock _validationScope = null!;
    private TextBlock _inspectorValidation = null!;

    private string ValidationProfileKey() => Session.Project.Profile.ToJson();

    private void RenderValidationState()
    {
        _problems.Show( _analysis.Validation, Session.Project.After is not null );
        UpdateValidationStatus();
        if ( _analysis.Validation.Version != ValidationCheck.UnvalidatedVersion && !_analysis.StateFor( Session ).IsStale )
        {
            Announcer.Announce( AnnouncementTopic.Validation, _globalValidationText.Text ?? "" );
        }
    }

    private void UpdateValidationStatus()
    {
        UpdateSourceDiagnostics();
        var status = ValidationStatusText.Describe( _analysis.StateFor( Session ), CurrentDraftReview );
        ApplyValidationLabel( _validationScope, status.Detail, status.Stale );
        ApplyValidationLabel( _inspectorValidation, status.Summary, status.Stale );
        ApplyValidationLabel( _globalValidationText, status.Global, status.Stale );
        Describe( ValidationStatus, UiText.Format( UiText.ValidationStatusName, status.Global ), status.Help );
    }

    private static void ApplyValidationLabel( TextBlock label, string text, bool stale )
    {
        label.Text = text;
        Describe( label, text );
        label.Classes.Set( ValidationStaleClass, stale );
    }

    private TextBlock BuildValidationScope() => _validationScope = Named( "StudioValidationScope", new TextBlock
    {
        Text = UiText.NoRevisionValidated,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness( ValidationScopeInset ),
        Classes = { "studio-muted" }
    } );

    private Control BuildValidationInspector() => new Expander
    {
        Header = UiText.Validation,
        IsExpanded = true,
        Content = _inspectorValidation = Named( "StudioInspectorValidation", new TextBlock
        {
            Text = UiText.OpenARevisionToValidateIt,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        } )
    };
}
