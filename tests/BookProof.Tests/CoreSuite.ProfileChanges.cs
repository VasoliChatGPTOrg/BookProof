internal sealed partial class CoreSuite
{
    private async Task ProfileChanges()
    {
        await Test( "Applying drafts refuses kinds of profile findings they introduce by name, keeps the drafts, and allows existing findings, copies of them and an explicitly widened profile",
            async () =>
        {
            var book = await Sample( "revision.epub" );
            await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" ).Replace( "</body>", "<p><mark>Existing</mark></p></body>", StringComparison.Ordinal ) );
            var session = new EditingSession( new ReviewProject
            {
                After = book
            } );
            var buffer = session.Open( BookSide.Revision, "book.xhtml" );
            session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", "<p><mark>Another</mark></p></body>", StringComparison.Ordinal ) );
            await session.ApplyDraftsAsync();
            Check( !session.HasDrafts && session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "Another", StringComparison.Ordinal ),
                "A copy of an element the book already had was refused" );

            var committed = session.Project.After!.GetDocumentSource( "book.xhtml" );
            var draft = buffer.Draft.Replace( "</body>", "<p class='unlisted-class' data-check='x' style='color:red'><blink>New</blink></p></body>", StringComparison.Ordinal );
            session.UpdateDraft( buffer, draft );
            string? refusal = null;
            try
            {
                await session.ApplyDraftsAsync();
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
            await session.ApplyDraftsAsync();
            Check( !session.HasDrafts && session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "<blink>New</blink>", StringComparison.Ordinal ),
                "Drafts were refused after the profile explicitly permitted them" );
        } );
    }
}
