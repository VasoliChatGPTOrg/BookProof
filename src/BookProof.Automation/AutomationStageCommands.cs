using Vipl.BookProof.Preparation.Localization;

namespace Vipl.BookProof.Automation;

/// <summary>
/// Edits of the plan's stages, offered by the panel, the ribbon and the command palette alike (#709). The panel shows the plan,
/// so it also knows which stage is chosen.
/// </summary>
public sealed class AutomationStageCommands( Func<AutomationSession?> current, Func<int> chosen, Func<string?> revisionUnavailable, Func<string, string> text )
{
    public const string AddText = "automation-add-text";
    public const string AddCss = "automation-add-css";
    public const string AddHtml = "automation-add-html";
    public const string AddMove = "automation-add-move";
    public const string Edit = "automation-edit";
    public const string MoveUp = "automation-move-up";
    public const string MoveDown = "automation-move-down";
    public const string Toggle = "automation-toggle";
    public const string Remove = "automation-remove";
    public const string Cancel = "automation-cancel";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( AddText, "AutomationAddTextStage", "plus" ),
        ( AddCss, "AutomationAddCssStage", "stylesheet" ),
        ( AddHtml, "AutomationAddHtmlStage", "code" ),
        ( AddMove, "AutomationAddMoveStage", "indent" ),
        ( Edit, "AutomationEditStage", "edit" ),
        ( MoveUp, "TransformRuleMoveUp", "chevron-up" ),
        ( MoveDown, "TransformRuleMoveDown", "chevron-down" ),
        ( Toggle, "AutomationToggleStage", "eye" ),
        ( Remove, "AutomationRemoveStage", "trash" ),
        ( Cancel, "AutomationCancelRun", "close" )
    ];

    /// <summary>Register one atomic group on the shared router. Each invocation checks the plan as it stands.</summary>
    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<string, Task> run )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        foreach ( var command in Definitions )
        {
            // A dry run is a command too, and it holds the router until it ends or Cancel stops it.
            var mode = command.Id == Cancel ? CommandExecutionMode.Cancellation : CommandExecutionMode.Exclusive;
            router.Register( command.Id, () => run( command.Id ), mode, () => Unavailable( command.Id ) );
        }
    } );

    private string? Unavailable( string id )
    {
        if ( current() is not { } session )
            return text( "WorkspaceNotIncluded" );
        if ( id == Cancel )
            return session.CanCancel ? null : AutomationText.AutomationNotRunning;
        if ( session.Running )
            return AutomationText.AutomationDryRunRunning;

        return id switch
        {
            AddText or AddCss or AddHtml or AddMove => revisionUnavailable() ?? ( session.CanAddStage ? null
                : ErrorText.Format( PreparationText.AutomationPlanHasTooManyStages, AutomationPlan.MaximumStages ) ),
            _ => StageUnavailable( id, chosen(), session.Plan.Stages.Length )
        };
    }

    private string? StageUnavailable( string id, int stage, int count ) => id switch
    {
        _ when count == 0 => AutomationText.AutomationPlanEmpty,
        _ when stage < 0 || stage >= count => AutomationText.AutomationChooseStage,
        Edit => revisionUnavailable(),
        MoveUp when stage == 0 => AutomationText.AutomationStageCannotMove,
        MoveDown when stage == count - 1 => AutomationText.AutomationStageCannotMove,
        _ => null
    };
}
