using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task SearchAndHistory()
    {
        // Introduced by 5ba2f3ab "Separate rendered proofreading search from raw EPUB source search" (no issue cited):
        // rendered search finds visible text apart from raw markup, hidden content and invalid source snapshots.
        await Test( "Rendered search separates visible text from raw markup hidden content and invalid source snapshots",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>HeadNeedle</title><link rel='stylesheet' href='../styles/site.css'/></head><body>\r\n<p id='p' title='AttributeNeedle'>A <em>bold</em> &amp; čĆ</p><p hidden='hidden'>HiddenNeedle</p><p class='concealed'>CssNeedle</p><!-- CommentNeedle --><script>ScriptNeedle</script><p>Second Needle</p><p>Third Needle</p><aside epub:type='footnote' id='note'><p>NoteNeedle</p></aside></body></html>";
                var input = new SourceSearchInput( BookSide.Revision, "Text/chapter.xhtml", source, false )
                {
                    RequireXhtml = true
                };
                var resources = new Dictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>>
                {
                    {
                        BookSide.Revision,
                        new Dictionary<string, ImmutableArray<byte>>
                        {
                            {
                                "styles/site.css",
                                [ .. Encoding.UTF8.GetBytes( ".concealed { display: none; }" ) ]
                            }
                        }
                    }
                };
                var rendered = SourceSearch.FindRendered( new[] { input }, "A bold & čĆ", resources );
                var hit = rendered.Matches.Single();
                Check( hit.Line == 2 && source.Substring( hit.Offset, hit.Length ) == "A <em>bold</em> &amp; čĆ" && hit.Excerpt.Contains( "A bold & čĆ" ) );
                Check( hit.Selection is { Anchor.BlockIndex: { }, Active.BlockIndex: { } } selection && selection.Active.TextOffset - selection.Anchor.TextOffset == 11 && selection.Anchor.SourceOffset == hit.Offset && selection.Active.SourceOffset == hit.Offset + hit.Length );
                foreach ( var query in new[]
                         {
                             "AttributeNeedle",
                             "HiddenNeedle",
                             "CssNeedle",
                             "CommentNeedle",
                             "ScriptNeedle",
                             "HeadNeedle",
                             "<em>"
                         } )
                {
                    Check( SourceSearch.Find( new[] { input }, query ).Matches.Count == 1 && SourceSearch.FindRendered( new[] { input }, query, resources ).Matches.Count == 0,
                        query );
                }

                Check( SourceSearch.FindRendered( new[] { input }, "NoteNeedle", resources ).Matches.Count == 1 );
                var limited = SourceSearch.FindRendered( new[] { input }, "Needle", resources, limit: 1 );
                Check( limited is { Truncated: true, Matches.Count: 1 } );
                var broken = input with
                {
                    Path = "broken.xhtml",
                    Source = "<html><broken>"
                };
                var validAndBroken = SourceSearch.FindRendered( new[] { input, broken }, "A bold", resources );
                Check( validAndBroken.Matches.Count == 1 && validAndBroken.SkippedResources.Single().StartsWith( "broken.xhtml:", StringComparison.Ordinal ) );
                var noBlock = input with
                {
                    Source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body>Unsupported direct text</body></html>"
                };
                Check( SourceSearch.FindRendered( new[] { noBlock }, "Unsupported", resources ).Unmapped == 1 );
                var first = input with
                {
                    Path = "first.xhtml",
                    Source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>lastword</p></body></html>"
                };
                var next = input with
                {
                    Path = "next.xhtml",
                    Source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>firstword</p></body></html>"
                };
                var cross = SourceSearch.FindRendered( new[] { first, next }, "lastword\nfirstword", resources );
                Check( cross.Matches.Count == 0 && cross.Unmapped == 1 );
                var original = input with
                {
                    Side = BookSide.Original,
                    ReadOnly = true
                };
                Check( SourceSearch.FindRendered( new[] { original }, "A bold", resources ).Matches.Single().Document.ReadOnly );
                var cr = input with
                {
                    Source = source.Replace( "\r\n", "\r" )
                };
                Check( SourceSearch.FindRendered( new[] { cr }, "A bold", resources ).Matches.Single().Line == 2 && SourceSearch.Find( new[] { cr }, "AttributeNeedle" ).Matches.Single().Line == 2 );
                using var cancel = new CancellationTokenSource();
                cancel.Cancel();
                try
                {
                    SourceSearch.FindRendered( new[] { input }, "Needle", resources, ct: cancel.Token );
                    throw new CheckFailedException( "Ignored search cancellation" );
                }
                catch ( OperationCanceledException )
                {
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        // Introduced by 9a41013f "Add explicit Unicode case word and bounded regex search options" (no issue cited): find
        // options keep Unicode distinctions and bound literal, whole-word, regex and zero-length matching.
        // Issue #501 (TD-54): rendered search gets no resources, so it is given the empty map instead of a dictionary
        // that nothing fills.
        await Test( "Find options preserve Unicode distinctions and bound literal whole-word regex and zero-length matching",
            () =>
            {
                const string text = "Čaj čaj čajnik čaj_2 čaj2 čaj-čaj ć c\u0301 Жж жж";
                var input = new SourceSearchInput( BookSide.Revision, "source.txt", text, false );
                Check( Count( "čaj" ) == 7 && Count( "čaj", new( MatchCase: true ) ) == 6 && Count( "čaj", new( WholeWord: true ) ) == 4 && Count( "čaj", new( true, true ) ) == 3 );
                Check( Count( "ć" ) == 1 && Count( "c", new( WholeWord: true ) ) == 0 && Count( "жж" ) == 2 && Count( "жж", new( MatchCase: true ) ) == 1 );
                Check( Count( "čaj(?:nik|_2|2)", new( UseRegex: true ) ) == 3 && Count( "čaj", new( WholeWord: true, UseRegex: true ) ) == 4 );
                var zero = SourceSearch.Find( new[] { input }, "(?=čaj)", options: new( UseRegex: true ) );
                Check( zero.Matches.Count == 7 && zero.Matches.All( m => m.Length == 0 ) );
                try
                {
                    Count( "[", new( WholeWord: true, UseRegex: true ) );
                    throw new CheckFailedException( "Invalid regex accepted" );
                }
                catch ( ArgumentException )
                {
                }
                var slow = input with
                {
                    Source = new string( 'a', 30000 ) + "!"
                };
                try
                {
                    SourceSearch.Find( new[] { slow }, "^(a+)+$", options: new( UseRegex: true ) );
                    throw new CheckFailedException( "Unbounded regex completed" );
                }
                catch ( System.Text.RegularExpressions.RegexMatchTimeoutException )
                {
                }
                var html = input with
                {
                    Path = "chapter.xhtml",
                    Source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Č<em>aj</em> čajnik</p></body></html>",
                    RequireXhtml = true
                };
                var resources = ImmutableDictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>>.Empty;
                var rendered = SourceSearch.FindRendered( new[] { html }, "čaj", resources, options: new( WholeWord: true ) );
                Check( rendered.Matches is [ { Length: > 3 } ] );
                var caret = SourceSearch.FindRendered( new[] { html }, "(?=Čaj)", resources, options: new( MatchCase: true, UseRegex: true ) );
                Check( caret.Matches is [ { Length: 0 } ] && html.Source[ caret.Matches[ 0 ].Offset ] == 'Č' );
                return Task.CompletedTask;
                int Count( string query, SourceSearchOptions? options = null ) => SourceSearch.Find( new[] { input }, query, options: options ).Matches.Count;
            } ).ConfigureAwait( false );
        // Introduced by 44c49c41 "Preview revision replacements and undo complete draft batches" (no issue cited):
        // replacement previews validate every file, and Undo reverts a whole draft batch without touching committed
        // content.
        await Test( "Replacement previews validate all files and undo a whole draft batch without touching committed content",
            async () =>
            {
                var book = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/revision.epub" ) ) ).ConfigureAwait( false );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                const string body = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>NeedleNeedle čć</p></body></html>";
                var a = session.Open( BookSide.Revision, "book.xhtml" );
                var b = session.Open( BookSide.Revision, "nav.xhtml" );
                session.UpdateDraft( a, body );
                session.UpdateDraft( b, body );
                var original = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
                var plan = session.PreviewReplacement( Hits(), "Čć" );
                Check( plan is { Matches: 4, Edits.Count: 2 } && a.Draft == body && b.Draft == body );
                var undo = session.ApplyReplacement( plan );
                Check( a.Draft.Contains( "ČćČć čć" ) && b.Draft == a.Draft && session.HasDrafts );
                session.ApplyReplacement( undo );
                Check( a.Draft == body && b.Draft == body );
                Check( original.All( r => book.Resources[ r.Key ].SequenceEqual( r.Value ) ) && !session.CanUndo );
                try
                {
                    session.PreviewReplacement( Hits(), "<" );
                    throw new CheckFailedException( "Invalid XHTML preview accepted" );
                }
                catch ( System.Xml.XmlException )
                {
                }
                Check( a.Draft == body && b.Draft == body );
                plan = session.PreviewReplacement( Hits(), "Changed" );
                session.UpdateDraft( b, body + "<!-- newer -->" );
                try
                {
                    session.ApplyReplacement( plan );
                    throw new CheckFailedException( "Stale preview applied" );
                }
                catch ( InvalidOperationException )
                {
                }
                Check( a.Draft == body && b.Draft.EndsWith( "<!-- newer -->", StringComparison.Ordinal ) );
                session.UpdateDraft( b, "<html" );
                plan = session.PreviewReplacement( Hits().Where( hit => hit.Document.Path == a.Path ).ToArray(), "Only" );
                undo = session.ApplyReplacement( plan );
                Check( b is { Draft: "<html", Error: not null } );
                session.ApplyReplacement( undo );
                Check( a.Draft == body && b.Draft == "<html" );
                var readOnly = new SourceSearchMatch( new( BookSide.Original, a.Path, body, true ), 0, 1, 1, 1, "original" );
                try
                {
                    session.PreviewReplacement( [ readOnly ], "X" );
                    throw new CheckFailedException( "Original replacement accepted" );
                }
                catch ( InvalidOperationException )
                {
                }
                session.UpdateDraft( a, body.Replace( "</p>", "</wrong>" ) );
                var malformed = a.Draft;
                var fix = SourceSearch.Find( new[]
                {
                    new SourceSearchInput( BookSide.Revision, a.Path, a.Draft, false )
                }, "wrong" ).Matches;
                undo = session.ApplyReplacement( session.PreviewReplacement( fix, "p" ) );
                Check( a.Error is null );
                session.ApplyReplacement( undo );
                Check( a.Draft == malformed && a.Error is not null );
                session.UpdateDraft( a, body );
                undo = session.ApplyReplacement( session.PreviewReplacement( Hits().Where( hit => hit.Document.Path == a.Path ).ToArray(), "Safe" ) );
                var changed = a.Draft;
                session.UpdateDraft( a, changed + "<!-- typing -->" );
                try
                {
                    session.ApplyReplacement( undo );
                    throw new CheckFailedException( "Undo erased subsequent typing" );
                }
                catch ( InvalidOperationException )
                {
                }
                Check( a.Draft.EndsWith( "<!-- typing -->", StringComparison.Ordinal ) );
                return;

                SourceSearchMatch[] Hits() => SourceSearch.Find( new[]
                    {
                        new SourceSearchInput( BookSide.Revision, a.Path, a.Draft, false ),
                        new SourceSearchInput( BookSide.Revision, b.Path, b.Draft, false )
                    },
                    "Needle" ).Matches.ToArray();
            } ).ConfigureAwait( false );
        // Issue #159 (FIND-06): replacement preserves structure and produces clear errors; this protects the
        // tokenization it relies on, which keeps supplementary scalars and never normalizes isolated surrogate halves.
        await Test( "Projection tokenization retains supplementary scalars and never normalizes isolated surrogate halves",
            async () =>
            {
                const string raw = "Čaj 😀 𐐀 e\u0301";
                var tokens = TextProjection.Tokenize( raw, new() );
                Check( tokens is [ _, { Value: "😀" }, { Value: "𐐀" }, { Key: "é" } ] );
                Check( tokens.All( token => raw.Substring( token.Start, token.Length ) == token.Value ) && tokens[ 1 ].Length == 2 && tokens[ 2 ].Length == 2 );
                var malformed = TextProjection.Tokenize( "bad\uD83D", new() );
                Check( malformed.Last().Value == "\uD83D" && malformed.Last().Key == "\uD83D" );
                Check( Compare( await Html( "<p>Čaj 😀</p>" ).ConfigureAwait( false ), await Html( "<p>Čaj 😃</p>" ).ConfigureAwait( false ) ).Changes.Count == 1 );
            } ).ConfigureAwait( false );
        // Issue #159 (FIND-06): replacement across inline tags preserves structure; this protects inline markup, hidden
        // text, entities and references byte for byte.
        await Test( "Rendered replacement preserves inline markup hidden text entities and references byte for byte",
            async () =>
            {
                var ( book, session, buffer ) = await RevisionDocumentSession().ConfigureAwait( false );
                const string body = "<p id='p' data-keep='x > y'>A <em id='e'>bo<strong>ld</strong></em><span hidden='hidden'>SECRET</span> &amp; Čć <a id='page12' role='doc-pagebreak' aria-label='12'>12</a>end<a id='ref' href='#note' epub:type='noteref'>1</a></p>";
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head/><body>" + body + "<!-- keep comment --><aside id='note' epub:type='footnote'><p>Note <em>body</em> &amp; stuff<a href='#ref' epub:type='backlink'>Back</a></p></aside></body></html>";
                session.UpdateDraft( buffer, source );
                var committed = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
                var resources = new Dictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>>
                {
                    {
                        BookSide.Revision,
                        book.Resources
                    }
                };
                var hit = Find( "A bold & Čć end" ).Matches.Single();
                Check( hit.TextRanges is { Count: 5 }, "Expected individual visible text contributions" );
                const string replacement = "New <&> 😀";
                var plan = session.PreviewReplacement( [ hit ], replacement );
                var expectedBody = "<p id='p' data-keep='x > y'>" + System.Net.WebUtility.HtmlEncode( replacement ) + "<em id='e'><strong></strong></em><span hidden='hidden'>SECRET</span><a id='page12' role='doc-pagebreak' aria-label='12'>12</a><a id='ref' href='#note' epub:type='noteref'>1</a></p>";
                Check( plan.Edits.Single().After == source.Replace( body, expectedBody ), "Inline source or skipped content changed" );
                var undo = session.ApplyReplacement( plan );
                session.ApplyReplacement( undo );
                Check( buffer.Draft == source );
                hit = Find( "Note body & stuff" ).Matches.Single();
                undo = session.ApplyReplacement( session.PreviewReplacement( [ hit ], "Changed note" ) );
                Check( buffer.Draft.Contains( "<p>Changed note<em></em><a href='#ref' epub:type='backlink'>Back</a></p>" ) );
                session.ApplyReplacement( undo );
                session.UpdateDraft( buffer, source.Replace( body, "<p>repeat<b id='one'>word</b>repeat<b id='two'>word</b></p>" ) );
                var repeated = buffer.Draft;
                var hits = Find( "repeatword" ).Matches;
                Check( hits.Count == 2 );
                undo = session.ApplyReplacement( session.PreviewReplacement( hits, "X" ) );
                Check( buffer.Draft.Contains( "<p>X<b id='one'></b>X<b id='two'></b></p>" ) );
                session.ApplyReplacement( undo );
                Check( buffer.Draft == repeated );
                session.UpdateDraft( buffer, source.Replace( body, "<p>First\r\n<em>second</em>&#13;last</p>" ) );
                hits = Find( "First\nsecond\rlast" ).Matches;
                Check( hits is [ { TextRanges: not null } ] );
                session.ApplyReplacement( session.PreviewReplacement( hits, "Line" ) );
                Check( buffer.Draft.Contains( "<p>Line<em></em></p>" ) );
                Check( committed.All( r => book.Resources[ r.Key ].SequenceEqual( r.Value ) ), "Replacement changed committed book bytes" );
                return;

                SourceSearchResult Find( string query, SourceSearchOptions? settings = null ) => SourceSearch.FindRendered( [ new( BookSide.Revision, buffer.Path, buffer.Draft, false )
                {
                    RequireXhtml = true
                } ], query, resources, options: settings );
            } ).ConfigureAwait( false );
        // Introduced by 2006166f "Preserve inline source structure during rendered text replacement" (no issue cited):
        // replacement refuses generated gaps, cross-file ranges, partial scalars and unsupported regex substitutions.
        // Issue #501 (TD-54): rendered search gets no resources, so it is given the empty map instead of a dictionary
        // that nothing fills.
        await Test( "Replacement refuses generated gaps cross-file ranges partial scalars and unsupported regex substitutions",
            async () =>
            {
                var ( _, session, buffer ) = await RevisionDocumentSession().ConfigureAwait( false );
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Needle &amp; &#x1F600; 😀</p><p>Next</p></body></html>";
                session.UpdateDraft( buffer, source );
                var resources = ImmutableDictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>>.Empty;

                Reject( Rendered( "😀\nNext" ).Matches, "X", "generated separator" );
                var partial = Rendered( "\uD83D", new( UseRegex: true ) ).Matches.Where( m => m.TextRanges is null ).ToArray();
                Check( partial.Length == 1 );
                Reject( partial, "X", "partial text boundary" );
                var split = SourceSearch.Find( [ Input() ], "\uD83D", options: new( UseRegex: true ) ).Matches;
                Reject( split, "X", "Unicode scalar" );
                var regex = SourceSearch.Find( [ Input() ], "Needle", options: new( UseRegex: true ) ).Matches;
                foreach ( var replacement in new[]
                         {
                             "$1",
                             "${name}",
                             "$&",
                             "$$",
                             "$`",
                             "$'",
                             "$+",
                             "$_"
                         } )
                {
                    Reject( regex, replacement, "substitutions are not supported" );
                }

                var literal = SourceSearch.Find( [ Input() ], "Needle" ).Matches;
                Check( session.PreviewReplacement( literal, "$1" ).Edits.Single().After.Contains( "$1" ) );
                var inline = Rendered( "Needle &" ).Matches.Single();
                var across = inline with
                {
                    Selection = inline.Selection! with
                    {
                        Active = inline.Selection!.Active with
                        {
                            Path = "nav.xhtml"
                        }
                    }
                };
                Reject( [ across ], "X", "file boundaries" );
                var caret = Rendered( "(?=😀)", new( UseRegex: true ) ).Matches;
                Check( caret.Count == 2 && caret.All( hit => hit.TextRanges is { Count: 1 } ) );
                var undo = session.ApplyReplacement( session.PreviewReplacement( caret, "X" ) );
                Check( buffer.Draft.Contains( "X&#x1F600; X😀" ) );
                session.ApplyReplacement( undo );
                Check( buffer.Draft == source );
                var foreign = Input() with
                {
                    Path = "next.xhtml",
                    Source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Firstword</p></body></html>"
                };
                var boundary = SourceSearch.FindRendered( [ Input(), foreign ], "Next\nFirstword", resources );
                Check( boundary.Matches.Count == 0 && boundary.Unmapped == 1 );
                return;

                SourceSearchInput Input() => new( BookSide.Revision, buffer.Path, buffer.Draft, false )
                {
                    RequireXhtml = true
                };

                SourceSearchResult Rendered( string query, SourceSearchOptions? options = null ) => SourceSearch.FindRendered( [ Input() ], query, resources, options: options );

                void Reject( IReadOnlyList<SourceSearchMatch> hits, string replacement, string message )
                {
                    try
                    {
                        session.PreviewReplacement( hits, replacement );
                        throw new CheckFailedException( "Unsafe replacement accepted" );
                    }
                    catch ( InvalidOperationException ex )
                    {
                        Check( ex.Message.Contains( message ), ex.Message );
                    }
                    Check( buffer.Draft == source );
                }
            } ).ConfigureAwait( false );
        // Introduced by b6e06da8 "Share document draft undo history between Code Design and Split" (no issue cited): shared
        // draft history restores valid previews through invalid edits and clears Redo only on a new branch.
        await Test( "Shared draft history restores valid previews through invalid edits and clears redo only on a new branch",
            async () =>
            {
                var book = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/revision.epub" ) ) ).ConfigureAwait( false );
                var original = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/original.html" ) ) ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    Before = original
                } );
                session.SetBook( BookSide.Revision, book );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var baseline = buffer.Draft;
                var other = session.Open( BookSide.Revision, "nav.xhtml" );
                session.UpdateDraft( other, "<html" );
                var a = baseline.Replace( "OCR error", "First" );
                var b = baseline.Replace( "OCR error", "Second" );
                session.UpdateDraft( buffer, a );
                session.UpdateDraft( buffer, "<html" );
                session.UpdateDraft( buffer, b );
                var revision = buffer.Revision;
                Check( session.UndoDraft( buffer ) && buffer is { Draft: "<html", Error: not null } && buffer.ValidPreview == a && buffer.Revision > revision );
                Check( session.UndoDraft( buffer ) && buffer.Draft == a && buffer.Error is null && buffer.ValidPreview == a );
                Check( session.UndoDraft( buffer ) && buffer.Draft == baseline && buffer is { Modified: false, CanUndo: false, CanRedo: true } && other.Draft == "<html" );
                Check( session.RedoDraft( buffer ) && buffer.Draft == a );
                session.UpdateDraft( buffer, a );
                Check( buffer.CanRedo );
                session.UpdateDraft( buffer, b );
                Check( !buffer.CanRedo );
                Check( session.UndoDraft( buffer ) && buffer.Draft == a );
                buffer.Discard();
                Check( buffer.Draft == baseline && buffer is { CanUndo: false, CanRedo: false } );
                Check( !session.UndoDraft( buffer ) );
                var readOnly = session.Open( BookSide.Original, original.Documents[ 0 ].Path );
                try
                {
                    session.UndoDraft( readOnly );
                    throw new CheckFailedException( "Original draft history was writable" );
                }
                catch ( InvalidOperationException )
                {
                }
                Check( readOnly is { CanUndo: false, CanRedo: false } );
                var foreign = new EditingSession();
                try
                {
                    foreign.UndoDraft( buffer );
                    throw new CheckFailedException( "Foreign buffer accepted" );
                }
                catch ( InvalidOperationException )
                {
                }
            } ).ConfigureAwait( false );
        // Issue #160 (MODE-08): Code, Design and Split share one document session and one dirty/Undo model; this protects
        // Apply as a boundary of the draft history that keeps only the text typed while the drafts were applied.
        await Test( "Draft history forms a commit boundary and retains only unapplied concurrent text after Apply",
            async () =>
            {
                var ( _, session, buffer ) = await RevisionDocumentSession().ConfigureAwait( false );
                var baseline = buffer.Draft;
                session.UpdateDraft( buffer, baseline.Replace( "OCR error", "Committed edit" ) );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( buffer is { CanUndo: false, CanRedo: false, Modified: false } && session.CanUndo );
                await session.UndoAsync().ConfigureAwait( false );
                Check( buffer.Draft == baseline && !buffer.CanUndo );
                await session.RedoAsync().ConfigureAwait( false );
                Check( buffer.Draft.Contains( "Committed edit" ) && !buffer.CanUndo );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "Committed edit", "Staged edit" ) );
                var staged = buffer.Draft;
                var ( pending, resume ) = await StartWithDeferredContinuation( () => session.ApplyDraftsAsync() ).ConfigureAwait( false );
                session.UpdateDraft( buffer, staged.Replace( "Staged edit", "Later typing" ) );
                resume();
                await pending.ConfigureAwait( false );
                Check( buffer.Baseline == staged && buffer.Draft.Contains( "Later typing" ) && buffer is { Modified: true, CanUndo: true } );
                Check( session.UndoDraft( buffer ) && buffer.Draft == staged && !buffer.Modified );
                Check( buffer is { CanUndo: false, CanRedo: true } );
                Check( session.RedoDraft( buffer ) && buffer.Draft.Contains( "Later typing" ) );
            } ).ConfigureAwait( false );
        // Introduced by 40987858 "Reject stale book transactions and stage drafts off the UI thread" (no issue cited):
        // applying drafts to a book that changed after staging is refused and keeps both the draft and the newer resource.
        await Test( "Apply rejects a stale staged book and retains both the draft and the newer resource",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var draft = buffer.Draft.Replace( "OCR error", "Pending edit" );
                session.UpdateDraft( buffer, draft );

                var ( apply, resume ) = await StartWithDeferredContinuation( () => session.ApplyDraftsAsync() ).ConfigureAwait( false );
                book.Resources[ "updated.txt" ] = [ 1, 2, 3 ];
                resume();
                try
                {
                    await apply.ConfigureAwait( false );
                    throw new CheckFailedException( "Apply replaced the newer committed book." );
                }
                catch ( InvalidOperationException error )
                {
                    Check( error.Message == ErrorText.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
                }

                Check( ReferenceEquals( session.Project.After, book ) && book.Resources.ContainsKey( "updated.txt" ) );
                Check( buffer.Draft == draft && buffer.Modified && !session.CanUndo );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( session.Project.After!.Resources.ContainsKey( "updated.txt" ) && !buffer.Modified && session.CanUndo );
            } ).ConfigureAwait( false );
        // Issue #160 (MODE-08): each source buffer owns a bounded minimal-patch draft history shared by Code, Design and
        // Split; this protects the bound on retained edits, kept without whole document snapshots.
        await Test( "Shared draft history bounds retained edits without retaining whole valid document snapshots",
            async () =>
            {
                var ( _, session, buffer ) = await RevisionDocumentSession().ConfigureAwait( false );
                var baseline = buffer.Draft;
                for ( var i = 0; i < 300; i ++ )
                {
                    session.UpdateDraft( buffer, baseline + $"<!-- {i} -->" );
                }

                var count = 0;
                while ( session.UndoDraft( buffer ) )
                {
                    count ++;
                }

                Check( count == 256 && buffer is { CanUndo: false, CanRedo: true, Modified: true } );
                while ( session.RedoDraft( buffer ) )
                {
                }
                Check( buffer.Draft == baseline + "<!-- 299 -->" );
            } ).ConfigureAwait( false );
    }

    /// <summary>A session over the revision sample with its book.xhtml open, where the replacement and history checks start.</summary>
    private static async Task<( Book Book, EditingSession Session, SourceBuffer Buffer )> RevisionDocumentSession()
    {
        var book = await Sample( "revision.epub" ).ConfigureAwait( false );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        return ( book, session, session.Open( BookSide.Revision, "book.xhtml" ) );
    }

    private static readonly TimeSpan DeferredContinuationTimeout = TimeSpan.FromSeconds( 10 );

    /// <summary>Holds the continuation after the worker stage so a test acts as the owner thread between staging and commit.</summary>
    private static async Task<( Task Operation, Action Resume )> StartWithDeferredContinuation( Func<Task> start )
    {
        var context = new DeferredContinuation();
        var previous = SynchronizationContext.Current;
        Task operation;
        try
        {
            SynchronizationContext.SetSynchronizationContext( context );
            operation = start();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext( previous );
        }

        return ( operation, await context.Pending.Task.WaitAsync( DeferredContinuationTimeout ).ConfigureAwait( false ) );
    }

    private sealed class DeferredContinuation : SynchronizationContext
    {
        internal TaskCompletionSource<Action> Pending { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );

        public override void Post( SendOrPostCallback callback, object? state ) => Pending.SetResult( () => callback( state ) );
    }
}
