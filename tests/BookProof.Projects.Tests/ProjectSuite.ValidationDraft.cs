using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // #643. The report takes syntax status from the live draft, independent of localized diagnostics.
    [ Fact ]
    public void DraftReportsSyntaxStatusAfterCorrection()
    {
        var buffer = new SourceBuffer( BookSide.Revision, "chapter.xhtml", XhtmlSource( "<p>Start</p>" ), false );
        IValidationDraft draft = buffer;
        buffer.Update( "<html" );
        Assert.True( draft.HasSyntaxError );
        buffer.Update( XhtmlSource( "<p>Fixed</p>" ) );
        Assert.False( draft.HasSyntaxError );
        Assert.True( draft.Modified );
    }
}
