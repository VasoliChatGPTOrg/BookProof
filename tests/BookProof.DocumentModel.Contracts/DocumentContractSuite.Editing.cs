using Xunit;

namespace Vipl.BookProof.DocumentModel.Contracts;

public sealed partial class DocumentContractSuite
{
    // #643 and #667. Keep the original DesignText draft, export and untouched-resource assertions together.
    [ Fact( DisplayName = "Design XHTML text edits survive draft application and export without rewriting surrounding XML" ) ]
    public async Task DesignText()
    {
        const string path = "book.xhtml";
        const string source = """
                                      <?xml version='1.0' encoding='utf-8'?>
                                      <?proof preserve='instruction'?>
                                      <!DOCTYPE html>
                                      <html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops' xmlns:proof='urn:proof'>
                                        <head><title>Proof</title></head>
                                        <body>
                                          <p id='p1'>A <em id='word'>bad</em> reading&#46;<a id='ref1' epub:type='noteref' href='#note1'>1</a><span id='pg7' role='doc-pagebreak'/></p>
                                          <p id='blank'></p>
                                          <aside id='note1' epub:type='footnote'><p>Keep the note.</p></aside>
                                          <svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 20 20'><proof:annotation><![CDATA[x < y]]></proof:annotation></svg>
                                          <p id='script'>Safe <script>value &lt; limit</script> text.</p>
                                        </body>
                                      </html>
                                      <!-- Keep everything outside the edited text. -->
                                      """;
        var ( book, session, buffer ) = await EditingSampleAsync( path, source, TestContext.Current.CancellationToken );
        using var design = new DesignDocument( buffer.ValidPreview, book, path );
        var paragraph = design.Blocks.Single( block => block.Id == "p1" );
        var blank = design.Blocks.Single( block => block.Id == "blank" );
        var script = design.Blocks.Single( block => block.Id == "script" );
        Assert.True( design.CanEditBlock( paragraph ) && !design.CanEditBlock( script ), "Text must map to XHTML before it can be edited" );
        design.ReplaceBlockText( paragraph, "A better & <clear> reading.1" );
        design.ReplaceBlockText( blank, "New text" );
        design.ReplaceBlockText( blank, "More text" );
        var expected = source.Replace( ">bad</em>", ">better &amp; &lt;clear&gt;</em>" ).Replace( "id='blank'></p>", "id='blank'>More text</p>" );
        Assert.True( design.Source == expected, "Design rewrote XML outside the changed text" );
        session.UpdateDraft( buffer, design.Source );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reopened = await ReloadExportAsync( "verified.epub", session.Project.After!, TestContext.Current.CancellationToken );
        Assert.True( reopened.GetDocumentSource( path ) == expected );
        Assert.True( book.Resources.Where( resource => resource.Key != path ).All( entry => reopened.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
    }
}
