using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Vipl.BookProof.BookModel;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Dialogs;
using Xunit;

namespace Vipl.BookProof.Proofing.Tests;

public sealed partial class ProofingSuite
{
    // #294 (9bbb2abbe) and #581. An exclusion belongs to the project and never changes the book. Cancel and a repeated choice change
    // nothing, and an answer for a selection that moved meanwhile is refused.
    [ Fact( DisplayName = "Excluding text from proofing changes the project once and refuses an answer for another selection" ) ]
    public async Task EditsExclusions()
    {
        var session = await Open();
        var source = session.Project.After!.GetDocumentSource( Chapter );
        var start = source.IndexOf( "First", StringComparison.Ordinal );
        SettingsHost host = new( session, new( Chapter, source, start + 5, start, "en" ) );
        ProofingSettingsWorkflow workflow = new( host );
        var version = session.ChangeVersion;

        Assert.Null( await Answer( null ) );
        host.Current = false;
        Assert.Equal( host.ContextChanged, await Answer( ProofingText.ProofingExcludeRange ) );
        host.Current = true;
        Assert.Equal( ProofingText.ProofingRangeRestored, await Answer( ProofingText.ProofingRestoreRange ) );
        Assert.Equal( version, session.ChangeVersion );
        Assert.Empty( session.Workspace.ProofingExclusions );

        for ( var repeat = 0; repeat < 2; repeat ++ )
        {
            Assert.Equal( ProofingText.ProofingRangeExcluded, await Answer( ProofingText.ProofingExcludeRange ) );
            Assert.Equal( version + 1, session.ChangeVersion );
            Assert.True( Assert.Single( session.Workspace.ProofingExclusions ) is { Path: Chapter, Length: 5 } range && range.Start == start );
        }

        Assert.Equal( ProofingText.ProofingRangeRestored, await Answer( ProofingText.ProofingRestoreRange ) );
        Assert.Empty( session.Workspace.ProofingExclusions );
        Assert.Equal( version + 2, session.ChangeVersion );
        Assert.True( !session.CanUndo && session.Project.After!.GetDocumentSource( Chapter ) == source );
        return;

        async Task<string?> Answer( string? choice )
        {
            host.Choice = choice;
            host.Status = null;
            await workflow.EditExclusionAsync();
            return host.Status;
        }
    }

    // #581. The settings editors ask the workspace for the selection, their dialogs and files. A check that needs another answer adds
    // it here.
    private sealed class SettingsHost( EditingSession session, ProofingTarget target ) : IProofingSettingsHost
    {
        public EditingSession Session => session;

        public string ContextChanged => "The selection changed";

        /// <summary>The label of the option that answers a choice dialog. Null cancels the dialog.</summary>
        public string? Choice { get; set; }

        /// <summary>Whether the selection stays the same while a dialog is open.</summary>
        public bool Current { get; set; } = true;

        public string? Status { get; set; }

        public ProofingResults Results => throw new InvalidOperationException();

        public PersonalProofingDictionary Personal => throw new InvalidOperationException();

        public bool Closed => throw new InvalidOperationException();

        public bool Writing => throw new InvalidOperationException();

        public void Report( string status ) => Status = status;

        public Task WithSelectionAsync( string command, ProofingSelectionAction action ) => action( target, () => Current, TestContext.Current.CancellationToken );

        public Task<T> ShowAsync<T>( DialogView view )
        {
            var options = view.GetLogicalDescendants().OfType<ComboBox>().Single().ItemsSource!.Cast<ViewChoice<string>>();
            return Task.FromResult( ( T ) ( object ) ( Choice is null ? null : options.Single( option => option.Caption == Choice ).Value )! );
        }

        public ProofingProject CaptureProject() => throw new InvalidOperationException();

        public bool Refused( string command ) => throw new InvalidOperationException();

        public ( string Path, string Text )[] ReadRevision( Book book, string? path = null ) => throw new InvalidOperationException();

        public Task RunAsync( Func<LatestOperation.Ticket, Task> operation ) => throw new InvalidOperationException();

        public Task<string?> PickImportAsync( bool autocorrect ) => throw new InvalidOperationException();

        public Task<ImmutableArray<byte>> ReadAsync( string path, CancellationToken token ) => throw new InvalidOperationException();

        public Task<string?> SavePathAsync( string name ) => throw new InvalidOperationException();

        public Task ExportAsync( string path, string language, IReadOnlyList<ProofingTerm> terms ) => throw new InvalidOperationException();

        public Task RevealAsync( DocumentLocation location ) => throw new InvalidOperationException();

        public void UpdateContentCommands() => throw new InvalidOperationException();

        public void ResetScope() => throw new InvalidOperationException();

        public void ClearQueue() => throw new InvalidOperationException();
    }
}
