using Vipl.BookProof.Core;
using Vipl.BookProof.Findings.Localization;
using Vipl.BookProof.Findings.Navigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;
using Xunit;

namespace Vipl.BookProof.Findings.Tests;

public sealed partial class FindingsSuite
{
    // #681, #646. Taking the shared command slot cancels its owner synchronously, before the audit starts.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task AuditKeepsItsOriginalTarget( bool replaceSession )
    {
        var session = await RegistrySession();
        var other = await RegistrySession();
        var host = new NavigationHost( session );
        using var analysis = new ReviewAnalysis();
        var registry = new FindingsRegistry();
        var navigation = new FindingNavigator( registry, analysis, host );
        using var work = new LatestOperation();
        using var previous = work.Begin();
        await using var registration = previous.Token.Register( () =>
        {
            if ( replaceSession )
            {
                host.AvailableSession = other;
            }
            else
            {
                session.SetBook( BookSide.Revision, other.Project.After! );
            }
        } );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        navigation.RegisterAudit( router, work.RunAsync, () => null );
        Assert.Null( await router.ExecuteAsync( FindingNavigator.Audit ) );
        Assert.True( previous.Token.IsCancellationRequested );
        Assert.Equal( 0, host.Presentations );
        Assert.Null( registry.Current( host.AvailableSession!, FindingSource.Accessibility ) );
        Assert.Equal( replaceSession ? null : FindingsText.AccessibilityFindingsStale, host.Message );
    }

    // #681. A refused audit cannot cancel an unrelated pending source operation.
    [ Fact ]
    public async Task DisabledAuditPreservesSourceWork()
    {
        var host = new NavigationHost( new() );
        using var analysis = new ReviewAnalysis();
        var navigation = new FindingNavigator( new(), analysis, host );
        using var work = new LatestOperation();
        using var previous = work.Begin();
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        navigation.RegisterAudit( router, work.RunAsync, () => "revision required" );
        Assert.Equal( "revision required", await router.ExecuteAsync( FindingNavigator.Audit ) );
        Assert.True( previous.IsCurrent );
        Assert.False( router.HasHandler( "accessibility-audit-more" ) );
    }

