using Vipl.BookProof.Core;
using Vipl.BookProof.Findings.Localization;
using Vipl.BookProof.Findings.Navigation;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings.Tests;

internal sealed partial class FindingsSuite
{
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
