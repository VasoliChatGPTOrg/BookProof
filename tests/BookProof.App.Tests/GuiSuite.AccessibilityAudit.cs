using Vipl.BookProof.App.Dialogs.Validation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string AuditedSource = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Audit</title></head><body><h1>Title</h1><p>Lead <img src='a.png'/></p></body></html>";

    private void AccessibilityAuditChecks()
    {
        Test( "Accessibility audit lists the revision's findings, Go to selects the exact element in Code, and a stale list refuses to navigate",
            () =>
        {
            var studio = OpenRevisionSource( AuditedSource );
            var ( source, history ) = ( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ), studio.Session.HistoryCount );
            IReadOnlyList<AccessibilityFinding>? offered = null;
            studio.DialogAnswers.AccessibilityFindings = findings =>
            {
                offered = findings;
                return Task.FromResult<AccessibilityFinding?>( null );
            };
            Execute( studio, "accessibility-audit" );
            Check( offered?.Select( finding => finding.Rule ).Order().SequenceEqual( [ AccessibilityRule.ImageWithoutAlternative ] ) == true
                && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && studio.Session.HistoryCount == history,
                "The audit did not report the image alone or changed the book: " + string.Join( ", ", offered?.Select( finding => finding.Rule ) ?? [] ) );

            studio.DialogAnswers.AccessibilityFindings = null;
            var ( dialog, navigating ) = OpenTextDialog<AccessibilityFindingsDialog>( studio, "accessibility-audit" );
            InvokeTextDialogButton( dialog, UiText.StyleUsageGoTo, navigating );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( code.SelectedText == "<img src='a.png'/>" && !studio.Session.HasDrafts, "Go to did not select the image element: " + code.SelectedText );

            studio.DialogAnswers.AccessibilityFindings = findings =>
            {
                studio.Session.UpdateDraft( studio.Session.Open( BookSide.Revision, "book.xhtml" ), source + " " );
                return Task.FromResult<AccessibilityFinding?>( findings[ 0 ] );
            };
            var caret = code.CaretOffset;
            Execute( studio, "accessibility-audit" );
            Check( studio.GlobalStatus.Text == UiText.AccessibilityFindingsStale && code.CaretOffset == caret, "A finding from before an edit was still navigated to" );
            studio.CloseTestSession();
        } );
    }
}