    // #681, #648 and 0ef5d224. GuiSuite.FileCommands keeps the keyboard, Code selection and no-write checks.
    [ Fact( DisplayName = "Blocked writes follow the original draft error only while its session and revision survive" ) ]
    public async Task FollowBlockedWrite()
    {
        const string path = "book.xhtml";
        const string invalid = "<p>draft</wrong>";
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await ChapterBook( ( path, "<p>Original</p>" ) ) );
        var buffer = session.Open( BookSide.Revision, path );
        session.UpdateDraft( buffer, invalid );
        Assert.True( buffer.Diagnostic is not null );
        var host = new BlockHost( session );
        FileBlockNavigator navigation = new( host );
        // #681 and #648. A busy command may report its refusal without moving the user to another pane.
        await navigation.ShowAsync( "busy", false );
        Assert.True( host is { Message: "busy", Visits: 0 } );
        Assert.True( await navigation.OpenAsync( "save" ) is not null && host.Visits == 1 );
        host.OnFocus = () =>
        {
            session.UpdateDraft( buffer, buffer.Baseline );
            session.UpdateDraft( buffer, invalid );
        };
        Assert.True( await navigation.OpenAsync( "save" ) == FindingsText.TheDraftChangedWhileOpeningItsErrorRetrySave );
        Assert.True( host.Visits == 1 && buffer is { Modified: true, Draft: invalid } );
        host.OnFocus = () => host.AvailableSession = new EditingSession();
        Assert.True( await navigation.OpenAsync( "save" ) is null && host.Visits == 1 );
        // #681. A delayed failure belongs only to the window session that requested the diagnostic.
        var failure = new InvalidOperationException();
        host.OnFocus = () =>
        {
            host.AvailableSession = session;
            throw failure;
        };
        await navigation.ShowAsync( "replaced", true );
        Assert.True( host is { Message: "replaced", Failure: null } );
        host.OnFocus = () => throw failure;
        await navigation.ShowAsync( "current", true );
        Assert.True( host.Failure == failure );
    }

    // #681 regression of 5b0f2cf3: before navigation moved into Findings, a blocked write without an invalid draft or an
    // error to select restored its refusal after the Validation panel reported itself. GuiSuite.FileCommands ("Blocked
    // semantic Export navigates committed errors…", #646 and b9ec5fc8) expects "Validation failed" after a failed run.
    [ Fact( DisplayName = "A blocked write with no error to select keeps its refusal after the Validation panel opens" ) ]
    public async Task BlockedWriteWithoutError()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await ChapterBook( ( "book.xhtml", "<p>Original</p>" ) ) );
        var host = new BlockHost( session );
        host.OnFocus = () => host.Report( "Opened Validation" );
        await new FileBlockNavigator( host ).ShowAsync( "Validation failed", true );
        Assert.True( host is { Message: "Validation failed", Visits: 0, Failure: null } );
    }

    private sealed class BlockHost( EditingSession session ) : IFileBlockHost
    {
        public EditingSession? AvailableSession { get; internal set; } = session;
        public ValidationCheck Validation { get; } = new();
        internal string? Message { get; private set; }
        internal Exception? Failure { get; private set; }
        internal int Visits { get; private set; }
        internal Action? OnFocus { get; set; }

        public void Report( string message ) => Message = message;

        public void Failed( Exception exception, string title ) => Failure = exception;

        public Task FocusProblemsAsync()
        {
            OnFocus?.Invoke();
            return Task.CompletedTask;
        }

        public Task<string?> OpenDraftAsync( SourceBuffer buffer, string source, SourceDiagnostic diagnostic )
        {
            Assert.True( source == buffer.Draft && diagnostic == buffer.Diagnostic );
            Visits ++;
            return Task.FromResult<string?>( diagnostic.Message );
        }

        public void SelectProblem( InspectionRow problem ) => throw new CheckFailedException( problem.Name );

        public Task<string?> OpenProblemAsync( InspectionRow problem ) => throw new CheckFailedException( problem.Name );
    }

    // #681 and #602: a selection is scoped to the published run, even if the replacement book has identical text.
    [ Fact( DisplayName = "Audit navigation stops when a different session takes over the selected document" ) ]
    public async Task FollowAudit()
    {
        const string path = "chapter.xhtml";
        const string image = "<img src='diagram.png'/>";
        var book = await ChapterBook( ( path, image ) );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var host = new NavigationHost( session );
        using var analysis = new ReviewAnalysis();
        var navigation = new FindingNavigator( new(), analysis, host );
        await navigation.AuditAsync( () => true, CancellationToken.None );
        Assert.True( host.Revealed is { Path: path } location
            && location.SourceOffset == book.GetDocumentSource( path ).IndexOf( image, StringComparison.Ordinal ) );
        Assert.True( host.Length == image.Length && host.Current?.Invoke() == true );
        var other = new EditingSession();
        other.SetBook( BookSide.Revision, book );
        host.BeforeChoice = () => host.AvailableSession = other;
        host.Revealed = null;
        await navigation.AuditAsync( () => true, CancellationToken.None );
        Assert.True( host is { Presentations: 2, Revealed: null } );
        Assert.True( host.Message == FindingsText.AccessibilityFindingsStale );
        Assert.False( host.Current?.Invoke() );
    }

    private sealed class NavigationHost( EditingSession session ) : IFindingNavigationHost
    {
        public EditingSession? AvailableSession { get; set; } = session;
        internal DocumentLocation? Revealed { get; set; }
        internal int Presentations { get; private set; }
        internal int Length { get; private set; }
        internal string? Message { get; private set; }
        internal Action? BeforeChoice { get; set; }
        internal Func<bool>? Current { get; private set; }

        public void ShowAudit() => Presentations ++;

        public Task<AccessibilityAuditFinding?> ChooseAsync( FindingsSnapshot result )
        {
            BeforeChoice?.Invoke();
            return Task.FromResult<AccessibilityAuditFinding?>( result.Findings.OfType<AccessibilityAuditFinding>().Single( finding => finding.Audit.Rule == AccessibilityRule.ImageWithoutAlternative ) );
        }

        public Task RevealAsync( DocumentLocation location, int length, Func<bool> current )
        {
            Revealed = location;
            Length = length;
            Current = current;
            return Task.CompletedTask;
        }

        public Task OpenAsync( InspectionSource source, Func<bool> current, string changed ) => throw new CheckFailedException( changed );

        public void Report( string message ) => Message = message;

        public void Failed( Exception error, string title ) => throw new CheckFailedException( error.Message );
    }
}
