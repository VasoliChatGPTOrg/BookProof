using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

// #677, #667. Preserve TypographySuite's project round trips and draft history at the session boundary.
public sealed class TypographyProjectTests : BookFixtureSuite
{
    [ Fact( DisplayName = "Typography corrections and explicit author characters share draft Undo and lossless export while preserving other drafts Original and PDF" ) ]
    public async Task SharesDraftHistory()
    {
        var session = await SourceSession();
        session.SetBook( BookSide.Original, await LoadSourceSample( "original.html", TestContext.Current.CancellationToken ) );
        session.ReplacePdf( [ 1, 2, 3 ], null, 1, preserveAlignment: false );
        var original = session.Project.Before!.OriginalContent.ToArray();
        var before = session.Project.After!.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var baseline = buffer.Draft;
        var caret = baseline.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
        var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
        session.UpdateDraft( other, "<html" );
        foreach ( var character in Enum.GetValues<AuthorCharacter>() )
        {
            var result = SourceCharacters.Insert( baseline, caret, caret, character, ct: TestContext.Current.CancellationToken );
            session.UpdateDraft( buffer, result.Text );
            Assert.True( result.Anchor == caret + 1 && result.Active == result.Anchor );
            Assert.True( session.UndoDraft( buffer ) && buffer.Draft == baseline && other.Draft == "<html" );
            Assert.True( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
            Assert.True( session.UndoDraft( buffer ) );
        }

        var preview = SourceTypography.Preview( baseline, 0, 0, new()
        {
            Scope = TypographyScope.CurrentHtml,
            Language = "en",
            Substitutions = [ new( "Alpha", "Č😀" ) ]
        }, ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, preview.After );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == baseline && session.RedoDraft( buffer ) );
        session.UpdateDraft( other, other.Baseline );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reload = await ReloadExportAsync( "typography.epub", session.Project.After!, TestContext.Current.CancellationToken );
        Assert.True( reload.GetDocumentSource( buffer.Path ) == preview.After && session.Project.Before.OriginalContent.SequenceEqual( original ) );
        Assert.True( session.Project.PdfContent.SequenceEqual( new byte[] { 1, 2, 3 } ) );
        Assert.True( before.Where( pair => pair.Key != buffer.Path ).All( pair => reload.Resources[ pair.Key ].SequenceEqual( pair.Value ) ) );
    }

    [ Fact( DisplayName = "Typography preferences survive project saving without applying corrections and malformed saved preferences use safe defaults" ) ]
    public async Task PersistsPreferences()
    {
        var session = await SourceSession();
        var preferences = new TypographyOptions
        {
            Scope = TypographyScope.CurrentHtml,
            Language = "sr-Latn",
            SmartQuotes = true,
            Quotes = QuoteConvention.LowHigh,
            BindWords = true,
            NonbreakingWords = [ "u", "i" ],
            RemoveSoftHyphens = true,
            NormalizeDiacritics = true,
            Substitutions = [ new( "rn", "m" ) ]
        };
        session.Workspace.TypographyCorrections = preferences;
        var source = session.Project.After!.GetDocumentSource( "book.xhtml" );
        await WithTemporaryProjectAsync( async path =>
        {
            await session.Project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var saved = loaded.Workspace.TypographyCorrections;
            Assert.True( saved.Scope == preferences.Scope && saved.Language == preferences.Language && saved.Quotes == preferences.Quotes && saved is { SmartQuotes: true, BindWords: true, NormalizeDiacritics: true, RemoveSoftHyphens: true } );
            Assert.True( saved.NonbreakingWords.SequenceEqual( preferences.NonbreakingWords ) && saved.Substitutions.SequenceEqual( preferences.Substitutions ) );
            Assert.True( loaded.After!.GetDocumentSource( "book.xhtml" ) == source );
            loaded.Workspace.TypographyCorrections = preferences with
            {
                Language = "invalid language"
            };
            var restored = WorkspaceState.Restore( loaded.Workspace, null, loaded.After, false );
            Assert.True( restored.TypographyCorrections is { SmartQuotes: false, Substitutions.IsEmpty: true } );
        } );
    }
}
