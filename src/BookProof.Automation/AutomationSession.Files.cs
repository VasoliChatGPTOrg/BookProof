using System.Text;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Preparation.Localization;

namespace Vipl.BookProof.Automation;

/// <summary>A file operation that still belongs to this view. A refusal leaves the current plan intact.</summary>
public sealed record AutomationFileResult( string FileName, AutomationPlan Plan, string? Refusal = null );

public sealed partial class AutomationSession
{
    private static readonly UTF8Encoding PlanEncoding = new( false, true );
    private readonly LatestOperation _export = new();

    private bool IsCurrent( LatestOperation.Ticket work ) => work.IsCurrent && HasCurrentPlan;

    /// <summary>Import only after the entire file has been read and validated for the same view.</summary>
    public async Task<AutomationFileResult?> ImportPlanAsync( Func<Task<string?>> choose, Func<string, CancellationToken, Task<ImmutableArray<byte>>> read )
    {
        if ( !HasCurrentPlan )
            return null;
        AutomationFileResult? result = null;
        await ImportAsync( async work =>
        {
            if ( await choose() is not { } path || !IsCurrent( work ) )
                return;
            var name = Path.GetFileName( path );
            try
            {
                var bytes = await read( path, work.Token );
                if ( !IsCurrent( work ) )
                    return;
                var plan = ParsePlan( bytes.AsSpan() );
                Keep( plan );
                if ( HasCurrentPlan && ReferenceEquals( plan, Plan ) )
                {
                    result = new( name, plan );
                }
            }
            catch ( Exception refused ) when ( refused is InvalidDataException or IOException or UnauthorizedAccessException )
            {
                if ( IsCurrent( work ) )
                {
                    result = new( name, Plan, FailureReason.Of( refused ) );
                }
            }
        } );
        return result;
    }

    private static AutomationPlan ParsePlan( ReadOnlySpan<byte> bytes )
    {
        var preamble = Encoding.UTF8.Preamble;
        if ( bytes.StartsWith( preamble ) )
        {
            bytes = bytes[ preamble.Length .. ];
        }

        try
        {
            return AutomationPlanFile.Parse( PlanEncoding.GetString( bytes ) );
        }
        catch ( DecoderFallbackException error )
        {
            throw new InvalidDataException( PreparationText.TheAutomationPlanFileCannotBeRead, error );
        }
    }

    /// <summary>A completed write still belongs to the selected file. Only its original plan can report the outcome.</summary>
    public async Task<AutomationFileResult?> ExportPlanAsync( Func<Task<string?>> choose, Func<AutomationPlan, string, Task> write )
    {
        if ( !HasCurrentPlan || Plan.Stages.IsEmpty )
            return null;
        var plan = Plan;
        return await ExportAsync( choose, path => write( plan, path ) );
    }

    /// <summary>Exports the report of the shown dry run (#429). It keeps that run even when the reviewer changes a choice while the file is chosen.</summary>
    public async Task<AutomationFileResult?> ExportReportAsync( Func<Task<string?>> choose, Func<AutomationRunReport, string, Task> write )
    {
        if ( Preview is not { } preview )
            return null;
        var report = AutomationRunReports.Create( preview, _session?.Project.After?.Name );
        return await ExportAsync( choose, path => write( report, path ) );
    }

    private async Task<AutomationFileResult?> ExportAsync( Func<Task<string?>> choose, Func<string, Task> write )
    {
        using var work = _export.Begin();
        var plan = Plan;
        if ( await choose() is not { } path || !IsCurrent( work ) )
            return null;
        var name = Path.GetFileName( path );
        try
        {
            await write( path );
            return IsCurrent( work ) ? new( name, plan ) : null;
        }
        catch ( Exception refused ) when ( refused is InvalidDataException or BookOperationRefusedException or IOException or UnauthorizedAccessException )
        {
            return IsCurrent( work ) ? new( name, plan, FailureReason.Of( refused ) ) : null;
        }
    }
}
