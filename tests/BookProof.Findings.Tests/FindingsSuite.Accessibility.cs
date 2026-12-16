using Vipl.BookProof.Core;

namespace Vipl.BookProof.Findings.Tests;

internal sealed partial class FindingsSuite
{
    // #650 and #681. Keep the spine audit with its Findings owner after the Core split.
    private static async Task AuditSpine()
    {
        const string image = "<img src='draft.png'/>";
        var first = Chapter( "<h1>Start</h1>" );
        var draft = Chapter( "<h3>Final</h3>" + image );
        var book = await SpineBook( "audit.epub",
            [ ( "z.xhtml", first ), ( "middle.xhtml", Chapter( image ) ), ( "a.xhtml", first ) ],
            ( "notes.xhtml", Chapter( image ), null ) );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var invalid = session.Open( BookSide.Revision, "middle.xhtml" );
        session.UpdateDraft( invalid, "<html" );
        session.UpdateDraft( session.Open( BookSide.Revision, "a.xhtml" ), draft );

        var registry = new FindingsRegistry();
        var result = await registry.AuditAccessibilityAsync( session, () => true );
        Check( result is { ExcludedDrafts: 1 } && registry.IsCurrent( session, result ) );
        var findings = result!.Findings.Cast<AccessibilityAuditFinding>().ToArray();
        Check( findings.Select( finding => finding.Audit.Rule ).SequenceEqual(
            [ AccessibilityRule.MissingBookLanguage, AccessibilityRule.SkippedHeadingLevel, AccessibilityRule.ImageWithoutAlternative ] ) );
        Check( findings[ 2 ].Anchor == new FindingAnchor( BookSide.Revision, "a.xhtml", OffsetOf( draft, image ), image.Length ) );
        Check( invalid is { Draft: "<html", Error: not null } && book.GetDocumentSource( "a.xhtml" ) == first );
        return;

        static string Chapter( string body ) => $"<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Audit</title></head><body>{body}</body></html>";
    }

    private static async Task RetiredAudit()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        var previous = await registry.AuditAccessibilityAsync( session, () => true );
        Check( previous is not null );
        var retired = await registry.AuditAccessibilityAsync( session,
            () => registry.RunState( session, FindingSource.Accessibility ) != FindingsRunState.Running );
        Check( retired is null && registry.RunState( session, FindingSource.Accessibility ) == FindingsRunState.Cancelled );
        Check( ReferenceEquals( previous, registry.Current( session, FindingSource.Accessibility ) ) );

        using var cancellation = new CancellationTokenSource();
        var pending = registry.AuditAccessibilityAsync( session, CancelBeforePublication, cancellation.Token );
        try
        {
            await pending;
        }
        catch ( OperationCanceledException ) when ( pending.IsCanceled )
        {
            Check( registry.RunState( session, FindingSource.Accessibility ) == FindingsRunState.Cancelled );
        }
        Check( pending.IsCanceled && ReferenceEquals( previous, registry.Current( session, FindingSource.Accessibility ) ) );
        return;

        bool CancelBeforePublication()
        {
            if ( registry.RunState( session, FindingSource.Accessibility ) == FindingsRunState.Running )
            {
                cancellation.Cancel();
            }
            return true;
        }
    }

    private static async Task ReplacedAudit()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        FindingsSnapshot? replacement = null;
        registry.Changed += ReplaceAudit;
        var result = await registry.AuditAccessibilityAsync( session, () => true );
        Check( result is null && replacement is not null && registry.IsCurrent( session, replacement ) );
        return;

        void ReplaceAudit( EditingSession context, FindingSource source )
        {
            registry.Changed -= ReplaceAudit;
            Check( ReferenceEquals( context, session ) && source == FindingSource.Accessibility );
            replacement = ImageAudit( registry, FindingsInput.Of( context ) ).Snapshot;
            Check( registry.Publish( replacement ) );
        }
    }
}
