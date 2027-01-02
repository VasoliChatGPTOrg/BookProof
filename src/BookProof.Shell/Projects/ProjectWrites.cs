using System.Diagnostics;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell;

public interface IProjectWriteHost
{
    EditingSession Session { get; }

    ValidationCheck Validation { get; }

    bool Closed { get; }

    string?[] ProtectedFileInputs();

    void CaptureReading();

    Task RefreshAfterStructureChangeAsync();

    Task SaveAsync( ReviewProject project, string path );

    void RememberProject( string path );

    Task ClearRecoveryAsync();

    void ReportSave( bool current );

    void ReportExport( string message );

    void ReportFailure( Exception failure, string operation, string message );

    IDisposable SuspendInput();

    void ResumeInput( bool restoreFocus );
}

/// <summary>Serializes saves and exports for one window. A completed snapshot can only mark its own version saved.</summary>
public sealed class ProjectWrites( IProjectWriteHost host, FileWriteState state, FileCommandRules rules )
{
    public async Task ExportRevisionAsync( Action<Book, string?[]> validateDestination, Func<Book, string?[], Task> export, Func<string?>? completion = null )
    {
        if ( state.InProgress )
        {
            throw new BookOperationRefusedException( ShellText.WaitForTheCurrentFileWriteBeforeExporting );
        }

        await WriteFileAsync( FileWrite.Revision,
            async () =>
            {
                var session = host.Session;
                var book = session.Project.After ?? throw new BookOperationRefusedException( ControlsText.OpenARevisionEPUBFirst );
                var protectedPaths = host.ProtectedFileInputs();
                validateDestination( book, protectedPaths );
                await session.ApplyDraftsAsync();
                book = session.Project.After!;
                await host.RefreshAfterStructureChangeAsync();
                var check = host.Validation;
                if ( check.Failure is not null )
                {
                    throw new BookOperationRefusedException( ControlsText.Format( ShellText.ValidationFailedError, check.Failure ) );
                }

                if ( check.BlocksExport( session.Project.Profile ) )
                {
                    throw new BookOperationRefusedException( ShellText.ExportBlockedResolveValidationErrorsOrExplicitlyChangeThe );
                }

                var version = session.ChangeVersion;
                await export( book, protectedPaths );
                if ( host.Closed || !ReferenceEquals( host.Session, session ) )
                    return;
                host.ReportExport( version == session.ChangeVersion
                    ? completion?.Invoke() ?? ShellText.ReviewedEPUBExportedProjectSaveIsSeparate
                    : ShellText.ReviewedEPUBSnapshotExportedNewerChangesRemainUnsaved );
            } );
    }

    public Task SaveProjectCopyAsync( string path )
    {
        if ( state.InProgress )
        {
            throw new BookOperationRefusedException( rules.WriteInProgress( state.Active )! );
        }
        var session = host.Session;
        ProtectDestination();
        host.CaptureReading();
        if ( !ReferenceEquals( host.Session, session ) )
            return Task.CompletedTask;
        return WriteFileAsync( FileWrite.Project,
            async () =>
        {
            await session.WriteProjectCopyAsync( project =>
            {
                if ( host.Closed || !ReferenceEquals( host.Session, session ) )
                    return Task.CompletedTask;
                ProtectDestination();
                return host.SaveAsync( project, path );
            } );
            if ( !host.Closed && ReferenceEquals( host.Session, session ) )
            {
                host.ReportExport( ShellText.ProjectCopySaved );
            }
        } );

        void ProtectDestination() => OutputFile.ProtectInputs( session.Project.ValidateSaveDestination( path ),
            host.ProtectedFileInputs(), ShellText.ChooseAnotherDestination );
    }

    public async Task SaveProjectToAsync( string path )
    {
        switch ( state.Active )
        {
            case null:
                // No other file write is running, so the save starts now.
                break;
            case FileWrite.Project:
                await ( state.Pending ?? Task.CompletedTask );
                return;
            case FileWrite.Revision:
                throw new BookOperationRefusedException( ShellText.WaitForTheEPUBExportBeforeSavingAProject );
            case FileWrite.Report:
                throw new BookOperationRefusedException( ShellText.WaitForTheReportExportBeforeSavingAProject );
            case FileWrite.ProofingDictionary or FileWrite.StyleLibrary or FileWrite.Xhtml:
                throw new BookOperationRefusedException( rules.WriteInProgress( state.Active )! );
            default:
                // Every file write kind is listed above.
                throw new UnreachableException();
        }

        var session = host.Session;
        session.Project.ValidateSaveDestination( path );
        host.CaptureReading();
        if ( !ReferenceEquals( host.Session, session ) )
            return;
        await WriteFileAsync( FileWrite.Project,
            async () =>
            {
                await session.ApplyDraftsAsync();
                var version = session.ChangeVersion;
                await host.SaveAsync( session.Project, path );
                if ( !ReferenceEquals( host.Session, session ) )
                    return;
                var current = session.MarkSaved( version );
                host.RememberProject( path );
                if ( current )
                {
                    await host.ClearRecoveryAsync();
                }

                if ( host.Closed )
                    return;
                await host.RefreshAfterStructureChangeAsync();
                if ( !host.Closed && ReferenceEquals( host.Session, session ) )
                {
                    host.ReportSave( current );
                }
            } );
    }

    public Task WriteFileAsync( FileWrite kind, Func<Task> write ) => state.Begin( kind, () => CompleteFileWriteAsync( kind, write ) );

    private async Task CompleteFileWriteAsync( FileWrite kind, Func<Task> write )
    {
        IDisposable? inputs = null;
        try
        {
            inputs = host.SuspendInput();
            await write();
        }
        catch ( OperationCanceledException )
        {
            throw;
        }
        catch ( Exception error ) when ( kind != FileWrite.Project || !host.Closed )
        {
            state.RecordFailure( kind, FailureReason.Of( error ) );
            if ( kind == FileWrite.Project )
            {
                await host.RefreshAfterStructureChangeAsync();
            }
            var message = kind switch
            {
                FileWrite.Project => ShellText.ProjectSaveFailedMessage,
                FileWrite.Revision => ShellText.EPUBExportFailedMessage,
                FileWrite.Xhtml => ShellText.XhtmlExportFailed,
                FileWrite.StyleLibrary => ShellText.StyleLibraryExportFailedMessage,
                FileWrite.ProofingDictionary => ShellText.ProofingDictionaryExportFailed,
                _ => ShellText.ReportExportFailedMessage
            };
            host.ReportFailure( error, kind switch
            {
                FileWrite.Project => ControlsText.Save,
                FileWrite.Xhtml => ShellText.ExportXhtml,
                _ => ControlsText.ExportEPUB
            }, message );
            throw;
        }
        finally
        {
            using ( inputs )
            {
                state.End();
            }

            host.ResumeInput( inputs is not null );
        }
    }
}
