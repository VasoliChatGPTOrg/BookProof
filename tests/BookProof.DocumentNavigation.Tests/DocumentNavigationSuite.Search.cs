using System.Collections.Immutable;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.DocumentNavigation.Tests;

public sealed partial class DocumentNavigationSuite
{
    // Issue #111 (FIND-01): search states what it targets; this protects literal source search with Unicode
    // offsets, case rules and the actual line positions of its matches.
    [ Fact( DisplayName = "Literal source search preserves Unicode offsets, case rules and actual line positions" ) ]
    public void SearchesLiteralSource()
    {
        const string source = "<p>😀 č ć</p>\r\n<p>Č ć Ж</p>";
        var input = new SourceSearchInput( BookSide.Original, "text.xhtml", source, true );
        var result = SourceSearch.Find( [ input ], "Č ć", ct: TestContext.Current.CancellationToken );
        Assert.True( result.Matches.Count == 2 && !result.Truncated );
        Assert.True( result.Matches[ 0 ].Offset == source.IndexOf( "č ć", StringComparison.Ordinal ) && result.Matches[ 1 ] is { Line: 2, Column: 4 } );
        Assert.True( result.Matches.All( m => m.Document.ReadOnly && source.Substring( m.Offset, m.Length ).Equals( "č ć", StringComparison.OrdinalIgnoreCase ) ) );
        Assert.True( SourceSearch.Find( [ input ], "c c", ct: TestContext.Current.CancellationToken ).Matches.Count == 0 && SourceSearch.Find( [ input ], "c\u030c", ct: TestContext.Current.CancellationToken ).Matches.Count == 0 );
    }

    // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
    [ Fact( DisplayName = "Source search never crosses resources and identifies truncated or cancelled work" ) ]
    public void BoundsSearchPerResource()
    {
        var inputs = new[]
        {
            new SourceSearchInput( BookSide.Revision, "one.xhtml", "first needle needle", false ),
            new SourceSearchInput( BookSide.Revision, "two.xhtml", "second needle", false )
        };
        Assert.True( SourceSearch.Find( inputs, "first needle needle second", ct: TestContext.Current.CancellationToken ).Matches.Count == 0 );
        var limited = SourceSearch.Find( inputs, "needle", 2, ct: TestContext.Current.CancellationToken );
        Assert.True( limited is { Truncated: true, Matches.Count: 2 } && limited.Matches.All( m => m.Document.Path == "one.xhtml" ) );
        Assert.True( SourceSearch.Find( inputs, "", 2, ct: TestContext.Current.CancellationToken ).Matches.Count == 0 );
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var stopped = false;
        try
        {
            SourceSearch.Find( inputs, "needle", ct: cancelled.Token );
        }
        catch ( OperationCanceledException )
        {
            stopped = true;
        }

        Assert.True( stopped );
    }

    // #684 and #667 transfer the original CoreSuite.ResourceEditing scenario to its package.
    [ Fact( DisplayName = "Raw CSS replacement validates resource syntax and originals and binary assets remain read only" ) ]
    public async Task ValidatesCssReplacement()
    {
        var book = await ResourceBook();
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        session.SetBook( BookSide.Original, await ResourceBook() );
        var css = session.Open( BookSide.Revision, "theme.css" );
        var input = new SourceSearchInput( BookSide.Revision, css.Path, css.Draft, css.ReadOnly )
        {
            RequireXhtml = false
        };
        var matches = SourceSearch.Find( [ input ], "18px", ct: TestContext.Current.CancellationToken ).Matches;
        var plan = session.PreviewReplacement( matches, "24px" );
        session.ApplyReplacement( plan );
        Assert.True( css.Draft.Contains( "24px", StringComparison.Ordinal ) && css.Error is null );
        Assert.True( session.UndoDraft( css ) && css.Draft == css.Baseline );
        Assert.True( session.Open( BookSide.Original, css.Path ).ReadOnly );
        Assert.True( session.Open( BookSide.Original, "book.opf" ).ReadOnly );
        Assert.True( !session.CanEditSource( BookSide.Revision, "asset.bin" ) );
    }

