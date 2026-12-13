using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Review;

/// <summary>Compare committed sources. A result for a retired project or earlier revision must not open a dialog.</summary>
public sealed class ComparisonTools( Func<ReviewSession?> current, Func<ReviewQueue> queue, Func<string, string> text )
{
    private const string Sources = "source-diff";
    private const string Types = "change-types";
    private const string Report = "review-report";
    public const string Uniform = "uniform-typography";
    public const string Settings = "uniform-typography-settings";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Analysis { get; } = [
        ( Sources, "CompareXhtmlAndCssSources", "code" ),
        ( Types, "ChangeTypes", "validation" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Appearance { get; } = [
        ( Uniform, "UniformTypography", "compare" ),
        ( Settings, "UniformTypographySettings", "settings" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Reports { get; } = [
        ( Report, "RibbonComparisonReviewReport", "export-epub" )
    ];

    public void Register<T>( CommandRegistry<T> router,
        Func<ImmutableArray<SourceFileComparison>, Task> showSources,
        Func<Task> showTypes,
        Func<bool> writing,
        Func<ComparisonReviewReport, Func<bool>, Task> export,
        Func<UniformComparison, Task<UniformComparison?>> edit,
        Func<UniformComparison, Task> apply )
        where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            router.Register( Sources, () => CompareSourcesAsync( showSources ), SourcesUnavailable );
            router.Register( Types, showTypes, TypesUnavailable );
            router.Register( Report, () => ExportAsync( export ), () => ReportUnavailable( writing() ) );
            router.Register( Uniform, ToggleAsync, TypographyUnavailable );
            router.Register( Settings, SettingsAsync, TypographyUnavailable );
        } );
        return;

        Task ToggleAsync()
        {
            if ( current()?.Workspace?.UniformComparison is not { } settings )
                return Task.CompletedTask;
            return apply( settings with
            {
                Enabled = !settings.Enabled
            } );
        }

        async Task SettingsAsync()
        {
            if ( current()?.ComparisonSession is not { } session )
                return;
            var original = session.Workspace.UniformComparison;
            var before = session.Project.Before;
            var after = session.Project.After;
            var settings = await edit( original );
            if ( settings is not null && ReferenceEquals( session, current()?.ComparisonSession ) &&
                ReferenceEquals( session.Project.Before, before ) && ReferenceEquals( session.Project.After, after ) &&
                session.Workspace.UniformComparison == original && TypographyUnavailable() is null )
            {
                await apply( settings );
            }
        }
    }

    private string? SourcesUnavailable() => current()?.ComparisonSession is null ? text( "OpenAnOriginalAndARevisionToCompareTheirSources" ) : null;

    private string? TypesUnavailable()
    {
        var view = queue();
        if ( view.Comparison is null || current() is not { Active: true } )
            return text( "ChangeTypesUnavailable" );
        return view.IsCurrent ? null : text( "ChangeTypesStale" );
    }

    private string? ReportUnavailable( bool writing )
    {
        if ( writing )
            return text( "WaitForTheCurrentFileWriteToFinish" );
        return current()?.ComparisonSession is not null && queue() is { Comparison: not null, IsCurrent: true }
            ? null : text( "CompareBothBooksBeforeExportingTheReviewReport" );
    }

    private string? TypographyUnavailable()
    {
        if ( current()?.ComparisonSession is not { } session )
            return text( "OpenAnOriginalAndRevisionToCompareContent" );
        return session.Workspace.Mode == WorkMode.Compare ? null : text( "UniformTypographyRequiresCompare" );
    }

    private async Task CompareSourcesAsync( Func<ImmutableArray<SourceFileComparison>, Task> show )
    {
        if ( current()?.ComparisonSession is not { } session )
            return;
        var before = session.Project.Before;
        var after = session.Project.After;
        var version = session.ChangeVersion;
        var files = await Task.Run( () => SourceComparison.Compare( before, after ) );
        if ( ReferenceEquals( session, current()?.ComparisonSession ) && session.ChangeVersion == version )
        {
            await show( files );
        }
    }

    private Task ExportAsync( Func<ComparisonReviewReport, Func<bool>, Task> export )
    {
        if ( current()?.ComparisonSession is not { } session || queue().Comparison is not { } comparison )
            return Task.CompletedTask;
        var version = session.ChangeVersion;
        var state = session.Workspace;
        var report = ComparisonReviewReports.Create( comparison, session.Project, state.SkippedChanges, state.RestoredChanges );
        return export( report, Current );

        bool Current() => ReferenceEquals( current()?.ComparisonSession, session ) && session.ChangeVersion == version &&
            queue() is { IsCurrent: true } view && ReferenceEquals( view.Comparison, comparison );
    }
}
