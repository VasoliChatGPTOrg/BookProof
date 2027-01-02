using System.Collections.Immutable;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

public sealed record ProjectLifecycleActions( Func<ReviewProject, Task> Present,
    Func<ReviewProject, Task<string?>> ChoosePath,
    Func<string, Task> Save,
    Func<string, Task> SaveCopy,
    Func<string, Task> Load,
    Func<string?> SaveUnavailable,
    Func<string, Task> Properties,
    string PdfCaption,
    Func<string?> PdfPath );

/// <summary>Project menu operations bind each asynchronous choice to the session that opened it.</summary>
public sealed class ProjectLifecycleCommands( Func<EditingSession> current, Func<string?> path, Func<EditingSession, bool> canReplace, Func<Task<bool>> confirm )
{
    internal const string Create = "new-project";
    internal const string Close = "close-project";
    internal const string SaveAs = "save-project-as";
    internal const string SaveCopy = "save-project-copy";
    internal const string Revert = "revert-project";
    internal const string Properties = "project-properties";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Create, nameof( ShellText.NewProject ), "plus" ),
        ( Close, nameof( ShellText.CloseProject ), "close" ),
        ( SaveAs, nameof( ShellText.SaveProjectAs ), "save" ),
        ( SaveCopy, nameof( ShellText.SaveProjectCopy ), "save" ),
        ( Revert, nameof( ShellText.RevertProject ), "restore" ),
        ( Properties, nameof( ShellText.ProjectProperties ), "metadata" )
    ];

    public void Register<T>( CommandRegistry<T> router, ProjectLifecycleActions actions ) where T : ICommandDeclaration
    {
        router.Register( Create, () => ResetAsync( actions ) );
        router.Register( Close, () => ResetAsync( actions ), NoProject );
        router.Register( SaveAs, () => SaveAsAsync( actions, actions.Save ), actions.SaveUnavailable );
        router.Register( SaveCopy, () => SaveAsAsync( actions, actions.SaveCopy ), actions.SaveUnavailable );
        router.Register( Revert, () => RevertAsync( actions ), () => path() is null ? ShellText.NoSavedProject : null );
        router.Register( Properties, () => actions.Properties( DescribeProject( actions.PdfCaption, actions.PdfPath() ) ), NoProject );
    }

    private string? NoProject()
    {
        var project = current().Project;
        return project.After is not null || project.Before is not null || !project.PdfContent.IsDefault ? null : ControlsText.NoBookSelected;
    }

    private async Task SaveAsAsync( ProjectLifecycleActions actions, Func<string, Task> write )
    {
        var session = current();
        if ( await actions.ChoosePath( session.Project ) is { } destination && canReplace( session ) )
        {
            await write( destination );
        }
    }

    private async Task RevertAsync( ProjectLifecycleActions actions )
    {
        var session = current();
        if ( path() is { } saved && await confirm() && canReplace( session ) && path() == saved )
        {
            await actions.Load( saved );
        }
    }

    private async Task ResetAsync( ProjectLifecycleActions actions )
    {
        var session = current();
        if ( !await confirm() || !canReplace( session ) )
            return;
        await actions.Present( new()
        {
            Workspace =
            {
                Mode = WorkMode.Edit,
                RibbonTab = StudioRibbonTab.Home
            }
        } );
    }

    private string DescribeProject( string pdfCaption, string? pdfPath )
    {
        var project = current().Project;
        var fields = new[]
        {
            ( ShellText.Project, path() ?? ShellText.UnsavedProject ),
            ( ControlsText.Original, project.Before?.SourcePath ?? project.Before?.Name ),
            ( ControlsText.Revision, project.After?.SourcePath ?? project.After?.Name ),
            ( pdfCaption, pdfPath ?? project.PdfName )
        };
        return string.Join( Environment.NewLine,
            fields.Where( field => field.Item2 is not null ).Select( field => ControlsText.Format( ShellText.SettingsChoice, field.Item1, field.Item2 ) ) );
    }
}