    // Introduced by 5ba2f3ab "Separate rendered proofreading search from raw EPUB source search" (no issue cited):
    // rendered search finds visible text apart from raw markup, hidden content and invalid source snapshots.
    [ Fact( DisplayName = "Rendered search separates visible text from raw markup hidden content and invalid source snapshots" ) ]
    public void SeparatesRenderedText()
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
                        [ .. ".concealed { display: none; }"u8 ]
                    }
                }
            }
        };
        var rendered = SourceSearch.FindRendered( new[] { input }, "A bold & čĆ", resources, ct: TestContext.Current.CancellationToken );
        var hit = rendered.Matches.Single();
        Assert.True( hit.Line == 2 && source.Substring( hit.Offset, hit.Length ) == "A <em>bold</em> &amp; čĆ" && hit.Excerpt.Contains( "A bold & čĆ" ) );
        Assert.True( hit.Selection is { Anchor.BlockIndex: not null, Active.BlockIndex: not null } selection && selection.Active.TextOffset - selection.Anchor.TextOffset == 11 && selection.Anchor.SourceOffset == hit.Offset && selection.Active.SourceOffset == hit.Offset + hit.Length );
        foreach ( var query in new[]
        {
            "AttributeNeedle",
            "HiddenNeedle",
            "CssNeedle",
            "CommentNeedle",
            "ScriptNeedle",
            "HeadNeedle",
            "<em>"
        }

        )
        {
            Assert.True( SourceSearch.Find( new[] { input }, query, ct: TestContext.Current.CancellationToken ).Matches.Count == 1 && SourceSearch.FindRendered( new[] { input }, query, resources, ct: TestContext.Current.CancellationToken ).Matches.Count == 0,
                query );
        }

        Assert.True( SourceSearch.FindRendered( new[] { input }, "NoteNeedle", resources, ct: TestContext.Current.CancellationToken ).Matches.Count == 1 );
        var limited = SourceSearch.FindRendered( new[] { input }, "Needle", resources, limit: 1, ct: TestContext.Current.CancellationToken );
        Assert.True( limited is { Truncated: true, Matches.Count: 1 } );
        var broken = input with
        {
            Path = "broken.xhtml",
            Source = "<html><broken>"
        };
        var validAndBroken = SourceSearch.FindRendered( new[] { input, broken }, "A bold", resources, ct: TestContext.Current.CancellationToken );
        Assert.True( validAndBroken.Matches.Count == 1 && validAndBroken.SkippedResources.Single().StartsWith( "broken.xhtml:", StringComparison.Ordinal ) );
        var noBlock = input with
        {
            Source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body>Unsupported direct text</body></html>"
        };
        Assert.True( SourceSearch.FindRendered( new[] { noBlock }, "Unsupported", resources, ct: TestContext.Current.CancellationToken ).Unmapped == 1 );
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
        var cross = SourceSearch.FindRendered( new[] { first, next }, "lastword\nfirstword", resources, ct: TestContext.Current.CancellationToken );
        Assert.True( cross.Matches.Count == 0 && cross.Unmapped == 1 );
        var original = input with
        {
            Side = BookSide.Original,
            ReadOnly = true
        };
        Assert.True( SourceSearch.FindRendered( new[] { original }, "A bold", resources, ct: TestContext.Current.CancellationToken ).Matches.Single().Document.ReadOnly );
        var cr = input with
        {
            Source = source.Replace( "\r\n", "\r" )
        };
        Assert.True( SourceSearch.FindRendered( new[] { cr }, "A bold", resources, ct: TestContext.Current.CancellationToken ).Matches.Single().Line == 2 && SourceSearch.Find( new[] { cr }, "AttributeNeedle", ct: TestContext.Current.CancellationToken ).Matches.Single().Line == 2 );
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
    }

    // Introduced by 9a41013f "Add explicit Unicode case word and bounded regex search options" (no issue cited): find
    // options keep Unicode distinctions and bound literal, whole-word, regex and zero-length matching.
    // Issue #501 (TD-54): rendered search gets no resources, so it is given the empty map instead of a dictionary
    // that nothing fills.
    [ Fact( DisplayName = "Find options preserve Unicode distinctions and bound literal whole-word regex and zero-length matching" ) ]
    public void AppliesFindOptions()
    {
        const string text = "Čaj čaj čajnik čaj_2 čaj2 čaj-čaj ć c\u0301 Жж жж";
        var input = new SourceSearchInput( BookSide.Revision, "source.txt", text, false );
        Assert.True( Count( "čaj" ) == 7 && Count( "čaj", new( MatchCase: true ) ) == 6 && Count( "čaj", new( WholeWord: true ) ) == 4 && Count( "čaj", new( true, true ) ) == 3 );
        Assert.True( Count( "ć" ) == 1 && Count( "c", new( WholeWord: true ) ) == 0 && Count( "жж" ) == 2 && Count( "жж", new( MatchCase: true ) ) == 1 );
        Assert.True( Count( "čaj(?:nik|_2|2)", new( UseRegex: true ) ) == 3 && Count( "čaj", new( WholeWord: true, UseRegex: true ) ) == 4 );
        var zero = SourceSearch.Find( new[] { input }, "(?=čaj)", options: new( UseRegex: true ), ct: TestContext.Current.CancellationToken );
        Assert.True( zero.Matches.Count == 7 && zero.Matches.All( m => m.Length == 0 ) );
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
            SourceSearch.Find( new[] { slow }, "^(a+)+$", options: new( UseRegex: true ), ct: TestContext.Current.CancellationToken );
            throw new CheckFailedException( "Unbounded regex completed" );
        }
        catch ( RegexMatchTimeoutException )
        {
        }

        var html = input with
        {
            Path = "chapter.xhtml",
            Source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Č<em>aj</em> čajnik</p></body></html>",
            RequireXhtml = true
        };
        var resources = ImmutableDictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>>.Empty;
        var rendered = SourceSearch.FindRendered( new[] { html }, "čaj", resources, options: new( WholeWord: true ), ct: TestContext.Current.CancellationToken );
        Assert.True( rendered.Matches is [ { Length: > 3 } ] );
        var caret = SourceSearch.FindRendered( new[] { html }, "(?=Čaj)", resources, options: new( MatchCase: true, UseRegex: true ), ct: TestContext.Current.CancellationToken );
        Assert.True( caret.Matches is [ { Length: 0 } ] && html.Source[ caret.Matches[ 0 ].Offset ] == 'Č' );
        return;
        int Count( string query, SourceSearchOptions? options = null ) => SourceSearch.Find( new[] { input }, query, options: options, ct: TestContext.Current.CancellationToken ).Matches.Count;
    }

    // Introduced by 44c49c41 "Preview revision replacements and undo complete draft batches" (no issue cited):
    // replacement previews validate every file, and Undo reverts a whole draft batch without touching committed
    // content.
    [ Fact( DisplayName = "Replacement previews validate all files and undo a whole draft batch without touching committed content" ) ]
    public async Task UndoesDraftBatch()
    {
        var book = await LoadSourceSample( "revision.epub" );
        var session = RevisionSession( book );
        const string body = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>NeedleNeedle čć</p></body></html>";
        var a = session.Open( BookSide.Revision, "book.xhtml" );
        var b = session.Open( BookSide.Revision, "nav.xhtml" );
        session.UpdateDraft( a, body );
        session.UpdateDraft( b, body );
        var original = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
        var plan = session.PreviewReplacement( Hits(), "Čć" );
        Assert.True( plan is { Matches: 4, Edits.Count: 2 } && a.Draft == body && b.Draft == body );
        // #650 and #684. Even two sessions sharing one book cannot exchange replacement plans.
        var other = RevisionSession( book );
        try
        {
            other.ApplyReplacement( plan );
            throw new CheckFailedException( "Replacement crossed sessions" );
        }
        catch ( BookOperationRefusedException )
        {
            Assert.True( !other.HasDrafts && a.Draft == body && b.Draft == body );
        }

        var undo = session.ApplyReplacement( plan );
        Assert.True( a.Draft.Contains( "ČćČć čć" ) && b.Draft == a.Draft && session.HasDrafts );
        session.ApplyReplacement( undo );
        Assert.True( a.Draft == body && b.Draft == body );
        Assert.True( original.All( r => book.Resources[ r.Key ].SequenceEqual( r.Value ) ) && !session.CanUndo );
        try
        {
            session.PreviewReplacement( Hits(), "<" );
            throw new CheckFailedException( "Invalid XHTML preview accepted" );
        }
        catch ( XmlException )
        {
        }

        Assert.True( a.Draft == body && b.Draft == body );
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

        Assert.True( a.Draft == body && b.Draft.EndsWith( "<!-- newer -->", StringComparison.Ordinal ) );
        session.UpdateDraft( b, "<html" );
        plan = session.PreviewReplacement( Hits().Where( hit => hit.Document.Path == a.Path ).ToArray(), "Only" );
        undo = session.ApplyReplacement( plan );
        Assert.True( b is { Draft: "<html", Error: not null } );
        session.ApplyReplacement( undo );
        Assert.True( a.Draft == body && b.Draft == "<html" );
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
        }, "wrong", ct: TestContext.Current.CancellationToken ).Matches;
        undo = session.ApplyReplacement( session.PreviewReplacement( fix, "p" ) );
        Assert.True( a.Error is null );
        session.ApplyReplacement( undo );
        Assert.True( a.Draft == malformed && a.Error is not null );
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

        Assert.EndsWith( "<!-- typing -->", a.Draft, StringComparison.Ordinal );
        return;
        SourceSearchMatch[] Hits() => [ .. SourceSearch.Find( new[]
        {
            new SourceSearchInput( BookSide.Revision, a.Path, a.Draft, false ), new SourceSearchInput( BookSide.Revision, b.Path, b.Draft, false )
        },
            "Needle",
            ct:TestContext.Current.CancellationToken ).Matches ];
    }

    // Issue #159 (FIND-06): replacement across inline tags preserves structure; this protects inline markup, hidden
    // text, entities and references byte for byte.
    [ Fact( DisplayName = "Rendered replacement preserves inline markup hidden text entities and references byte for byte" ) ]
    public async Task PreservesInlineMarkup()
    {
        var ( book, session, buffer ) = await RevisionDocumentSession();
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
        Assert.True( hit.TextRanges is { Count: 5 }, "Expected individual visible text contributions" );
        const string replacement = "New <&> 😀";
        var plan = session.PreviewReplacement( [ hit ], replacement );
        var expectedBody = "<p id='p' data-keep='x > y'>" + WebUtility.HtmlEncode( replacement ) + "<em id='e'><strong></strong></em><span hidden='hidden'>SECRET</span><a id='page12' role='doc-pagebreak' aria-label='12'>12</a><a id='ref' href='#note' epub:type='noteref'>1</a></p>";
        Assert.True( plan.Edits.Single().After == source.Replace( body, expectedBody ), "Inline source or skipped content changed" );
        var undo = session.ApplyReplacement( plan );
        session.ApplyReplacement( undo );
        Assert.True( buffer.Draft == source );
        hit = Find( "Note body & stuff" ).Matches.Single();
        undo = session.ApplyReplacement( session.PreviewReplacement( [ hit ], "Changed note" ) );
        Assert.Contains( "<p>Changed note<em></em><a href='#ref' epub:type='backlink'>Back</a></p>", buffer.Draft );
        session.ApplyReplacement( undo );
        session.UpdateDraft( buffer, source.Replace( body, "<p>repeat<b id='one'>word</b>repeat<b id='two'>word</b></p>" ) );
        var repeated = buffer.Draft;
        var hits = Find( "repeatword" ).Matches;
        Assert.True( hits.Count == 2 );
        undo = session.ApplyReplacement( session.PreviewReplacement( hits, "X" ) );
        Assert.Contains( "<p>X<b id='one'></b>X<b id='two'></b></p>", buffer.Draft );
        session.ApplyReplacement( undo );
        Assert.True( buffer.Draft == repeated );
        session.UpdateDraft( buffer, source.Replace( body, "<p>First\r\n<em>second</em>&#13;last</p>" ) );
        hits = Find( "First\nsecond\rlast" ).Matches;
        Assert.True( hits is [ { TextRanges: not null } ] );
        session.ApplyReplacement( session.PreviewReplacement( hits, "Line" ) );
        Assert.Contains( "<p>Line<em></em></p>", buffer.Draft );
        Assert.True( committed.All( r => book.Resources[ r.Key ].SequenceEqual( r.Value ) ), "Replacement changed committed book bytes" );
        return;
        SourceSearchResult Find( string query, SourceSearchOptions? settings = null ) => SourceSearch.FindRendered( [ new( BookSide.Revision, buffer.Path, buffer.Draft, false )
        {
            RequireXhtml = true
        } ], query, resources, options: settings, ct: TestContext.Current.CancellationToken );
    }

    // Introduced by 2006166f "Preserve inline source structure during rendered text replacement" (no issue cited):
    // replacement refuses generated gaps, cross-file ranges, partial scalars and unsupported regex substitutions.
    // Issue #501 (TD-54): rendered search gets no resources, so it is given the empty map instead of a dictionary
    // that nothing fills.
    [ Fact( DisplayName = "Replacement refuses generated gaps cross-file ranges partial scalars and unsupported regex substitutions" ) ]
    public async Task RejectsAmbiguousReplacement()
    {
        var ( _, session, buffer ) = await RevisionDocumentSession();
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Needle &amp; &#x1F600; 😀</p><p>Next</p></body></html>";
        session.UpdateDraft( buffer, source );
        var resources = ImmutableDictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>>.Empty;
        Reject( Rendered( "😀\nNext" ).Matches, "X", "generated separator" );
        var partial = Rendered( "\uD83D", new( UseRegex: true ) ).Matches.Where( m => m.TextRanges is null ).ToArray();
        Assert.True( partial.Length == 1 );
        Reject( partial, "X", "partial text boundary" );
        var split = SourceSearch.Find( [ Input() ], "\uD83D", options: new( UseRegex: true ), ct: TestContext.Current.CancellationToken ).Matches;
        Reject( split, "X", "Unicode scalar" );
        var regex = SourceSearch.Find( [ Input() ], "Needle", options: new( UseRegex: true ), ct: TestContext.Current.CancellationToken ).Matches;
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
        }

        )
        {
            Reject( regex, replacement, "substitutions are not supported" );
        }

        var literal = SourceSearch.Find( [ Input() ], "Needle", ct: TestContext.Current.CancellationToken ).Matches;
        Assert.Contains( "$1", session.PreviewReplacement( literal, "$1" ).Edits.Single().After );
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
        Assert.True( caret.Count == 2 && caret.All( hit => hit.TextRanges is { Count: 1 } ) );
        var undo = session.ApplyReplacement( session.PreviewReplacement( caret, "X" ) );
        Assert.Contains( "X&#x1F600; X😀", buffer.Draft );
        session.ApplyReplacement( undo );
        Assert.True( buffer.Draft == source );
        var foreign = Input() with
        {
            Path = "next.xhtml",
            Source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Firstword</p></body></html>"
        };
        var boundary = SourceSearch.FindRendered( [ Input(), foreign ], "Next\nFirstword", resources, ct: TestContext.Current.CancellationToken );
        Assert.True( boundary.Matches.Count == 0 && boundary.Unmapped == 1 );
        return;
        SourceSearchInput Input() => new( BookSide.Revision, buffer.Path, buffer.Draft, false )
        {
            RequireXhtml = true
        };
        SourceSearchResult Rendered( string query, SourceSearchOptions? options = null ) => SourceSearch.FindRendered( [ Input() ], query, resources, options: options, ct: TestContext.Current.CancellationToken );
        void Reject( IReadOnlyList<SourceSearchMatch> hits, string replacement, string message )
        {
            try
            {
                session.PreviewReplacement( hits, replacement );
                throw new CheckFailedException( "Unsafe replacement accepted" );
            }
            catch ( InvalidOperationException ex )
            {
                Assert.True( ex.Message.Contains( message ), ex.Message );
            }

            Assert.True( buffer.Draft == source );
        }
    }
}
