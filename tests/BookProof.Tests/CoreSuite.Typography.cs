namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task TypographyEditing()
    {
        await Test( "Typography quote previews follow explicit language and convention without changing other languages or attributes",
            () =>
            {
                var source = XhtmlSource( "<p lang='en-US' title='&quot;attribute&quot;'>&quot;Don&apos;t <em id='em'>stop</em>&quot; in &apos;99.</p>" +
                                          "<p lang='sr-Latn'>&quot;Reč&quot; O&apos;Nil</p><p lang='fr'>&quot;Mot&quot;</p><p lang=''>\"Unknown\"</p>" );
                foreach ( var ( language, expected ) in new[]
                         {
                             ( "en", "“Don’t stop” in ’99." ), ( "sr-Latn", "„Reč“ O’Nil" ), ( "fr", "«Mot»" )
                         } )
                {
                    var preview = SourceTypography.Preview( source, 0, 0, new()
                    {
                        Scope = TypographyScope.CurrentHtml,
                        Language = language,
                        SmartQuotes = true
                    } );
                    var xml = XDocument.Parse( preview.After );
                    Check( xml.Descendants().Single( element => ( string? ) element.Attribute( "lang" ) == ( language == "en" ? "en-US" : language ) ).Value == expected );
                    Check( preview.Changes.All( change => change.Language.StartsWith( language, StringComparison.Ordinal ) ) );
                    Check( preview.After.Contains( "title='&quot;attribute&quot;'", StringComparison.Ordinal ) && preview.After.Contains( "<em id='em'>", StringComparison.Ordinal ) );
                    Check( preview.After.Contains( "<p lang=''>\"Unknown\"</p>", StringComparison.Ordinal ) );
                }
                var configured = SourceTypography.Preview( source, 0, 0, new()
                {
                    Scope = TypographyScope.CurrentHtml,
                    Language = "fr",
                    SmartQuotes = true,
                    Quotes = QuoteConvention.English
                } );
                Check( configured.After.Contains( "<p lang='fr'>“Mot”</p>", StringComparison.Ordinal ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Nonbreaking word rules cross inline markup and zero-width page markers while protecting note labels code and other languages",
            () =>
            {
                var source = NoteSource( "<p lang='sr-Latn'>u<span id='page' role='doc-pagebreak' aria-label='3'></span> <em id='word'>gradu</em> i selu " +
                                         "<a id='ref' role='doc-noteref' href='#note'>u label</a> u kraju <code>u kodu</code><span lang='en'>u town</span></p>" +
                                         "<aside id='note' role='doc-footnote'><p lang='sr-Latn'>u belešci</p><a role='doc-backlink' href='#ref'>u label</a></aside>" );
                var preview = SourceTypography.Preview( source, 0, 0, new()
                {
                    Scope = TypographyScope.CurrentHtml,
                    Language = "sr",
                    BindWords = true,
                    NonbreakingWords = [ "u" ]
                } );
                var xml = XDocument.Parse( preview.After );
                Check( preview.Changes.Length == 3 && preview.Changes.All( change => change.After == "\u00A0" ) );
                Check( ListElement( xml, "word" ).Value == "gradu" && ListElement( xml, "ref" ).Value == "u label" );
                Check( ListElement( xml, "note" ).Value == "u\u00A0belešciu label" );
                Check( preview.After.Contains( "<code>u kodu</code><span lang='en'>u town</span>", StringComparison.Ordinal ) );
                Check( preview.After.Contains( "<span id='page' role='doc-pagebreak' aria-label='3'></span>", StringComparison.Ordinal ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "NFC OCR and soft-hyphen passes retain inline IDs comments opaque content and exact unrelated source",
            () =>
            {
                var source = XhtmlSource( "<p lang='sr'>c<strong id='accent'>\u030C</strong> <em id='ocr'>r</em>n po&#xAD;red &amp; 😀</p>" +
                                          "<!-- exact --><pre>c\u030C rn po\u00ADred</pre><p lang='en'>rn</p><p lang='sr'>r<img alt='rn'/>n</p>" );
                source = source.Replace( "</head>", "<style><![CDATA[p::after { content: 'rn'; }]]></style></head>", StringComparison.Ordinal );
                var preview = SourceTypography.Preview( source, 0, 0, new()
                {
                    Scope = TypographyScope.CurrentHtml,
                    Language = "sr",
                    NormalizeDiacritics = true,
                    RemoveSoftHyphens = true,
                    Substitutions = [ new( "rn", "m" ) ]
                } );
                var xml = XDocument.Parse( preview.After, LoadOptions.PreserveWhitespace );
                Check( xml.Descendants().First( element => element.Name.LocalName == "p" ).Value == "č m pored & 😀",
                    "Unexpected corrected source: " + preview.After );
                Check( ListElement( xml, "accent" ).Value == "" && ListElement( xml, "ocr" ).Value == "m" );
                Check( preview.Changes.Select( change => change.Rule ).SequenceEqual( new[]
                {
                    TypographyRule.Diacritics, TypographyRule.Substitution, TypographyRule.SoftHyphen
                } ) );
                Check( preview.After.EndsWith( "<!-- exact --><pre>c\u030C rn po\u00ADred</pre><p lang='en'>rn</p><p lang='sr'>r<img alt='rn'/>n</p></body></html>", StringComparison.Ordinal ) );
                Check( preview.After.Contains( "<![CDATA[p::after { content: 'rn'; }]]>", StringComparison.Ordinal ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "A backward typography selection maps through all passes and cannot change surrounding author text",
            () =>
            {
                var source = XhtmlSource( "<p lang='en'>\"Outside\" c\u030C rn co\u00ADpy \"After\"</p>" );
                var start = source.IndexOf( "c\u030C", StringComparison.Ordinal );
                var end = source.IndexOf( " \"After\"", StringComparison.Ordinal );
                var options = new TypographyOptions
                {
                    Language = "en",
                    NormalizeDiacritics = true,
                    RemoveSoftHyphens = true,
                    Substitutions = [ new( "rn", "m" ) ],
                    SmartQuotes = true
                };
                var preview = SourceTypography.Preview( source, end, start, options );
                var result = preview.Result( end, start );
                Check( result.Anchor > result.Active && result.Text[ result.Active .. result.Anchor ] == "č m copy" );
                Check( result.Text.Contains( "\"Outside\"", StringComparison.Ordinal ) && result.Text.Contains( "\"After\"", StringComparison.Ordinal ) );
                var again = SourceTypography.Preview( result.Text, result.Anchor, result.Active, options );
                Check( again.Changes.IsEmpty && again.After == result.Text );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Typography corrections and explicit author characters share draft Undo and lossless export while preserving other drafts Original and PDF",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                session.SetBook( BookSide.Original, await Sample( "original.html" ).ConfigureAwait( false ) );
                session.ReplacePdf( [ 1, 2, 3 ], null, 1, preserveAlignment: false );
                var original = session.Project.Before!.OriginalContent.ToArray();
                var before = session.Project.After!.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                session.UpdateDraft( other, "<html" );
                var baseline = buffer.Draft;
                var caret = baseline.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
                foreach ( var character in Enum.GetValues<AuthorCharacter>() )
                {
                    var result = SourceCharacters.Insert( baseline, caret, caret, character );
                    session.UpdateDraft( buffer, result.Text );
                    Check( result.Anchor == caret + 1 && result.Active == result.Anchor );
                    Check( session.UndoDraft( buffer ) && buffer.Draft == baseline && other.Draft == "<html" );
                    Check( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
                    Check( session.UndoDraft( buffer ) );
                }
                var preview = SourceTypography.Preview( baseline, 0, 0, new()
                {
                    Scope = TypographyScope.CurrentHtml,
                    Language = "en",
                    Substitutions = [ new( "Alpha", "Č😀" ) ]
                } );
                session.UpdateDraft( buffer, preview.After );
                Check( session.UndoDraft( buffer ) && buffer.Draft == baseline && session.RedoDraft( buffer ) );
                session.UpdateDraft( other, other.Baseline );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var reload = await Book.LoadBytesAsync( "typography.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reload.GetDocumentSource( buffer.Path ) == preview.After && session.Project.Before.OriginalContent.SequenceEqual( original ) );
                Check( session.Project.PdfContent.SequenceEqual( new byte[] { 1, 2, 3 } ) );
                Check( before.Where( pair => pair.Key != buffer.Path ).All( pair => reload.Resources[ pair.Key ].SequenceEqual( pair.Value ) ) );
            } ).ConfigureAwait( false );

        await Test( "Typography preferences survive project saving without applying corrections and malformed saved preferences use safe defaults",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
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
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await session.Project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    var saved = loaded.Workspace.TypographyCorrections;
                    Check( saved.Scope == preferences.Scope && saved.Language == preferences.Language && saved.Quotes == preferences.Quotes
                           && saved is { SmartQuotes: true, BindWords: true, NormalizeDiacritics: true, RemoveSoftHyphens: true } );
                    Check( saved.NonbreakingWords.SequenceEqual( preferences.NonbreakingWords ) && saved.Substitutions.SequenceEqual( preferences.Substitutions ) );
                    Check( loaded.After!.GetDocumentSource( "book.xhtml" ) == source );
                    loaded.Workspace.TypographyCorrections = preferences with
                    {
                        Language = "invalid language"
                    };
                    var restored = WorkspaceState.Restore( loaded.Workspace, null, loaded.After, false );
                    Check( restored.TypographyCorrections is { SmartQuotes: false, Substitutions.IsEmpty: true } );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );

        await Test( "Typography rejects ambiguous options entity and surrogate boundaries semantic character targets and cancelled work",
            () =>
            {
                var source = NoteSource( "<p lang='en'>A&amp;😀B<a id='ref' role='doc-noteref' href='#note'>1</a></p><aside id='note' role='doc-footnote'>Note</aside>" );
                var options = new TypographyOptions
                {
                    Scope = TypographyScope.CurrentHtml,
                    Language = "en",
                    SmartQuotes = true
                };
                SourceRejected( () => SourceTypography.Preview( source, 0, 0, new() ) );
                SourceRejected( () => SourceTypography.Preview( source, 0, 0, options with
                {
                    Language = ""
                } ) );
                SourceRejected( () => SourceTypography.Preview( XhtmlSource( "<p>\"Unknown\"</p>" ), 0, 0, options with
                {
                    Language = "xx"
                } ) );
                SourceRejected( () => SourceTypography.Preview( source, 0, 0, options with
                {
                    Substitutions = [ new( "", "x" ) ]
                } ) );
                var entity = source.IndexOf( "&amp;", StringComparison.Ordinal ) + 2;
                SourceRejected( () => SourceTypography.Preview( source, entity, entity + 1, options with
                {
                    Scope = TypographyScope.Selection
                } ) );
                SourceRejected( () => SourceCharacters.Insert( source, entity, entity, AuthorCharacter.NonbreakingSpace ) );
                var surrogate = source.IndexOf( "😀", StringComparison.Ordinal ) + 1;
                SourceRejected( () => SourceCharacters.Insert( source, surrogate, surrogate, AuthorCharacter.SoftHyphen ) );
                var referenceOffset = source.IndexOf( ">1</a>", StringComparison.Ordinal ) + 1;
                SourceRejected( () => SourceCharacters.Insert( source, referenceOffset, referenceOffset, AuthorCharacter.NonbreakingSpace ) );
                SourceRejected( () => SourceTypography.ParseSubstitutions( "invalid rule" ) );
                using var cancellation = new CancellationTokenSource();
                cancellation.Cancel();
                try
                {
                    SourceTypography.Preview( source, 0, 0, options, cancellation.Token );
                    Check( false, "Typography ignored cancellation" );
                }
                catch ( OperationCanceledException )
                {
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
    }
}
