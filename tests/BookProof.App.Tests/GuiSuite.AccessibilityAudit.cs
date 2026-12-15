using Vipl.BookProof.Findings.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string AuditedSource = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Audit</title></head><body><h1>Title</h1><p>Lead <img src='a.png'/></p></body></html>";

    private void AccessibilityAuditChecks()
    {
        // #602, #468 (27144522, e50021ee). A registry listener may withdraw the run before
        // publication returns. Its dialog and summary must not replace the new state.
        Test( "Accessibility audit leaves a withdrawn result out of the dialog and status",
            () =>
        {
            var studio = OpenRevisionSource( AuditedSource );
            var offered = false;
            studio.DialogAnswers.AccessibilityFindings = _ =>
            {
                offered = true;
                return Task.FromResult<AccessibilityAuditFinding?>( null );
            };
            studio.Findings.Changed += WithdrawAudit;
            try
            {
                Execute( studio, "accessibility-audit" );
                Check( studio.Findings.Current( studio.Session, FindingSource.Accessibility ) is null );
                Check( !offered && studio.GlobalStatus.Text == UiText.AccessibilityFindingsStale );
            }
            finally
            {
                studio.Findings.Changed -= WithdrawAudit;
                studio.CloseTestSession();
            }
            return;

            void WithdrawAudit( EditingSession context, FindingSource source )
            {
                if ( source != FindingSource.Accessibility || studio.Findings.Current( context, source ) is null )
                    return;

                studio.Findings.Withdraw( context, source );
                studio.GlobalStatus.Text = UiText.AccessibilityFindingsStale;
            }
        } );

        // #602, #468 (27144522). An invalid chapter has no auditable preview. Zero returned
        // rows must not be presented as a clean book or cause the draft to be discarded.
        Test( "Accessibility audit reports excluded invalid drafts in the dialog and status",
            () =>
        {
            var studio = OpenRevisionSource( AuditedSource );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, "<html" );
            var ( dialog, operation ) = OpenViewDialog<AccessibilityFindingsDialog>( studio, "accessibility-audit" );
            var headings = dialog.GetVisualDescendants().OfType<TextBlock>().Select( block => block.Text ).ToArray();
            InvokeTextDialogButton( dialog, ControlsText.Cancel, operation );

            var warning = UiText.Format( ControlsText.LanguageInventoryExcluded, 1 );
            Check( buffer is { Draft: "<html", Error: not null } );
            Check( headings.Any( text => text?.Contains( warning, StringComparison.Ordinal ) == true ) && !headings.Contains( FindingsText.NoAccessibilityFindings ) );
            Check( studio.GlobalStatus.Text?.Contains( warning, StringComparison.Ordinal ) == true );
            studio.CloseTestSession();
        } );

        // #468 (27144522). Audit navigation selects the element only while its source is unchanged.
        Test( "Accessibility audit lists the revision's findings, Go to selects the exact element in Code, and a stale list refuses to navigate",
            () =>
        {
            var studio = OpenRevisionSource( AuditedSource );
            var ( source, history ) = ( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ), studio.Session.HistoryCount );
            IReadOnlyList<AccessibilityAuditFinding>? offered = null;
            studio.DialogAnswers.AccessibilityFindings = findings =>
            {
                offered = findings;
                return Task.FromResult<AccessibilityAuditFinding?>( null );
            };
            Execute( studio, "accessibility-audit" );
            Check( offered?.Select( finding => finding.Audit.Rule ).Order().SequenceEqual( [ AccessibilityRule.ImageWithoutAlternative ] ) == true
                && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && studio.Session.HistoryCount == history,
                "The audit did not report the image alone or changed the book: " + string.Join( ", ", offered?.Select( finding => finding.Audit.Rule ) ?? [] ) );

            studio.DialogAnswers.AccessibilityFindings = null;
            var ( dialog, navigating ) = OpenViewDialog<AccessibilityFindingsDialog>( studio, "accessibility-audit" );
            InvokeTextDialogButton( dialog, ControlsText.StyleUsageGoTo, navigating );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( code.SelectedText == "<img src='a.png'/>" && !studio.Session.HasDrafts, "Go to did not select the image element: " + code.SelectedText );

            studio.DialogAnswers.AccessibilityFindings = findings =>
            {
                studio.Session.UpdateDraft( studio.Session.Open( BookSide.Revision, "book.xhtml" ), source + " " );
                return Task.FromResult<AccessibilityAuditFinding?>( findings[ 0 ] );
            };
            var caret = code.CaretOffset;
            Execute( studio, "accessibility-audit" );
            Check( studio.GlobalStatus.Text == UiText.AccessibilityFindingsStale && code.CaretOffset == caret, "A finding from before an edit was still navigated to" );
        } );
    }
}
