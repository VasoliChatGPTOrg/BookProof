using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task Persistence()
    {
        // Introduced by 2c3d0677 "Make project archive and PDF input operations cancellable" (no issue cited): a project
        // archive owns its source bytes and saves the captured version despite later replacement, and a cancelled save or
        // load leaves the file unchanged. Issue #512 (TD-65): the pre-cancelled token source is scoped to the calls that
        // must observe it.
        await Test( "Project archives own source bytes and save the captured version despite later replacement",
            async () =>
            {
                var path = Path.Combine( Path.GetTempPath(), $"bookproof-{Guid.NewGuid():N}.bookproof" );
                try
                {
                    var html = System.Text.Encoding.UTF8.GetBytes( "<html><body><p>Captured original</p></body></html>" );
                    var original = await Book.LoadBytesAsync( "original.html", html ).ConfigureAwait( false );
                    var pdf = new byte[] { 1, 2, 3 };
                    var project = new ReviewProject
                    {
                        Before = original,
                        PdfContent = [ .. pdf ]
                    };
                    html[ 0 ] = 0;
                    pdf[ 0 ] = 0;
                    var replacement = await Book.LoadBytesAsync( "replacement.html", System.Text.Encoding.UTF8.GetBytes( "<html><body><p>Replacement</p></body></html>" ) ).ConfigureAwait( false );
                    var session = new EditingSession( project );

                    var saving = project.SaveAsync( path );
                    session.SetBook( BookSide.Original, replacement );
                    session.ReplacePdf( [ 4, 5, 6 ], null, 1, preserveAlignment: false );
                    await saving.ConfigureAwait( false );

                    var restored = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    Check( restored.Before is { Name: "original.html" } && restored.Before.OriginalContent[ 0 ] == ( byte ) '<' );
                    Check( restored.PdfContent.SequenceEqual( new byte[] { 1, 2, 3 } ) );

                    var saved = await File.ReadAllBytesAsync( path ).ConfigureAwait( false );
                    using ( var cancellation = new CancellationTokenSource() )
                    {
                        await cancellation.CancelAsync().ConfigureAwait( false );
                        await ExpectCanceled( () => project.SaveAsync( path, cancellation.Token ) ).ConfigureAwait( false );
                        await ExpectCanceled( () => ReviewProject.LoadAsync( path, cancellation.Token ) ).ConfigureAwait( false );
                    }

                    Check( ( await File.ReadAllBytesAsync( path ).ConfigureAwait( false ) ).SequenceEqual( saved ) );
                }
                finally
                {
                    File.Delete( path );
                }

                return;

                static async Task ExpectCanceled( Func<Task> operation )
                {
                    try
                    {
                        await operation().ConfigureAwait( false );
                        throw new InvalidOperationException( "The archive operation ignored the cancellation request." );
                    }
                    catch ( OperationCanceledException )
                    {
                    }
                }
            } ).ConfigureAwait( false );

        // Issue #96 (MODE-10): modes and focus persist in a versioned project; its workspace axes and source state restore
        // independently.
        await Test( "Versioned projects restore independent workspace axes and source state",
            async () =>
            {
                var project = new ReviewProject
                {
                    Before = await Sample( "original.html" ).ConfigureAwait( false ),
                    After = await Sample( "revision.epub" ).ConfigureAwait( false ),
                    PdfContent = [ 1, 2, 3 ]
                };
                var state = new WorkspaceState
                {
                    Mode = WorkMode.Compare,
                    Editor = EditorView.Code,
                    Flow = DocumentFlow.Continuous,
                    PageBreaks = PageBreakDisplay.Line,
                    Scope = BookViewScope.EntireEpub,
                    ActiveSide = BookSide.Original,
                    ActivePath = "original.html",
                    ThreeWay = true,
                    PdfFocused = true,
                    FollowPdf = false,
                    SyncScrolling = false,
                    ShowRuler = true,
                    ManualCompletionOnly = true,
                    DarkPaper = true,
                    RibbonCollapsed = true,
                    RibbonTab = StudioRibbonTab.Epub,
                    InspectorPinned = true,
                    NavigatorPinned = true
                };
                var original = state.ViewFor( BookSide.Original, "original.html" );
                original.Editor = EditorView.Code;
                original.SelectionStart = 10;
                original.SelectionEnd = 15;
                original.SourceFontSize = 21;
                original.Zoom = 1.4;
                original.Position = new( BookSide.Original, "original.html", "page1", 2 )
                {
                    SourceOffset = 12
                };
                var revision = state.ViewFor( BookSide.Revision, "book.xhtml" );
                revision.Editor = EditorView.Split;
                revision.SelectionStart = 20;
                revision.SelectionEnd = 24;
                revision.SplitRatio = .62;
                state.ActiveResources[ BookSide.Revision ] = "nav.xhtml";
                var session = new EditingSession( project, state );
                Check( ReferenceEquals( project.Workspace, state ) && ReferenceEquals( session.Workspace, state ) );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    var restored = loaded.Workspace;
                    Check( restored is { Mode: WorkMode.Compare, Editor: EditorView.Code, Flow: DocumentFlow.Continuous, PageBreaks: PageBreakDisplay.Line, Scope: BookViewScope.EntireEpub } );
                    Check( restored is { ActiveSide: BookSide.Original, ActivePath: "original.html", ThreeWay: true, PdfFocused: true } );
                    Check( restored is { FollowPdf: false, SyncScrolling: false, ShowRuler: true, ManualCompletionOnly: true, DarkPaper: true, RibbonCollapsed: true, RibbonTab: StudioRibbonTab.Epub, InspectorPinned: true, NavigatorPinned: true } );
                    var view = restored.ViewFor( BookSide.Original, "original.html" );
                    Check( view is { SelectionStart: 10, SelectionEnd: 15, SourceFontSize: 21, Zoom: 1.4, Position.SourceOffset: 12 } );
                    Check( restored.ViewFor( BookSide.Revision, "book.xhtml" ).Editor == EditorView.Split && restored.ViewFor( BookSide.Revision, "book.xhtml" ).SelectionStart == 20 && restored.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == .62 );
                    Check( project.After.Resources.All( p => loaded.After!.Resources[ p.Key ].SequenceEqual( p.Value ) ), "View persistence changed EPUB resources" );
                    var zip = await ZipFile.OpenReadAsync( path ).ConfigureAwait( false );
                    await using var zip1 = zip.ConfigureAwait( false );
                    using var manifest = await System.Text.Json.JsonDocument.ParseAsync( await zip.GetEntry( "project.json" )!.OpenAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                    Check( manifest.RootElement.GetProperty( "Version" ).GetInt32() == 2 && manifest.RootElement.GetProperty( "Workspace" ).GetProperty( "Version" ).GetInt32() == 1 );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        // Issue #96 (MODE-10): modes persist with versioning and a safe fallback for older projects; legacy, future and
        // malformed workspace settings keep the books and restore safe views. Issue #512 (TD-65): the manifest is rewritten
        // through the asynchronous RewriteProjectJson fixture.
        await Test( "Legacy and malformed workspace settings retain books and use safe views",
            async () =>
            {
                var project = new ReviewProject
                {
                    After = await Sample( "revision.epub" ).ConfigureAwait( false ),
                    Reviewed = [ "retained" ]
                };
                foreach ( var kind in new[] { "legacy", "future", "malformed" } )
                {
                    var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                    try
                    {
                        await project.SaveAsync( path ).ConfigureAwait( false );
                        await RewriteProjectJson( path,
                            node =>
                            {
                                if ( kind == "legacy" )
                                {
                                    node[ "Version" ] = 1;
                                    node.Remove( "Workspace" );
                                    node.Remove( "Citations" );
                                }
                                else if ( kind == "future" )
                                {
                                    node[ "Workspace" ]![ "Version" ] = 999;
                                }
                                else
                                {
                                    node[ "Workspace" ]![ "Mode" ] = "unsupported-mode";
                                }
                            } ).ConfigureAwait( false );
                        var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                        Check( loaded.After!.GetDocumentSource( "book.xhtml" ) == project.After.GetDocumentSource( "book.xhtml" ) && loaded.Reviewed.Contains( "retained" ) );
                        Check( loaded.Workspace is { Mode: WorkMode.Edit, ActiveSide: BookSide.Revision, ActivePath: "book.xhtml" } );
                        Check( loaded.Citations.Items.IsEmpty && loaded.Citations.Occurrences.IsEmpty );
                        Check( loaded.LoadWarnings.Count == ( kind == "legacy" ? 0 : 2 ) && loaded.RequiresCompatibilityCopy == ( kind != "legacy" ) );
                    }
                    finally
                    {
                        File.Delete( path );
                    }
                }
            } ).ConfigureAwait( false );
        await Test( "Workspace restoration rejects stale resources and bounds invalid view values without mutating live state",
            async () =>
            {
                var after = await Sample( "revision.epub" ).ConfigureAwait( false );
                var raw = new WorkspaceState
                {
                    Mode = ( WorkMode ) 99,
                    Editor = ( EditorView ) 99,
                    Flow = ( DocumentFlow ) 99,
                    Scope = ( BookViewScope ) 99,
                    ActiveSide = BookSide.Original,
                    ActivePath = "missing.xhtml",
                    PdfFocused = true,
                    ThreeWay = true,
                    RibbonTab = ( StudioRibbonTab ) 99
                };
                var view = raw.ViewFor( BookSide.Revision, "book.xhtml" );
                view.Editor = ( EditorView ) 99;
                view.SelectionStart = - 5;
                view.SelectionEnd = int.MaxValue;
                view.SourceFontSize = double.NaN;
                view.Zoom = double.PositiveInfinity;
                view.SplitRatio = double.NaN;
                view.Position = new( BookSide.Original, "missing.xhtml", "absent", int.MaxValue )
                {
                    SourceOffset = int.MaxValue
                };
                raw.ViewFor( BookSide.Revision, "missing.xhtml" );
                var restored = WorkspaceState.Restore( raw, null, after, false );
                var clean = restored.ViewFor( BookSide.Revision, "book.xhtml" );
                Check( restored is { Mode: WorkMode.Edit, ActiveSide: BookSide.Revision, ActivePath: "book.xhtml", PdfFocused: false } );
                Check( clean.SelectionStart == 0 && clean.SelectionEnd == after.GetDocumentSource( "book.xhtml" ).Length && clean is { SourceFontSize: 13, Zoom: 1, SplitRatio: .5 } );
                Check( clean.Position is { Side: BookSide.Revision, Path: "book.xhtml", ElementId: null } && restored.Documents.Count == 1 );
                Check( view is { SelectionEnd: int.MaxValue, SourceFontSize: Double.NaN }, "Restoration mutated live state" );
                return;
            } ).ConfigureAwait( false );
        await Test( "Workspace retains a different current resource for each source",
            async () =>
            {
                var before = await Sample( "original.html" ).ConfigureAwait( false );
                var after = await Sample( "revision.epub" ).ConfigureAwait( false );
                var state = new WorkspaceState
                {
                    ActiveSide = BookSide.Original,
                    ActivePath = "original.html",
                    Scope = BookViewScope.CurrentHtml
                };
                state.ActiveResources[ BookSide.Revision ] = "nav.xhtml";
                var restored = WorkspaceState.Restore( state, before, after, false );
                Check( restored.ResourceFor( BookSide.Revision, after ) == "nav.xhtml" && restored is { ActiveSide: BookSide.Original, ActivePath: "original.html" } );
                restored.ActiveSide = BookSide.Revision;
                restored.ActivePath = "missing.xhtml";
                Check( restored.ResourceFor( BookSide.Revision, after ) == "nav.xhtml" && restored.ActivePath == "nav.xhtml" );
            } ).ConfigureAwait( false );
        await Test( "Source encoding metadata agrees with decoding declarations and byte-order marks",
            () =>
            {
                Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
                var legacy = Encoding.GetEncoding( 1250 ).GetBytes( "<html><head><meta charset='windows-1250'/></head><body>Encoding fixture</body></html>" );
                Check( Book.SourceEncodingName( legacy ) == "windows-1250" && Book.Decode( legacy ).Contains( "Encoding fixture" ) );
                var utf16 = Encoding.Unicode.GetPreamble().Concat( Encoding.Unicode.GetBytes( "<html><body>UTF16 fixture</body></html>" ) ).ToArray();
                Check( Book.SourceEncodingName( utf16 ) == "utf-16" && Book.Decode( utf16 ).Contains( "UTF16 fixture" ) );
                var utf8 = Encoding.UTF8.GetPreamble().Concat( Encoding.UTF8.GetBytes( "<html><body>UTF8 fixture</body></html>" ) ).ToArray();
                Check( Book.SourceEncodingName( utf8 ) == "utf-8" && Book.Decode( utf8 ).Contains( "UTF8 fixture" ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Untouched standalone encodings survive export and portable projects byte-for-byte",
            async () =>
            {
                Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
                foreach ( var encoding in new[] { Encoding.GetEncoding( 1250 ), Encoding.Unicode } )
                {
                    var text = "<html><head><meta charset='" + encoding.WebName + "'/></head><body><p>č ć š ж</p></body></html>";
                    if ( encoding.CodePage == 1250 )
                    {
                        text = text.Replace( "ж", "ž" );
                    }

                    var bytes = encoding.GetPreamble().Concat( encoding.GetBytes( text ) ).ToArray();
                    var book = await Book.LoadBytesAsync( "legacy.html", bytes ).ConfigureAwait( false );
                    Check( ( await book.ExportBytesAsync().ConfigureAwait( false ) ).SequenceEqual( bytes ) );
                    var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                    try
                    {
                        await new ReviewProject
                        {
                            Before = book
                        }.SaveAsync( path ).ConfigureAwait( false );
                        var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                        Check( loaded.Before!.GetDocumentSource( "legacy.html" ) == book.GetDocumentSource( "legacy.html" ) );
                        Check( ( await loaded.Before.ExportBytesAsync().ConfigureAwait( false ) ).SequenceEqual( bytes ) && loaded.Before.Resources[ "legacy.html" ].SequenceEqual( bytes ) );
                    }
                    finally
                    {
                        File.Delete( path );
                    }
                }
            } ).ConfigureAwait( false );
        // Issue #101 (SAVE-06): unchanged resources keep their bytes and legacy HTML encodings recover; edited standalone
        // HTML exports as UTF-8, and old main assets of a version one project cannot overwrite the edits. Issue #512
        // (TD-65): the manifest is rewritten through the asynchronous RewriteProjectJson fixture.
        await Test( "Edited standalone HTML exports UTF8 and old main assets cannot overwrite edits",
            async () =>
            {
                Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
                const string original = "<html><head><meta charset='windows-1250'/></head><body><p>Old text.</p></body></html>";
                var bytes = Encoding.GetEncoding( 1250 ).GetBytes( original );
                var book = await Book.LoadBytesAsync( "legacy.html", bytes ).ConfigureAwait( false );
                var projection = TextProjection.Build( book, new CompareOptions() );
                TextEditor.Replace( projection, 0, 3, "Edited" );
                var edited = await book.ExportBytesAsync().ConfigureAwait( false );
                var reloaded = await Book.LoadBytesAsync( "legacy.html", edited ).ConfigureAwait( false );
                Check( reloaded.Documents[ 0 ].Dom.Body!.TextContent.Contains( "Edited text." ) && Book.SourceEncodingName( edited ) == "utf-8" );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await new ReviewProject
                    {
                        After = book
                    }.SaveAsync( path ).ConfigureAwait( false );
                    await RewriteProjectJson( path,
                        json =>
                        {
                            json[ "Version" ] = 1;
                            json.Remove( "Workspace" );
                        }, changeEntries: zip => AddEntry( zip, "after-assets/legacy.html", bytes ) ).ConfigureAwait( false );
                    var restored = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    Check( restored.After!.Documents[ 0 ].Dom.Body!.TextContent.Contains( "Edited text." ) );
                    Check( ( await restored.After.ExportBytesAsync().ConfigureAwait( false ) ).SequenceEqual( edited ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        // Issue #101 (SAVE-06): legacy HTML encodings recover; a version one project restores re-encoded unchanged HTML
        // from its preserved assets. Issue #512 (TD-65): the manifest is rewritten through the asynchronous
        // RewriteProjectJson fixture.
        await Test( "Version one projects recover re-encoded unchanged HTML from preserved assets",
            async () =>
            {
                Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
                foreach ( var encoding in new[] { Encoding.GetEncoding( 1250 ), Encoding.Unicode } )
                {
                    var source = "<html><head><meta charset='" + encoding.WebName + "'/></head><body><p>č ć ž</p></body></html>";
                    var raw = encoding.GetPreamble().Concat( encoding.GetBytes( source ) ).ToArray();
                    var project = new ReviewProject
                    {
                        Before = await Book.LoadBytesAsync( "legacy.html", raw ).ConfigureAwait( false )
                    };
                    var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                    try
                    {
                        await project.SaveAsync( path ).ConfigureAwait( false );
                        await RewriteProjectJson( path,
                            json =>
                            {
                                json[ "Version" ] = 1;
                                json.Remove( "Workspace" );
                            },
                            changeEntries: async zip =>
                            {
                                zip.GetEntry( "before.bin" )!.Delete();
                                await AddEntry( zip, "before.bin", Encoding.UTF8.GetBytes( source ) ).ConfigureAwait( false );
                                await AddEntry( zip, "before-assets/legacy.html", raw ).ConfigureAwait( false );
                            } ).ConfigureAwait( false );
                        var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                        Check( ( await loaded.Before!.ExportBytesAsync().ConfigureAwait( false ) ).SequenceEqual( raw ) );
                        Check( loaded.Before.GetDocumentSource( "legacy.html" ) == source );
                    }
                    finally
                    {
                        File.Delete( path );
                    }
                }
            } ).ConfigureAwait( false );
        await Test( "Save acknowledgements only clear the captured version and cannot hide drafts",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ).ConfigureAwait( false ) );
                var version = session.ChangeVersion;
                session.Touch();
                Check( !session.MarkSaved( version ) && session.Dirty );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Version draft" ) );
                Check( !session.MarkSaved( session.ChangeVersion ) && session.HasDrafts );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( session.MarkSaved( session.ChangeVersion ) && session is { Dirty: false, HasDrafts: false } );
            } ).ConfigureAwait( false );
        await Test( "Applying captured drafts retains newer edits from buffer notifications",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ).ConfigureAwait( false ) );
                var main = session.Open( BookSide.Revision, "book.xhtml" );
                var nav = session.Open( BookSide.Revision, "nav.xhtml" );
                session.UpdateDraft( main, main.Draft.Replace( "OCR error", "Captured main" ) );
                session.UpdateDraft( nav, nav.Draft.Replace( "</title>", " captured</title>" ) );
                var newer = nav.Draft.Replace( " captured</title>", " newer</title>" );
                var delivered = false;
                main.Changed += ( _, _ ) =>
                {
                    if ( !delivered && main.Baseline.Contains( "Captured main" ) )
                    {
                        delivered = true;
                        session.UpdateDraft( nav, newer );
                    }
                };
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( delivered && nav.Draft == newer && nav.Modified && session.Dirty );
                Check( session.Project.After!.GetDocumentSource( "nav.xhtml" ).Contains( " captured</title>" ) && !session.Project.After.GetDocumentSource( "nav.xhtml" ).Contains( " newer</title>" ) );
                Check( !session.MarkSaved( session.ChangeVersion ) );
            } ).ConfigureAwait( false );
        await Test( "Failed project serialization leaves the previous file and removes staging files",
            async () =>
            {
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                var project = new ReviewProject
                {
                    Before = await Html( "<p>Preserved project.</p>" ).ConfigureAwait( false )
                };
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var previous = await File.ReadAllBytesAsync( path ).ConfigureAwait( false );
                    var broken = new ReviewProject
                    {
                        Before = project.Before,
                        After = new Book
                        {
                            Name = "broken.html",
                            IsEpub = false
                        }
                    };
                    var failed = false;
                    try
                    {
                        await broken.SaveAsync( path ).ConfigureAwait( false );
                    }
                    catch ( ArgumentOutOfRangeException )
                    {
                        failed = true;
                    }
                    Check( failed && ( await File.ReadAllBytesAsync( path ).ConfigureAwait( false ) ).SequenceEqual( previous ) );
                    Check( Directory.GetFiles( Path.GetDirectoryName( path )!, Path.GetFileName( path ) + ".*.tmp" ).Length == 0 );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        // Issue #104 (SAVE-05): an exported revision copy keeps the EPUB mimetype, manifest, spine and encoding
        // requirements, its package resources and the required ZIP layout.
        await Test( "Reviewed EPUB copy retains package resources, spine and required ZIP layout",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                var resources = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
                await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", "Č ć Ж — exported" ) ).ConfigureAwait( false );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".epub" );
                try
                {
                    await EpubExport.WriteCopyAsync( book, path, [] ).ConfigureAwait( false );
                    var bytes = await File.ReadAllBytesAsync( path ).ConfigureAwait( false );
                    Check( BitConverter.ToUInt32( bytes, 0 ) == 0x04034b50 && BitConverter.ToUInt16( bytes, 8 ) == 0 && BitConverter.ToUInt16( bytes, 28 ) == 0, "mimetype must be the first stored entry with no extra fields" );
                    var zip = await ZipFile.OpenReadAsync( path ).ConfigureAwait( false );
                    await using ( zip.ConfigureAwait( false ) )
                    {
                        Check( zip.Entries[ 0 ].FullName == "mimetype" );
                        using var reader = new StreamReader( await zip.Entries[ 0 ].OpenAsync().ConfigureAwait( false ) );
                        Check( await reader.ReadToEndAsync().ConfigureAwait( false ) == "application/epub+zip" );
                    }
                    var loaded = await Book.LoadAsync( path ).ConfigureAwait( false );
                    Check( loaded.PackagePath == book.PackagePath && loaded.Documents.Select( d => d.Path ).SequenceEqual( book.Documents.Select( d => d.Path ) ) );
                    Check( loaded.GetDocumentSource( "book.xhtml" ).Contains( "Č ć Ж — exported" ) && Book.SourceEncodingName( loaded.Resources[ "book.xhtml" ] ) == "utf-8" );
                    foreach ( var ( resource, original ) in resources.Where( r => r.Key != "book.xhtml" && r.Key != "mimetype" ) )
                    {
                        Check( loaded.Resources[ resource ].SequenceEqual( original ), "Changed unrelated resource: " + resource );
                    }

                    Check( ( await File.ReadAllBytesAsync( book.SourcePath! ).ConfigureAwait( false ) ).SequenceEqual( book.OriginalContent ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        // Issue #104 (SAVE-05): exporting a revision copy never modifies its inputs; export refuses input aliases, and a
        // failed or cancelled write keeps the existing destination. Issue #512 (TD-65): the check inside the cancelled
        // scope reads with CancellationToken.None, since only the export must observe the cancelled token.
        await Test( "EPUB export rejects input aliases and failed writes retain the destination",
            async () =>
            {
                var directory = Path.Combine( Path.GetTempPath(), "bookproof-export-" + Guid.NewGuid().ToString( "N" ) );
                Directory.CreateDirectory( directory );
                try
                {
                    var input = Path.Combine( directory, "input.epub" );
                    File.Copy( Path.Combine( SamplesDirectory, "revision.epub" ), input );
                    var book = await Book.LoadAsync( input ).ConfigureAwait( false );
                    var previous = await File.ReadAllBytesAsync( input ).ConfigureAwait( false );
                    foreach ( var path in new[]
                             {
                                 input,
                                 Path.Combine( directory, ".", "input.epub" ),
                                 Path.Combine( directory, "output.pdf" )
                             } )
                    {
                        var rejected = false;
                        try
                        {
                            await EpubExport.WriteCopyAsync( book, path, [] ).ConfigureAwait( false );
                        }
                        catch ( Exception ex ) when ( ex is InvalidOperationException or InvalidDataException )
                        {
                            rejected = true;
                        }
                        Check( rejected );
                    }
                    if ( !OperatingSystem.IsWindows() )
                    {
                        var alias = Path.Combine( directory, "alias.epub" );
                        File.CreateSymbolicLink( alias, input );
                        var linkedDirectory = Path.Combine( directory, "linked" );
                        Directory.CreateSymbolicLink( linkedDirectory, directory );

                        // A link whose own target passes through a linked directory, as every temporary path does on macOS.
                        var throughLink = Path.Combine( directory, "through.epub" );
                        File.CreateSymbolicLink( throughLink, Path.Combine( linkedDirectory, "input.epub" ) );
                        foreach ( var path in new[] { alias, Path.Combine( linkedDirectory, "input.epub" ), throughLink } )
                        {
                            var rejected = false;
                            try
                            {
                                await EpubExport.WriteCopyAsync( book, path, [] ).ConfigureAwait( false );
                            }
                            catch ( InvalidOperationException )
                            {
                                rejected = true;
                            }
                            Check( rejected );
                        }
                        Directory.Delete( linkedDirectory );
                        File.Delete( alias );
                    }
                    var destination = Path.Combine( directory, "reviewed.epub" );
                    await File.WriteAllTextAsync( destination, "Existing reviewed output" ).ConfigureAwait( false );
                    using ( var cancelled = new CancellationTokenSource() )
                    {
                        await cancelled.CancelAsync().ConfigureAwait( false );
                        var rejected = false;
                        try
                        {
                            await EpubExport.WriteCopyAsync( book, destination, [], cancelled.Token ).ConfigureAwait( false );
                        }
                        catch ( OperationCanceledException )
                        {
                            rejected = true;
                        }
                        Check( rejected && await File.ReadAllTextAsync( destination, CancellationToken.None ).ConfigureAwait( false ) == "Existing reviewed output" );
                    }
                    var blocked = Path.Combine( directory, "blocked.epub" );
                    Directory.CreateDirectory( blocked );
                    var failed = false;
                    try
                    {
                        await EpubExport.WriteCopyAsync( book, blocked, [] ).ConfigureAwait( false );
                    }
                    catch ( IOException )
                    {
                        failed = true;
                    }
                    Check( failed && Directory.Exists( blocked ) && Directory.GetFiles( directory, "*.tmp" ).Length == 0 );
                    Check( ( await File.ReadAllBytesAsync( input ).ConfigureAwait( false ) ).SequenceEqual( previous ) );
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } ).ConfigureAwait( false );
        await Test( "Revision input identity survives draft, style, correction and Undo transactions",
            async () =>
            {
                var path = Path.Combine( SamplesDirectory, "revision.epub" );
                var session = new EditingSession( new ReviewProject
                {
                    Before = await Sample( "original.html" ).ConfigureAwait( false )
                } );
                session.SetBook( BookSide.Revision, await Book.LoadAsync( path ).ConfigureAwait( false ) );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Identity edit" ) );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( session.Project.After!.SourcePath == path );
                await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) ).ConfigureAwait( false );
                Check( session.Project.After.SourcePath == path );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After.SourcePath == path );
                await session.RedoAsync().ConfigureAwait( false );
                Check( session.Project.After.SourcePath == path );
                var comparison = ComparisonEngine.Compare( session.Project.Before!, session.Project.After, new CompareOptions() );
                var change = comparison.Changes.First();
                await session.ReplaceChangeAsync( comparison, change, change.BeforeText ).ConfigureAwait( false );
                Check( session.Project.After.SourcePath == path );
            } ).ConfigureAwait( false );
        // Issue #108 (EPUB-01): the resource tree shows every resource in its group; the catalog uses manifest media types
        // and spine order without decoding binary assets. Issue #512 (TD-65): the EPUB is built through the asynchronous
        // EpubBytes fixture.
        await Test( "Resource catalog uses manifest types and spine order without decoding binary assets",
            async () =>
            {
                using var memory = new MemoryStream( await EpubBytes( "OPS/package.opf",
                    new Dictionary<string, byte[]>
                    {
                        [ "OPS/package.opf" ] = Encoding.UTF8.GetBytes( "<package><metadata/><manifest><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/><item id='b' href='b.xhtml' media-type='application/xhtml+xml'/><item id='nav' href='nav.xhtml' media-type='application/xhtml+xml'/><item id='style' href='strange-style' media-type='text/css'/><item id='image' href='strange-image' media-type='image/png'/><item id='font' href='strange-font' media-type='font/woff2'/></manifest><spine><itemref idref='b'/><itemref idref='a'/></spine></package>" ),
                        [ "OPS/a.xhtml" ] = Encoding.UTF8.GetBytes( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p>A</p></body></html>" ),
                        [ "OPS/b.xhtml" ] = Encoding.UTF8.GetBytes( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>B</title></head><body><p>B</p></body></html>" ),
                        [ "OPS/nav.xhtml" ] = Encoding.UTF8.GetBytes( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Navigation</title></head><body><p>Contents</p></body></html>" ),
                        [ "OPS/strange-style" ] = Encoding.UTF8.GetBytes( "p { color: #123456; }" ),
                        [ "OPS/strange-image" ] = [ 0xff, 0x89, 0 ],
                        [ "OPS/strange-font" ] = [ 0xff, 0, 1 ],
                        [ "OPS/unknown.bin" ] = [ 0xff, 0xfe, 0xff ]
                    } ).ConfigureAwait( false ) );
                var book = await Book.LoadStreamAsync( "catalog.epub", memory ).ConfigureAwait( false );
                Check( book.SourcePath is null && book.OriginalContent.SequenceEqual( memory.ToArray() ), "Stream loading changed the selected EPUB bytes" );
                var catalog = book.GetResourceCatalog();
                Check( catalog.Count == book.Resources.Count && catalog.Select( r => r.Path ).Distinct().Count() == catalog.Count );
                Check( catalog.All( resource => resource == book.GetResource( resource.Path ) ) && book.FindResource( "missing.txt" ) is null );
                Check( catalog.Where( r => r.SpineIndex is not null ).Select( r => r.Path ).SequenceEqual( new[] { "OPS/b.xhtml", "OPS/a.xhtml" } ) );
                Check( catalog.Single( r => r.Path == "OPS/nav.xhtml" ) is { Group: ResourceGroup.Text, IsContent: true, SpineIndex: null } );
                Check( catalog.Single( r => r.Path == "OPS/strange-style" ) is { Group: ResourceGroup.Styles, IsText: true } );
                Check( catalog.Single( r => r.Path == "OPS/strange-image" ) is { Group: ResourceGroup.Images, IsText: false, ByteLength: 3 } );
                Check( catalog.Single( r => r.Path == "OPS/strange-font" ) is { Group: ResourceGroup.Fonts, IsText: false } );
                Check( catalog.Single( r => r.Path == "OPS/unknown.bin" ).Group == ResourceGroup.Other );
                Check( WorkspaceState.IsTextResource( book, "OPS/strange-style" ) && !WorkspaceState.IsTextResource( book, "OPS/strange-image" ) );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                Check( !session.Open( BookSide.Revision, "OPS/strange-style" ).ReadOnly );
                var before = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
                book.GetResourceCatalog();
                Check( before.All( r => r.Value.SequenceEqual( book.Resources[ r.Key ] ) ) );

                var packagePath = book.PackagePath!;
                var package = Book.Decode( book.Resources[ packagePath ] );
                book.Resources[ packagePath ] = [ .. Encoding.UTF8.GetBytes( package.Replace( "media-type='image/png'", "media-type='text/plain'", StringComparison.Ordinal ) ) ];
                Check( book.GetResource( "OPS/strange-image" ) is { Group: ResourceGroup.Other, MediaType: "text/plain", IsText: true } );
                Check( book.GetResourceCatalog().Contains( book.GetResource( "OPS/strange-image" ) ) );
                book.Resources.Remove( "OPS/strange-image" );
                Check( book.FindResource( "OPS/strange-image" ) is null );
            } ).ConfigureAwait( false );
        // Introduced by commit 7000b5e6 ("Keep file format and markup syntax vocabulary in Core/Markup"); no issue is
        // recorded for it. It protects the rule in AGENTS.md that one owner in Core/Markup supplies media types, text
        // resources and CSS references.
        await Test( "Format vocabulary infers media types text resources XML markers and CSS references from one owner",
            async () =>
            {
                var book = await Html( "<p>Body</p>" ).ConfigureAwait( false );
                book.Resources[ "art.svg" ] = [ .. Encoding.UTF8.GetBytes( "<svg xmlns='http://www.w3.org/2000/svg'/>" ) ];
                book.Resources[ "toc.ncx" ] = [ .. Encoding.UTF8.GetBytes( "<ncx/>" ) ];
                book.Resources[ "data.xml" ] = [ .. Encoding.UTF8.GetBytes( "<data/>" ) ];
                book.Resources[ "blob.bin" ] = [ 0xff ];
                Check( book.GetResource( "art.svg" ) is { MediaType: "image/svg+xml", Group: ResourceGroup.Images, IsText: true } );
                Check( book.GetResource( "toc.ncx" ) is { MediaType: "application/x-dtbncx+xml", Group: ResourceGroup.Package, IsText: true } );
                Check( book.GetResource( "data.xml" ) is { MediaType: "application/xml", Group: ResourceGroup.Package, IsText: true } );
                Check( book.GetResource( "blob.bin" ) is { MediaType: "application/octet-stream", Group: ResourceGroup.Other, IsText: false } );
                Check( WorkspaceState.IsTextResource( book, "art.svg" ) && WorkspaceState.IsTextResource( book, "toc.ncx" ) && !WorkspaceState.IsTextResource( book, "blob.bin" ) );
                book.Documents[ 0 ].Edit( dom => dom.Body!.SetAttribute( MarkupAttributes.Lang, "sr-Latn" ) );
                Check( book.Documents[ 0 ].Serialize().StartsWith( "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n", StringComparison.Ordinal ), "Edited markup lost its UTF-8 XML declaration" );
                Check( ( await Html( "<p>Legacy</p>", name: "legacy.htm" ).ConfigureAwait( false ) ).Documents.Count == 1 );
                var rejected = false;
                try
                {
                    await Html( "<p>Plain</p>", name: "notes.txt" ).ConfigureAwait( false );
                }
                catch ( InvalidDataException )
                {
                    rejected = true;
                }
                Check( rejected, "A non-HTML standalone extension was accepted" );

                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title></head><body><!-- <p id='x'> --><![CDATA[<p id='x'>]]><?note <p id='x'> ?><p id='x'>Text</p></body></html>";
                var target = SourceNavigation.FindId( source, "x" );
                Check( target == new SourceSpan( source.LastIndexOf( "<p id='x'>", StringComparison.Ordinal ), "<p id='x'>".Length ), "Comment, CDATA or processing instruction markers hid the element: " + target );
                const string css = "@import \"base.css\";\np { background: url(paper.png) }";
                Check( SourceNavigation.ReferenceAt( css, css.IndexOf( "base", StringComparison.Ordinal ) + 1, css: true ).Value == "base.css" );
                Check( SourceNavigation.ReferenceAt( css, css.IndexOf( "paper", StringComparison.Ordinal ) + 1, css: true ).Value == "paper.png" );
            } ).ConfigureAwait( false );
        // Introduced by commit 3f7c027b ("Route every remaining visible caption through a localization catalog"); no
        // issue is recorded for it. It protects captions from the domain catalog while report fields stay invariant.
        await Test( "Core captions shown on the desktop use the domain catalog while report fields stay invariant",
            async () =>
            {
                Check( BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId ).Name == ErrorText.BodyTextStyle );
                Check( BookStyles.Defaults.Single( style => style.Id == BookStyles.HeadingId( 2 ) ).Name == ErrorText.Format( ErrorText.HeadingStyle, 2 ) );
                var interfaceCulture = System.Globalization.CultureInfo.CurrentUICulture;
                try
                {
                    System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo( "sr-Latn-RS" );
                    var body = BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId );
                    Check( body.Name == ErrorText.Resources.GetString( nameof( ErrorText.BodyTextStyle ), System.Globalization.CultureInfo.InvariantCulture )
                           && BookStyles.DisplayName( body ) == ErrorText.BodyTextStyle && BookStyles.DisplayName( body ) != body.Name,
                        "Default style names in the book depend on the interface language or are not shown translated" );
                    var renamed = body with
                    {
                        Name = "Uvod"
                    };
                    Check( BookStyles.DisplayName( renamed ) == renamed.Name, "A renamed default style lost its saved name" );
                }
                finally
                {
                    System.Globalization.CultureInfo.CurrentUICulture = interfaceCulture;
                }
                var xml = SourceLayout.Analyze( "<html>\n<body>\n<p>x</p>\n</body>\n</html>" );
                Check( xml.Pairs.Count > 0 && xml.Pairs.All( pair => pair.Kind == SourceBracketKind.XmlTag ) );
                var css = SourceLayout.Analyze( ".a {\n  color: red;\n}\n", true );
                Check( css.Pairs.All( pair => pair.Kind == SourceBracketKind.CssDelimiter ) && css.Folds.Single().Label == ErrorText.CssBlockFold );
                const string import = "@import \"base.css\";\np { background: url(paper.png) }";
                Check( SourceNavigation.ReferenceAt( import, import.IndexOf( "base", StringComparison.Ordinal ) + 1, css: true ).Kind == "@import" );
                Check( SourceNavigation.ReferenceAt( import, import.IndexOf( "paper", StringComparison.Ordinal ) + 1, css: true ).Kind == "url" );

                var book = await Html( "<p>x</p>", "<meta name='author' content='Ana'/>" ).ConfigureAwait( false );
                Check( book.Metadata.Any( item => item is { Name: "title", Attributes: "title" } ) && book.Metadata.Any( item => item is { Name: "author", Value: "Ana", Attributes: "meta[name]" } ),
                    "Standalone metadata provenance used prose instead of markup names" );

                var before = await Html( "<p>A<a href='#n1' epub:type='noteref'>1</a></p><aside id='n1' epub:type='footnote'><p>Note</p></aside>" ).ConfigureAwait( false );
                var after = await Html( "<p>A</p>" ).ConfigureAwait( false );
                var wholeBook = Inspector.CompareSemantics( before, after ).First( row => row.Location == "Whole book" );
                Check( wholeBook.DisplayLocation == ErrorText.InspectionWholeBookLocation, "Book-wide comparison locations bypassed the catalog" );
            } ).ConfigureAwait( false );
        await Test( "Resource catalog reports committed edited sizes and preserves standalone assets",
            async () =>
            {
                var book = await Html( "<p>Short</p>" ).ConfigureAwait( false );
                book.Resources[ "image.png" ] = [ 0xff, 0x80 ];
                book.Resources[ "font.woff2" ] = [ 0x80, 0xff ];
                book.Resources[ "main.css" ] = [ .. Encoding.UTF8.GetBytes( "p { color: blue; }" ) ];
                var projection = TextProjection.Build( book, new CompareOptions() );
                TextEditor.Replace( projection, 0, 5, "Longer committed text" );
                var catalog = book.GetResourceCatalog();
                Check( catalog.Single( r => r.IsContent ).ByteLength == Encoding.UTF8.GetByteCount( book.Documents[ 0 ].Serialize() ) );
                Check( book.GetResource( book.Documents[ 0 ].Path ) == catalog.Single( resource => resource.IsContent ) );
                Check( catalog.Single( r => r.Path == "image.png" ).Group == ResourceGroup.Images && catalog.Single( r => r.Path == "font.woff2" ).Group == ResourceGroup.Fonts && catalog.Single( r => r.Path == "main.css" ).Group == ResourceGroup.Styles );
            } ).ConfigureAwait( false );
    }
}
