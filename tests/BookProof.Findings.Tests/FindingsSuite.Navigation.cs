using Vipl.BookProof.Core;
using Vipl.BookProof.Findings.Localization;
using Vipl.BookProof.Findings.Navigation;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings.Tests;

internal sealed partial class FindingsSuite
{
    private static async Task FollowBlockedWrite()
    {
        const string path = "book.xhtml";
        const string invalid = "<p>draft</wrong>";
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await ChapterBook( ( path, "<p>Original</p>" ) ) );
        var buffer = session.Open( BookSide.Revision, path );
        session.UpdateDraft( buffer, invalid );
        Check( buffer.Diagnostic is not null );
        var host = new BlockHost( session );
        FileBlockNavigator navigation = new( host );
        // #681 and #648. A busy command may report its refusal without moving the user to another pane.
        await navigation.ShowAsync( "busy", false );
        Check( host is { Message: "busy", Visits: 0 } );
        Check( await navigation.OpenAsync( "save" ) is not null && host.Visits == 1 );
        host.OnFocus = () =>
        {
            session.UpdateDraft( buffer, buffer.Baseline );
            session.UpdateDraft( buffer, invalid );
        };
        Check( await navigation.OpenAsync( "save" ) == FindingsText.TheDraftChangedWhileOpeningItsErrorRetrySave );
        Check( host.Visits == 1 && buffer is { Modified: true, Draft: invalid } );
        host.OnFocus = () => host.AvailableSession = new EditingSession();
        Check( await navigation.OpenAsync( "save" ) is null && host.Visits == 1 );

        // #681. A delayed failure belongs only to the window session that requested the diagnostic.
        var failure = new InvalidOperationException();
        host.OnFocus = () =>
        {
            host.AvailableSession = session;
            throw failure;
        };
        await navigation.ShowAsync( "replaced", true );
        Check( host is { Message: "replaced", Failure: null } );
        host.OnFocus = () => throw failure;
        await navigation.ShowAsync( "current", true );
        Check( host.Failure == failure );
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
            Check( source == buffer.Draft && diagnostic == buffer.Diagnostic );
            Visits ++;
            return Task.FromResult<string?>( diagnostic.Message );
        }

        public void SelectProblem( InspectionRow problem ) => throw new CheckFailedException( problem.Name );

        public Task<string?> OpenProblemAsync( InspectionRow problem ) => throw new CheckFailedException( problem.Name );
    }

    // #681 and #602: a selection is scoped to the published run, even if the replacement book has identical text.
    private static async Task FollowAudit()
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
        Check( host.Revealed is { Path: path } location && location.SourceOffset == book.GetDocumentSource( path ).IndexOf( image, StringComparison.Ordinal ) );
        Check( host.Length == image.Length && host.Current?.Invoke() == true );

        var other = new EditingSession();
        other.SetBook( BookSide.Revision, book );
        host.BeforeChoice = () => host.AvailableSession = other;
        host.Revealed = null;
        await navigation.AuditAsync( () => true, CancellationToken.None );
        Check( host is { Presentations: 2, Revealed: null } );
        Check( host.Message == FindingsText.AccessibilityFindingsStale );
        Check( host.Current?.Invoke() == false );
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
            return Task.FromResult<AccessibilityAuditFinding?>( result.Findings.OfType<AccessibilityAuditFinding>()
                .Single( finding => finding.Audit.Rule == AccessibilityRule.ImageWithoutAlternative ) );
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
