namespace Vipl.BookProof.Automation;

/// <summary>Plan files travel independently of a book. Running or applying a plan requires the current revision.</summary>
public sealed class AutomationCommands( Func<AutomationSession?> current, Func<string?> revisionUnavailable, Func<bool> stageChosen, Func<string, string> text )
{
    public const string DryRun = "automation-dry-run";
    public const string Apply = "automation-apply";
    public const string Import = "automation-import";
    public const string Export = "automation-export";
    public const string Report = "automation-report";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( DryRun, "AutomationDryRun", "skip" ),
        ( Apply, "AutomationApply", "apply-next" ),
        ( Import, "AutomationImport", "download" ),
        ( Export, "AutomationExport", "upload" ),
        ( Report, "AutomationReport", "export-epub" )
    ];

    internal static string StageTitle( AutomationStageKind kind ) => kind switch
    {
        AutomationStageKind.Css => ControlsText.Css,
        AutomationStageKind.Html => AutomationText.AutomationKindHtml,
        AutomationStageKind.Move => AutomationText.AutomationKindMove,
        _ => ControlsText.Text
    };

    /// <summary>Register one atomic group on the shared router. Each invocation checks the active view.</summary>
    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<Task> dryRun, Func<Task> apply, Func<Task> import, Func<Task> export, Func<Task> report )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        router.Register( DryRun, dryRun, () => Unavailable( DryRun ) );
        router.Register( Apply, apply, () => Unavailable( Apply ) );
        // Changing a stage takes the place of a plan still being read (#648), so the read does not hold the router.
        router.Register( Import, import, CommandExecutionMode.Picker, () => Unavailable( Import ) );
        router.Register( Export, export, () => Unavailable( Export ) );
        router.Register( Report, report, () => Unavailable( Report ) );
    } );

    private string? Unavailable( string id )
    {
        if ( current() is not { } session )
            return text( "WorkspaceNotIncluded" );

        return id switch
        {
            DryRun or Apply when revisionUnavailable() is { } reason => reason,
            DryRun or Export when session.Plan.Stages.IsEmpty => text( "AutomationPlanEmpty" ),
            DryRun or Apply or Report when session.Running => text( "AutomationDryRunRunning" ),
            Apply when session.Preview is { } preview => preview.Refusal ?? ( stageChosen() ? null : text( "AutomationNoStageChosen" ) ),
            Apply => text( "AutomationDryRunFirst" ),
            Report when session.Preview is null => text( "AutomationDryRunFirst" ),
            _ => null
        };
    }
}
