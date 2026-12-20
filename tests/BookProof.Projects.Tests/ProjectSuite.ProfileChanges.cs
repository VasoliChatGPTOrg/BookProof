using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // #47. Existing integrity findings must not prevent edits, but new ones must be named.
    [ Fact( DisplayName = "Applying drafts refuses new duplicate IDs, broken internal links and unlabeled page markers by name, keeps the drafts and allows findings the book already had" ) ]
    public async Task ApplyWithNewProfile()
    {
        var ( session, buffer ) = await ApplyBesideFinding( "<p id='known'>One</p><p id='known'>Two</p>", "<p id='known'>Three</p><p>Unrelated edit</p>", "Unrelated edit", "A duplicate ID the book already had blocked an edit" );
        foreach ( var ( addition, named ) in new[]
        {
            ( "<p id='fresh'>A</p><p id='fresh'>B</p>", "fresh" ),
            ( "<p><a href='missing.xhtml#nowhere'>Broken</a></p>", "missing.xhtml" ),
            ( "<span epub:type='pagebreak' id='page-unlabeled'></span>", "aria-label" )
        }

        )
        {
            var committed = session.Project.After!.GetDocumentSource( "book.xhtml" );
            var draft = buffer.Draft.Replace( "</body>", addition + "</body>", StringComparison.Ordinal );
            session.UpdateDraft( buffer, draft );
            var refusal = await ApplyRefusal( session );
            Assert.True( refusal?.Contains( named, StringComparison.Ordinal ), $"Applying {addition} was not refused by name: {refusal}" );
            Assert.True( buffer.Draft == draft
                && session.Project.After!.GetDocumentSource( "book.xhtml" ) == committed, "A refused apply changed the book or the draft" );
            buffer.Discard();
        }
    }

    // #48. The active profile decides whether newly introduced markup may be committed.
    [ Fact( DisplayName = "Applying drafts refuses kinds of profile findings they introduce by name, keeps the drafts, and allows existing findings, copies of them and an explicitly widened profile" ) ]
    public async Task ApplyWithInvalidProfile()
    {
        var ( session, buffer ) = await ApplyBesideFinding( "<p><mark>Existing</mark></p>", "<p><mark>Another</mark></p>", "Another", "A copy of an element the book already had was refused" );
        var committed = session.Project.After!.GetDocumentSource( "book.xhtml" );
        var draft = buffer.Draft.Replace( "</body>", "<p class='unlisted-class' data-check='x' style='color:red'><blink>New</blink></p></body>", StringComparison.Ordinal );
        session.UpdateDraft( buffer, draft );
        var refusal = await ApplyRefusal( session );
        Assert.True( refusal is not null
            && new[] { "<blink>", "data-check", ".unlisted-class", "color:red" }.All( finding => refusal.Contains( finding, StringComparison.Ordinal ) ), "Applying did not name every introduced finding: " + refusal );
        Assert.True( buffer.Draft == draft
            && buffer.Modified
            && session.Project.After!.GetDocumentSource( "book.xhtml" ) == committed, "A refused apply changed the book or the draft" );
        var profile = session.Project.Profile;
        session.ChangeValidationProfile( profile with
        {
            AllowedElements = ValidationProfile.Set( profile.AllowedElements.Append( "blink" ) ),
            AllowedAttributes = ValidationProfile.Set( profile.AllowedAttributes.Append( "data-check" ) ),
            AllowedClasses = ValidationProfile.Set( profile.AllowedClasses.Append( "unlisted-class" ) ),
            AllowInlineStyles = true
        } );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( !session.HasDrafts
            && session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "<blink>New</blink>", StringComparison.Ordinal ), "Drafts were refused after the profile explicitly permitted them" );
    }

    private static async Task<( EditingSession Session, SourceBuffer Buffer )> ApplyBesideFinding( string existing, string addition, string expected, string message )
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        const string path = "book.xhtml";
        var source = book.GetDocumentSource( path );
        await book.ReplaceDocumentSourceAsync( path, source.Replace( "</body>", existing + "</body>", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var buffer = session.Open( BookSide.Revision, path );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", addition + "</body>", StringComparison.Ordinal ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( !session.HasDrafts && session.Project.After!.GetDocumentSource( path ).Contains( expected, StringComparison.Ordinal ), message );
        return ( session, buffer );
    }

    private static async Task<string?> ApplyRefusal( EditingSession session )
    {
        try
        {
            await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
            return null;
        }
        catch ( InvalidOperationException error )
        {
            return error.Message;
        }
    }
}
