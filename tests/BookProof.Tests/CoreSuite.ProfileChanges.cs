namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ProfileChanges()
    {
        await Test( "Applying drafts refuses new duplicate IDs, broken internal links and unlabeled page markers by name, keeps the drafts and allows findings the book already had",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" ).Replace( "</body>", "<p id='known'>One</p><p id='known'>Two</p></body>", StringComparison.Ordinal ) ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", "<p id='known'>Three</p><p>Unrelated edit</p></body>", StringComparison.Ordinal ) );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( !session.HasDrafts && session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "Unrelated edit", StringComparison.Ordinal ), "A duplicate ID the book already had blocked an edit" );

                foreach ( var ( addition, named ) in new[]
                         {
                             ( "<p id='fresh'>A</p><p id='fresh'>B</p>", "fresh" ),
                             ( "<p><a href='missing.xhtml#nowhere'>Broken</a></p>", "missing.xhtml" ),
                             ( "<span epub:type='pagebreak' id='page-unlabeled'></span>", "aria-label" )
                         } )
                {
                    var committed = session.Project.After!.GetDocumentSource( "book.xhtml" );
                    var draft = buffer.Draft.Replace( "</body>", addition + "</body>", StringComparison.Ordinal );
                    session.UpdateDraft( buffer, draft );
                    string? refusal = null;
                    try
                    {
                        await session.ApplyDraftsAsync().ConfigureAwait( false );
                    }
                    catch ( InvalidOperationException error )
                    {
                        refusal = error.Message;
                    }

                    Check( refusal?.Contains( named, StringComparison.Ordinal ) == true, $"Applying {addition} was not refused by name: {refusal}" );
                    Check( buffer.Draft == draft && session.Project.After!.GetDocumentSource( "book.xhtml" ) == committed, "A refused apply changed the book or the draft" );
                    buffer.Discard();
                }
            } ).ConfigureAwait( false );

        await Test( "Applying drafts refuses kinds of profile findings they introduce by name, keeps the drafts, and allows existing findings, copies of them and an explicitly widened profile",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" ).Replace( "</body>", "<p><mark>Existing</mark></p></body>", StringComparison.Ordinal ) ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", "<p><mark>Another</mark></p></body>", StringComparison.Ordinal ) );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( !session.HasDrafts && session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "Another", StringComparison.Ordinal ),
                    "A copy of an element the book already had was refused" );

                var committed = session.Project.After!.GetDocumentSource( "book.xhtml" );
                var draft = buffer.Draft.Replace( "</body>", "<p class='unlisted-class' data-check='x' style='color:red'><blink>New</blink></p></body>", StringComparison.Ordinal );
                session.UpdateDraft( buffer, draft );
                string? refusal = null;
                try
                {
                    await session.ApplyDraftsAsync().ConfigureAwait( false );
                }
                catch ( InvalidOperationException error )
                {
                    refusal = error.Message;
                }

                Check( refusal is not null && new[] { "<blink>", "data-check", ".unlisted-class", "color:red" }.All( finding => refusal.Contains( finding, StringComparison.Ordinal ) ),
                    "Applying did not name every introduced finding: " + refusal );
                Check( buffer.Draft == draft && buffer.Modified && session.Project.After!.GetDocumentSource( "book.xhtml" ) == committed, "A refused apply changed the book or the draft" );

                var profile = session.Project.Profile;
                session.ChangeValidationProfile( profile with
                {
                    AllowedElements = ValidationProfile.Set( profile.AllowedElements.Append( "blink" ) ),
                    AllowedAttributes = ValidationProfile.Set( profile.AllowedAttributes.Append( "data-check" ) ),
                    AllowedClasses = ValidationProfile.Set( profile.AllowedClasses.Append( "unlisted-class" ) ),
                    AllowInlineStyles = true
                } );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( !session.HasDrafts && session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "<blink>New</blink>", StringComparison.Ordinal ),
                    "Drafts were refused after the profile explicitly permitted them" );
            } ).ConfigureAwait( false );
    }
}
