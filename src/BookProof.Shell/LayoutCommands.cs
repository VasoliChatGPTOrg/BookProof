using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using LayoutEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Shell;

/// <summary>The same layout commands drive the picker, keyboard and command search in every edition.</summary>
public sealed class LayoutCommands( Func<ShellSession?> current, Func<string, string> text )
{
    private const string Edit = "layout-edit";
    private const string Compare = "layout-compare";
    private const string Pdf = "layout-pdf";
    public const string Save = "layout-save";
    public const string Reset = "layout-reset";
    private const string EditMode = "mode-edit";
    private const string CompareMode = "mode-compare";
    private const string TwoWay = "two-way";
    private const string ThreeWay = "three-way";

    public static ImmutableArray<LayoutEntry> Presets { get; } = [
        ( Edit, "LoadSavedEditWorkspaceLayout", "edit" ),
        ( Compare, "LoadSavedCompareWorkspaceLayout", "compare" ),
        ( Pdf, "LoadSavedPDF3WayWorkspaceLayout", "three-way" ),
        ( Save, "SaveCurrentWorkspaceLayoutInThisProject", "save" ),
        ( Reset, "ResetCurrentWorkspaceLayoutToDefaults", "reset-layout" )
    ];

    public static ImmutableArray<LayoutEntry> Editing { get; } = [
        ( EditMode, "EditMode", "edit" )
    ];

    public static ImmutableArray<LayoutEntry> Comparison { get; } = [
        ( CompareMode, "CompareMode", "compare" )
    ];

    public static ImmutableArray<LayoutEntry> TwoSources { get; } = [
        ( TwoWay, "TwoWayComparison", "compare" )
    ];

    public static ImmutableArray<LayoutEntry> ThreeSources { get; } = [
        ( ThreeWay, "ThreeWayPDFComparison", "three-way" )
    ];

    public void Register<T>( CommandRegistry<T> router, Func<string, Task> layout, Func<Task<bool>> ready, Func<WorkMode, Task> enter )
        where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            router.Register( Edit, () => layout( Edit ), () => Unavailable( Edit ) );
            router.Register( Compare, () => layout( Compare ), () => Unavailable( Compare ) );
            router.Register( Pdf, () => layout( Pdf ), () => Unavailable( Pdf ) );
            router.Register( Save, () => layout( Save ), () => Unavailable( Save ) );
            router.Register( Reset, () => layout( Reset ), () => Unavailable( Reset ) );
            router.Register( EditMode, () => enter( WorkMode.Edit ), () => Unavailable( EditMode ) );
            router.Register( CompareMode, StartComparisonAsync, () => Unavailable( CompareMode ) );
            router.Register( TwoWay, () => ShowSourcesAsync( false ), () => Unavailable( TwoWay ) );
            router.Register( ThreeWay, () => ShowSourcesAsync( true ), () => Unavailable( ThreeWay ) );
        } );
        return;

        async Task StartComparisonAsync()
        {
            if ( current()?.Editing is not { } session )
                return;
            var revision = session.Project.After;
            if ( await ready() && ReferenceEquals( session, current()?.Editing ) && ReferenceEquals( revision, session.Project.After ) )
            {
                await enter( WorkMode.Compare );
            }
        }

        Task ShowSourcesAsync( bool threeWay )
        {
            if ( current()?.Editing is not { } session )
                return Task.CompletedTask;
            session.Workspace.ThreeWay = threeWay;
            session.Workspace.OriginalReferenceHidden = false;
            return enter( WorkMode.Compare );
        }
    }

    private string? Unavailable( string command ) => current()?.Editing is { } session
        ? Refusal( session.Project, command, text ) : text( "WorkspaceNotIncluded" );

    public static string? Refusal( ReviewProject project, string command, Func<string, string> text )
    {
        return command switch
        {
            Edit when project.After is null => text( "OpenARevisionEPUBForTheEditLayout" ),
            EditMode when project.After is null => text( "OpenARevisionEPUBFirst" ),
            Pdf when !HasPdfLayout( project ) => text( "OpenOriginalRevisionAndPDFSourcesForThePDF" ),
            Compare or Save when project.Before is null && project.After is null => text( "OpenABookSourceBeforeUsingOrSavingA" ),
            _ => null
        };
    }

    public static bool HasPdfLayout( ReviewProject project ) => project.Before is not null && project.After is not null && !project.PdfContent.IsDefault;

    public static void Store( EditingSession session, WorkspaceLayoutKind kind, WorkspaceLayoutPreset preset )
    {
        session.Workspace.LayoutPresets[ kind ] = preset;
        session.Touch();
    }

    /// <summary>Reset displays the default while keeping the saved layout available for the next load.</summary>
    public static ( WorkspaceLayoutPreset Preset, bool Saved ) Select( WorkspaceState state, WorkspaceLayoutKind target, bool reset )
    {
        if ( !reset && state.LayoutPresets.TryGetValue( target, out var saved ) )
            return ( WorkspaceLayouts.Normalize( saved, target ), true );
        return ( WorkspaceLayouts.Default( target ), false );
    }
}
