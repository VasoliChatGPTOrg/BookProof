using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Review;

/// <summary>What the comparison commands ask of the window: its queue and dialogs, the file of a report and the view of the compared books.</summary>
public interface IComparisonToolsHost
{
    ReviewSession? Decisions { get; }
    bool Writing { get; }

    ReviewQueue Queue();

    Task ShowSourcesAsync( ImmutableArray<SourceFileComparison> files );

    Task ShowTypesAsync();

    Task<UniformComparison?> EditAsync( UniformComparison settings );

    /// <summary>True for the visible queue, false for the complete report, null for cancellation.</summary>
    Task<bool?> PreviewReportAsync( ReviewReportPreview preview );

    Task<string?> PickReportAsync();

    /// <summary>Writes the report and then shows <paramref name="written"/>.</summary>
    Task WriteReportAsync( ComparisonReviewReport report, string path, string written );

    /// <summary>Changes how the comparison is shown and shows it at the same reading positions.</summary>
    Task ChangeViewAsync( Action<WorkspaceState> change );

    /// <summary>Forgets the shared width and scale of the compared texts.</summary>
    void ResetUniformLayout();

    void Report( string message );
}

/// <summary>Compare committed sources. A result for a retired project or earlier revision must not open a dialog.</summary>
public sealed class ComparisonTools( IComparisonToolsHost host, Func<string, string> text )
{
    private const string Sources = "source-diff";
    private const string Types = "change-types";
    private const string Report = "review-report";
    private const string Swap = "swap-text-panes";
    public const string Uniform = "uniform-typography";
    public const string Settings = "uniform-typography-settings";

    /// <summary>The commands that need the result of the current comparison, so their buttons follow the review queue.</summary>
    internal static ImmutableArray<string> ResultCommands { get; } = [ Types, Report ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Analysis { get; } = [
        ( Sources, "CompareXhtmlAndCssSources", "code" ),
        ( Types, "ChangeTypes", "validation" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Panes { get; } = [ ( Swap, "SwapTextPanes", "sync" ) ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Appearance { get; } = [
        ( Uniform, "UniformTypography", "compare" ),
        ( Settings, "UniformTypographySettings", "settings" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Reports { get; } = [
        ( Report, "RibbonComparisonReviewReport", "export-epub" )
    ];

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        router.Register( Sources, CompareSourcesAsync, SourcesUnavailable );
        router.Register( Types, host.ShowTypesAsync, TypesUnavailable );
        router.Register( Report, ExportAsync, ReportUnavailable );
        router.Register( Swap, () => host.ChangeViewAsync( state => state.TextPanesSwapped = !state.TextPanesSwapped ), ContentUnavailable );
        router.Register( Uniform, ToggleAsync, TypographyUnavailable );
        router.Register( Settings, SettingsAsync, TypographyUnavailable );
    } );

    private Task ToggleAsync() => host.Decisions?.Workspace?.UniformComparison is not { } settings ? Task.CompletedTask : ApplyAsync( settings with
    {
        Enabled = !settings.Enabled
    } );

    private Task ApplyAsync( UniformComparison settings ) => host.ChangeViewAsync( state =>
    {
        state.UniformComparison = settings;
        if ( !settings.Enabled )
        {
            host.ResetUniformLayout();
        }
    } );

    private async Task SettingsAsync()
    {
        if ( host.Decisions?.ComparisonSession is not { } session )
            return;
        var original = session.Workspace.UniformComparison;
        var before = session.Project.Before;
        var after = session.Project.After;
        var settings = await host.EditAsync( original );
        if ( settings is not null && settings != original && ReferenceEquals( session, host.Decisions?.ComparisonSession ) &&
            ReferenceEquals( session.Project.Before, before ) && ReferenceEquals( session.Project.After, after ) &&
            session.Workspace.UniformComparison == original && TypographyUnavailable() is null )
        {
            await ApplyAsync( settings );
        }
    }

    private string? SourcesUnavailable() => host.Decisions?.ComparisonSession is null ? text( "OpenAnOriginalAndARevisionToCompareTheirSources" ) : null;

    private string? TypesUnavailable()
    {
        var view = host.Queue();
        if ( view.Comparison is null || host.Decisions is not { Active: true } )
            return text( "ChangeTypesUnavailable" );
        return view.IsCurrent ? null : text( "ChangeTypesStale" );
    }

    private string? ReportUnavailable()
    {
        if ( host.Writing )
            return text( "WaitForTheCurrentFileWriteToFinish" );
        return host.Decisions?.ComparisonSession is not null && host.Queue() is { Comparison: not null, IsCurrent: true }
            ? null : text( "CompareBothBooksBeforeExportingTheReviewReport" );
    }

    private string? ContentUnavailable() => host.Decisions?.ComparisonSession is null ? text( "OpenAnOriginalAndRevisionToCompareContent" ) : null;

    private string? TypographyUnavailable() =>
        ContentUnavailable() ?? ( host.Decisions!.Workspace!.Mode == WorkMode.Compare ? null : text( "UniformTypographyRequiresCompare" ) );

    private async Task CompareSourcesAsync()
    {
        if ( host.Decisions?.ComparisonSession is not { } session )
            return;
        var before = session.Project.Before;
        var after = session.Project.After;
        var version = session.ChangeVersion;
        var files = await Task.Run( () => BookSourceComparison.Compare( before, after ) );
        if ( !ReferenceEquals( session, host.Decisions?.ComparisonSession ) || session.ChangeVersion != version )
            return;
        host.Report( files.IsEmpty ? ReviewText.TheSourcesAreIdentical : ControlsText.Format( ReviewText.SourceFilesDiffer, files.Length ) );
        if ( !files.IsEmpty )
        {
            await host.ShowSourcesAsync( files );
        }
    }

    /// <summary>
    /// Writes the current differences with their decisions, the restored identities and the recorded PDF evidence. The report is captured
    /// before the destination is chosen and refused when the comparison changed meanwhile, so it never mixes two comparisons.
    /// </summary>
    private async Task ExportAsync()
    {
        if ( host.Decisions?.ComparisonSession is not { } session || host.Queue() is not { IsCurrent: true, Comparison: { } comparison } snapshot )
            return;
        var version = session.ChangeVersion;
        var state = session.Workspace;
        var report = ComparisonReviewReports.Create( comparison, session.Project, state.SkippedChanges, state.RestoredChanges );
        var visible = snapshot.Visible.Select( change => change.Number ).ToHashSet();
        var subset = ComparisonReviewReports.Summarize( comparison, session.Project, [ .. report.Rows.Where( row => row.Number is { } number && visible.Contains( number ) ) ] );
        if ( await host.PreviewReportAsync( new( report, subset, session.HasDrafts ) ) is not { } visibleOnly || !Current() )
            return;
        if ( visibleOnly )
        {
            report = subset;
        }
        if ( await host.PickReportAsync() is not { } path || !Current() )
            return;

        await host.WriteReportAsync( report,
            path,
            ControlsText.Format( ReviewText.ReviewReportExported, report.Rows.Length, report.Unresolved, report.Reviewed, report.Skipped, report.Restored ) );
        return;

        bool Current()
        {
            if ( ReferenceEquals( host.Decisions?.ComparisonSession, session ) && session.ChangeVersion == version &&
                host.Queue() is { IsCurrent: true } queue && ReferenceEquals( queue.Comparison, comparison ) &&
                queue.Filter == snapshot.Filter && queue.Query == snapshot.Query && visible.SetEquals( queue.Visible.Select( change => change.Number ) ) )
                return true;

            host.Report( ReviewText.ReviewReportComparisonChanged );
            return false;
        }
    }
}
