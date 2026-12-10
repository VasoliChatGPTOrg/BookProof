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
                    var html = "<html><body><p>Captured original</p></body></html>"u8.ToArray();
                    var original = await Book.LoadBytesAsync( "original.html", html );
                    var pdf = new byte[] { 1, 2, 3 };
                    var project = new ReviewProject
                    {
                        Before = original,
                        PdfContent = [ .. pdf ]
                    };
                    html[ 0 ] = 0;
                    pdf[ 0 ] = 0;
                    var replacement = await Book.LoadBytesAsync( "replacement.html", [ .. "<html><body><p>Replacement</p></body></html>"u8 ] );
                    var session = new EditingSession( project );

                    var saving = project.SaveAsync( path );
                    session.SetBook( BookSide.Original, replacement );
                    session.ReplacePdf( [ 4, 5, 6 ], null, 1, preserveAlignment: false );
                    await saving;

                    var restored = await ReviewProject.LoadAsync( path );
                    Check( restored.Before is { Name: "original.html" } && restored.Before.OriginalContent[ 0 ] == ( byte ) '<' );
                    Check( restored.PdfContent.SequenceEqual( new byte[] { 1, 2, 3 } ) );

                    var saved = await File.ReadAllBytesAsync( path );
                    using ( var cancellation = new CancellationTokenSource() )
                    {
                        await cancellation.CancelAsync();
                        await ExpectCanceled( () => project.SaveAsync( path, cancellation.Token ) );
                        await ExpectCanceled( () => ReviewProject.LoadAsync( path, cancellation.Token ) );
                    }

                    Check( ( await File.ReadAllBytesAsync( path ) ).SequenceEqual( saved ) );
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
                        await operation();
                        throw new InvalidOperationException( "The archive operation ignored the cancellation request." );
                    }
                    catch ( OperationCanceledException )
                    {
                    }
                }
            } );

        // Issue #96 (MODE-10): modes and focus persist in a versioned project; its workspace axes and source state restore
        // independently.
        await Test( "Versioned projects restore independent workspace axes and source state",
            async () =>
            {
                var project = new ReviewProject
                {
                    Before = await Sample( "original.html" ),
                    After = await Sample( "revision.epub" ),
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
                    await project.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
                    var restored = loaded.Workspace;
                    Check( restored is { Mode: WorkMode.Compare, Editor: EditorView.Code, Flow: DocumentFlow.Continuous, PageBreaks: PageBreakDisplay.Line, Scope: BookViewScope.EntireEpub } );
                    Check( restored is { ActiveSide: BookSide.Original, ActivePath: "original.html", ThreeWay: true, PdfFocused: true } );
                    Check( restored is { FollowPdf: false, SyncScrolling: false, ShowRuler: true, ManualCompletionOnly: true, DarkPaper: true, RibbonCollapsed: true, RibbonTab: StudioRibbonTab.Epub, InspectorPinned: true, NavigatorPinned: true } );
                    var view = restored.ViewFor( BookSide.Original, "original.html" );
                    Check( view is { SelectionStart: 10, SelectionEnd: 15, SourceFontSize: 21, Zoom: 1.4, Position.SourceOffset: 12 } );
                    Check( restored.ViewFor( BookSide.Revision, "book.xhtml" ).Editor == EditorView.Split && restored.ViewFor( BookSide.Revision, "book.xhtml" ).SelectionStart == 20 && restored.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == .62 );
                    Check( project.After.Resources.All( p => loaded.After!.Resources[ p.Key ].SequenceEqual( p.Value ) ), "View persistence changed EPUB resources" );
                    await using var zip = await ZipFile.OpenReadAsync( path );
                    using var manifest = await System.Text.Json.JsonDocument.ParseAsync( await zip.GetEntry( "project.json" )!.OpenAsync() );
                    Check( manifest.RootElement.GetProperty( "Version" ).GetInt32() == 2 && manifest.RootElement.GetProperty( "Workspace" ).GetProperty( "Version" ).GetInt32() == 1 );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        // TD-75 (#621): the project manifest, its workspace settings, the validation profile and the recovery files are
        // serialized with generated metadata so trimmed and AOT builds keep them; the issue requires existing formats to stay
        // byte for byte and readable. Reflection with the previous options is the reference for each public type, the saved
        // manifest embeds exactly that profile and workspace, every saved entry type has generated metadata, and the saved
        // entry lists read back.
        await Test( "Generated project workspace profile and recovery JSON matches the reflection serializer",
            async () =>
            {
                var reflection = new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNameCaseInsensitive = true
                };
                var profile = new ValidationProfile
                {
                    AllowedClasses = ValidationProfile.Set( [ "zeta", "alpha", "čitanje \"quoted\"" ] ),
                    AllowInlineStyles = true
                };
                var state = new WorkspaceState
                {
                    ActiveSide = BookSide.Revision,
                    ActivePath = "book.xhtml",
                    Bookmarks =
                    {
                        new( "b1", BookSide.Revision, "book.xhtml", 3, 4, "Mark", "text" )
                    },
                    ProofingIgnoreRules = { new( OcrArtifact.LineWrap, "teh", "en", ProofingScopeKind.Book ) },
                    ProofingExclusions =
                    {
                        new( "book.xhtml", 1, 2, new( 'f', 64 ) )
                    },
                    DisabledProofingRules = { new( ProofingRuleKind.OcrLookalike, null ) },
                    Annotations = [ new( "a1", AnnotationKind.Note, "yellow", BookSide.Revision, "book.xhtml", 3, 4, "text", "čitanje" ) ],
                    Ink = [ new( "i1", InkTool.Pen, "#000000", 2, BookSide.Revision, "book.xhtml", 3, 4, "text", [ new( 0.25, 0.5 ), new( 0.75, 0.5, 0.4 ) ] ) ]
                };
                state.Split( BookSide.Revision, "book.xhtml", DocumentSplitOrientation.Down );
                // Each saved entry list reads and writes its entries with metadata the generated context must declare.
                var entryTypes = typeof( WorkspaceState ).GetProperties()
                    .Select( property => property.GetCustomAttributes( typeof( System.Text.Json.Serialization.JsonConverterAttribute ), false ) )
                    .SelectMany( attributes => attributes.Cast<System.Text.Json.Serialization.JsonConverterAttribute>() )
                    .Select( attribute => attribute.ConverterType )
                    .Where( converter => converter is { IsGenericType: true } && converter.Name.StartsWith( "SavedEntry", StringComparison.Ordinal ) )
                    .Select( converter => converter!.GetGenericArguments()[ 0 ] )
                    .ToArray();
                Check( entryTypes.Length >= 7 && entryTypes.All( type => ValidationProfile.JsonOptions.TryGetTypeInfo( type, out _ ) ),
                    "The project context lacks the metadata of a saved entry type: " + string.Join( ", ", entryTypes.Where( type => !ValidationProfile.JsonOptions.TryGetTypeInfo( type, out _ ) ) ) );
                Check( profile.ToJson() == ReflectionReference.Serialize( profile, reflection ), "The generated profile JSON differs from the reflection output" );
                Check( System.Text.Json.JsonSerializer.Serialize( state, WorkspaceJson ) == ReflectionReference.Serialize( state, reflection ),
                    "The generated workspace JSON differs from the reflection output" );
                Check( ValidationProfile.FromJson( profile.ToJson() ).AllowedClasses.SequenceEqual( profile.AllowedClasses ), "The profile name set lost its listed order" );

                var project = new ReviewProject
                {
                    Before = await Sample( "original.html" ),
                    After = await Sample( "revision.epub" ),
                    Profile = profile
                };
                var session = new EditingSession( project, state );
                var root = Directory.CreateTempSubdirectory( "bookproof-generated-json" ).FullName;
                try
                {
                    var path = Path.Combine( root, "project.bookproof" );
                    await project.SaveAsync( path );
                    var saved = await ProjectJsonBytes( path );
                    var manifest = System.Text.Json.Nodes.JsonNode.Parse( saved )!;
                    Check( System.Text.Json.Nodes.JsonNode.DeepEquals( manifest[ "Workspace" ],
                        ReflectionReference.SerializeToNode( WorkspaceState.Restore( project.Workspace, project.Before, project.After, false ), reflection ) )
                           && System.Text.Json.Nodes.JsonNode.DeepEquals( manifest[ "Profile" ], ReflectionReference.SerializeToNode( profile, reflection ) ),
                        "The saved manifest does not embed the reflection workspace and profile" );

                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.LoadWarnings.Count == 0 && loaded.Profile.AllowedClasses.SequenceEqual( profile.AllowedClasses ) && loaded.Profile.AllowInlineStyles,
                        "The saved profile did not read back: " + string.Join( "; ", loaded.LoadWarnings ) );
                    Check( loaded.Workspace is { Bookmarks: [ { Id: "b1" } ], ProofingIgnoreRules: [ { Text: "teh" } ], ProofingExclusions: [ { Start: 1, Length: 2 } ], DisabledProofingRules: [ { Rule: ProofingRuleKind.OcrLookalike } ] }
                           && loaded.Workspace.SplitOf( BookSide.Revision, "book.xhtml" ) is { Orientation: DocumentSplitOrientation.Down } && loaded.Workspace.Annotations is [ { Note: "čitanje" } ] && loaded.Workspace.Ink is [ { Points: [ _, { Pressure: 0.4 } ] } ],
                        "The saved entry lists did not read back" );

                    using var recording = RecoverySession.Start( Path.Combine( root, "recovery" ) );
                    var book = session.Open( BookSide.Revision, "book.xhtml" );
                    session.UpdateDraft( book, book.Draft.Replace( "</body>", "<p>Čitanje</p></body>", StringComparison.Ordinal ) );
                    var version = await recording.SaveAsync( session, path );
                    var drafts = await RecoverySession.LoadDraftsAsync( version );
                    Check( ( await File.ReadAllBytesAsync( Path.Combine( version.Directory, "drafts.json" ) ) ).AsSpan().SequenceEqual( ReflectionReference.SerializeToUtf8Bytes( drafts.ToArray() ) )
                           && ( await File.ReadAllBytesAsync( Path.Combine( version.Directory, "version.json" ) ) ).AsSpan().SequenceEqual( ReflectionReference.SerializeToUtf8Bytes( version with
                           {
                               Directory = ""
                           } ) ),
                        "The generated recovery files differ from the reflection output" );
                }
                finally
                {
                    Directory.Delete( root, true );
                }

                return;

                static async Task<byte[]> ProjectJsonBytes( string archive )
                {
                    await using var zip = await ZipFile.OpenReadAsync( archive );
                    await using var entry = await zip.GetEntry( "project.json" )!.OpenAsync();
                    using var bytes = new MemoryStream();
                    await entry.CopyToAsync( bytes );
                    return bytes.ToArray();
                }
            } );
        // Issue #96 (MODE-10): modes persist with versioning and a safe fallback for older projects; legacy, future and
        // malformed workspace settings keep the books and restore safe views. Issue #512 (TD-65): the manifest is rewritten
        // through the asynchronous RewriteProjectJson fixture.
        await Test( "Legacy and malformed workspace settings retain books and use safe views",
            async () =>
            {
                var project = new ReviewProject
                {
                    After = await Sample( "revision.epub" ),
                    Reviewed = [ "retained" ]
                };
                foreach ( var kind in new[] { "legacy", "future", "malformed" } )
                {
                    var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                    try
                    {
                        await project.SaveAsync( path );
                        await RewriteProjectJson( path,
                            node =>
                            {
                                switch ( kind )
                                {
                                    case "legacy":
                                        node[ "Version" ] = 1;
                                        node.Remove( "Workspace" );
                                        node.Remove( "Citations" );
                                        break;
                                    case "future":
                                        node[ "Workspace" ]![ "Version" ] = 999;
                                        break;
                                    default:
                                        node[ "Workspace" ]![ "Mode" ] = "unsupported-mode";
                                        break;
                                }
                            } );
                        var loaded = await ReviewProject.LoadAsync( path );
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
            } );
        await Test( "Workspace restoration rejects stale resources and bounds invalid view values without mutating live state",
            async () =>
            {
                var after = await Sample( "revision.epub" );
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
                Check( view is { SelectionEnd: int.MaxValue, SourceFontSize: double.NaN }, "Restoration mutated live state" );
            } );
        await Test( "Workspace retains a different current resource for each source",
            async () =>
            {
                var before = await Sample( "original.html" );
                var after = await Sample( "revision.epub" );
                var state = new WorkspaceState
                {
                    ActiveSide = BookSide.Original,
                    ActivePath = "original.html",
                    Scope = BookViewScope.CurrentHtml,
                    ActiveResources =
                    {
                        [ BookSide.Revision ] = "nav.xhtml"
                    }
                };
                var restored = WorkspaceState.Restore( state, before, after, false );
                Check( restored.ResourceFor( BookSide.Revision, after ) == "nav.xhtml" && restored is { ActiveSide: BookSide.Original, ActivePath: "original.html" } );
                restored.ActiveSide = BookSide.Revision;
                restored.ActivePath = "missing.xhtml";
                Check( restored.ResourceFor( BookSide.Revision, after ) == "nav.xhtml" && restored.ActivePath == "nav.xhtml" );
            } );
        // TD-83/TD-82 (#636/#635): readers such as availability checks resolve a side's resource without remembering it, so
        // asking which document a side shows never moves the active document; ResourceFor resolves the same one and records it.
        await Test( "Peeking a side's resource resolves what ResourceFor resolves without changing the active document",
            async () =>
            {
                var after = await Sample( "revision.epub" );
                var state = new WorkspaceState
                {
                    ActiveSide = BookSide.Revision,
                    ActivePath = "missing.xhtml",
                    Scope = BookViewScope.CurrentHtml
                };
                var peeked = state.PeekResourceFor( BookSide.Revision, after );
                Check( peeked is not null && state.ActivePath == "missing.xhtml" && !state.ActiveResources.ContainsKey( BookSide.Revision ),
                    "Peeking changed the active document: " + state.ActivePath );
                Check( state.ResourceFor( BookSide.Revision, after ) == peeked && state.ActivePath == peeked && state.ActiveResources[ BookSide.Revision ] == peeked,
                    "ResourceFor did not resolve and record the peeked resource" );
            } );
        await Test( "Source encoding metadata agrees with decoding declarations and byte-order marks",
            () =>
            {
                Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
                var legacy = Encoding.GetEncoding( 1250 ).GetBytes( "<html><head><meta charset='windows-1250'/></head><body>Encoding fixture</body></html>" );
                Check( Book.SourceEncodingName( legacy ) == "windows-1250" && Book.Decode( legacy ).Contains( "Encoding fixture" ) );
                var utf16 = Encoding.Unicode.GetPreamble().Concat( Encoding.Unicode.GetBytes( "<html><body>UTF16 fixture</body></html>" ) ).ToArray();
                Check( Book.SourceEncodingName( utf16 ) == "utf-16" && Book.Decode( utf16 ).Contains( "UTF16 fixture" ) );
                var utf8 = Encoding.UTF8.GetPreamble().Concat( "<html><body>UTF8 fixture</body></html>"u8.ToArray() ).ToArray();
                Check( Book.SourceEncodingName( utf8 ) == "utf-8" && Book.Decode( utf8 ).Contains( "UTF8 fixture" ) );
                return Task.CompletedTask;
            } );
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
                    var book = await Book.LoadBytesAsync( "legacy.html", bytes );
                    Check( ( await book.ExportBytesAsync() ).SequenceEqual( bytes ) );
                    var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                    try
                    {
                        await new ReviewProject
                        {
                            Before = book
                        }.SaveAsync( path );
                        var loaded = await ReviewProject.LoadAsync( path );
                        Check( loaded.Before!.GetDocumentSource( "legacy.html" ) == book.GetDocumentSource( "legacy.html" ) );
                        Check( ( await loaded.Before.ExportBytesAsync() ).SequenceEqual( bytes ) && loaded.Before.Resources[ "legacy.html" ].SequenceEqual( bytes ) );
                    }
                    finally
                    {
                        File.Delete( path );
                    }
                }
            } );
        // Issue #101 (SAVE-06): unchanged resources keep their bytes and legacy HTML encodings recover; edited standalone
        // HTML exports as UTF-8, and old main assets of a version one project cannot overwrite the edits. Issue #512
        // (TD-65): the manifest is rewritten through the asynchronous RewriteProjectJson fixture.
        await Test( "Edited standalone HTML exports UTF8 and old main assets cannot overwrite edits",
            async () =>
            {
                Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
                const string original = "<html><head><meta charset='windows-1250'/></head><body><p>Old text.</p></body></html>";
                var bytes = Encoding.GetEncoding( 1250 ).GetBytes( original );
                var book = await Book.LoadBytesAsync( "legacy.html", bytes );
                var projection = TextProjection.Build( book, new CompareOptions() );
                TextEditor.Replace( projection, 0, 3, "Edited" );
                var edited = await book.ExportBytesAsync();
                var reloaded = await Book.LoadBytesAsync( "legacy.html", edited );
                Check( reloaded.Documents[ 0 ].Dom.Body!.TextContent.Contains( "Edited text." ) && Book.SourceEncodingName( edited ) == "utf-8" );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await new ReviewProject
                    {
                        After = book
                    }.SaveAsync( path );
                    await RewriteProjectJson( path,
                        json =>
                        {
                            json[ "Version" ] = 1;
                            json.Remove( "Workspace" );
                        }, changeEntries: zip => AddEntry( zip, "after-assets/legacy.html", bytes ) );
                    var restored = await ReviewProject.LoadAsync( path );
                    Check( restored.After!.Documents[ 0 ].Dom.Body!.TextContent.Contains( "Edited text." ) );
                    Check( ( await restored.After.ExportBytesAsync() ).SequenceEqual( edited ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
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
                        Before = await Book.LoadBytesAsync( "legacy.html", raw )
                    };
                    var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                    try
                    {
                        await project.SaveAsync( path );
                        await RewriteProjectJson( path,
                            json =>
                            {
                                json[ "Version" ] = 1;
                                json.Remove( "Workspace" );
                            },
                            changeEntries: async zip =>
                            {
                                zip.GetEntry( "before.bin" )!.Delete();
                                await AddEntry( zip, "before.bin", Encoding.UTF8.GetBytes( source ) );
                                await AddEntry( zip, "before-assets/legacy.html", raw );
                            } );
                        var loaded = await ReviewProject.LoadAsync( path );
                        Check( ( await loaded.Before!.ExportBytesAsync() ).SequenceEqual( raw ) );
                        Check( loaded.Before.GetDocumentSource( "legacy.html" ) == source );
                    }
                    finally
                    {
                        File.Delete( path );
                    }
                }
            } );
        await Test( "Save acknowledgements only clear the captured version and cannot hide drafts",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                var version = session.ChangeVersion;
                session.Touch();
                Check( !session.MarkSaved( version ) && session.Dirty );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Version draft" ) );
                Check( !session.MarkSaved( session.ChangeVersion ) && session.HasDrafts );
                await session.ApplyDraftsAsync();
                Check( session.MarkSaved( session.ChangeVersion ) && session is { Dirty: false, HasDrafts: false } );
            } );
        await Test( "Applying captured drafts retains newer edits from buffer notifications",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                var main = session.Open( BookSide.Revision, "book.xhtml" );
                var nav = session.Open( BookSide.Revision, "nav.xhtml" );
                session.UpdateDraft( main, main.Draft.Replace( "OCR error", "Captured main" ) );
                session.UpdateDraft( nav, nav.Draft.Replace( "</title>", " captured</title>" ) );
                var newer = nav.Draft.Replace( " captured</title>", " newer</title>" );
                var delivered = false;
                main.Changed += ( _, _ ) =>
                {
                    if ( delivered || !main.Baseline.Contains( "Captured main" ) )
                    {
                        return;
                    }

                    delivered = true;
                    session.UpdateDraft( nav, newer );
                };
                await session.ApplyDraftsAsync();
                Check( delivered && nav.Draft == newer && nav.Modified && session.Dirty );
                Check( session.Project.After!.GetDocumentSource( "nav.xhtml" ).Contains( " captured</title>" ) && !session.Project.After.GetDocumentSource( "nav.xhtml" ).Contains( " newer</title>" ) );
                Check( !session.MarkSaved( session.ChangeVersion ) );
            } );
        await Test( "Failed project serialization leaves the previous file and removes staging files",
            async () =>
            {
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                var project = new ReviewProject
                {
                    Before = await Html( "<p>Preserved project.</p>" )
                };
                try
                {
                    await project.SaveAsync( path );
                    var previous = await File.ReadAllBytesAsync( path );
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
                        await broken.SaveAsync( path );
                    }
                    catch ( ArgumentOutOfRangeException )
                    {
                        failed = true;
                    }
                    Check( failed && ( await File.ReadAllBytesAsync( path ) ).SequenceEqual( previous ) );
                    Check( Directory.GetFiles( Path.GetDirectoryName( path )!, Path.GetFileName( path ) + ".*.tmp" ).Length == 0 );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        // Issue #104 (SAVE-05): an exported revision copy keeps the EPUB mimetype, manifest, spine and encoding
        // requirements, its package resources and the required ZIP layout.
        await Test( "Reviewed EPUB copy retains package resources, spine and required ZIP layout",
            async () =>
            {
                var book = await Sample( "revision.epub" );
                var resources = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
                await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", "Č ć Ж — exported" ) );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".epub" );
                try
                {
                    await EpubExport.WriteCopyAsync( book, path, [] );
                    var bytes = await File.ReadAllBytesAsync( path );
                    Check( BitConverter.ToUInt32( bytes, 0 ) == 0x04034b50 && BitConverter.ToUInt16( bytes, 8 ) == 0 && BitConverter.ToUInt16( bytes, 28 ) == 0, "mimetype must be the first stored entry with no extra fields" );
                    await using ( var zip = await ZipFile.OpenReadAsync( path ) )
                    {
                        Check( zip.Entries[ 0 ].FullName == "mimetype" );
                        using var reader = new StreamReader( await zip.Entries[ 0 ].OpenAsync() );
                        Check( await reader.ReadToEndAsync() == "application/epub+zip" );
                    }
                    var loaded = await Book.LoadAsync( path );
                    Check( loaded.PackagePath == book.PackagePath && loaded.Documents.Select( d => d.Path ).SequenceEqual( book.Documents.Select( d => d.Path ) ) );
                    Check( loaded.GetDocumentSource( "book.xhtml" ).Contains( "Č ć Ж — exported" ) && Book.SourceEncodingName( loaded.Resources[ "book.xhtml" ] ) == "utf-8" );
                    foreach ( var ( resource, original ) in resources.Where( r => r.Key != "book.xhtml" && r.Key != "mimetype" ) )
                    {
                        Check( loaded.Resources[ resource ].SequenceEqual( original ), "Changed unrelated resource: " + resource );
                    }

                    Check( ( await File.ReadAllBytesAsync( book.SourcePath! ) ).SequenceEqual( book.OriginalContent ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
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
                    var book = await Book.LoadAsync( input );
                    var previous = await File.ReadAllBytesAsync( input );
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
                            await EpubExport.WriteCopyAsync( book, path, [] );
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
                                await EpubExport.WriteCopyAsync( book, path, [] );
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
                    await File.WriteAllTextAsync( destination, "Existing reviewed output" );
                    using ( var cancelled = new CancellationTokenSource() )
                    {
                        await cancelled.CancelAsync();
                        var rejected = false;
                        try
                        {
                            await EpubExport.WriteCopyAsync( book, destination, [], cancelled.Token );
                        }
                        catch ( OperationCanceledException )
                        {
                            rejected = true;
                        }
                        Check( rejected && await File.ReadAllTextAsync( destination, CancellationToken.None ) == "Existing reviewed output" );
                    }
                    var blocked = Path.Combine( directory, "blocked.epub" );
                    Directory.CreateDirectory( blocked );
                    var failed = false;
                    try
                    {
                        await EpubExport.WriteCopyAsync( book, blocked, [] );
                    }
                    catch ( IOException )
                    {
                        failed = true;
                    }
                    Check( failed && Directory.Exists( blocked ) && Directory.GetFiles( directory, "*.tmp" ).Length == 0 );
                    Check( ( await File.ReadAllBytesAsync( input ) ).SequenceEqual( previous ) );
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } );
        await Test( "Revision input identity survives draft, style, correction and Undo transactions",
            async () =>
            {
                var path = Path.Combine( SamplesDirectory, "revision.epub" );
                var session = new EditingSession( new ReviewProject
                {
                    Before = await Sample( "original.html" )
                } );
                session.SetBook( BookSide.Revision, await Book.LoadAsync( path ) );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Identity edit" ) );
                await session.ApplyDraftsAsync();
                Check( session.Project.After!.SourcePath == path );
                await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) );
                Check( session.Project.After.SourcePath == path );
                await session.UndoAsync();
                Check( session.Project.After.SourcePath == path );
                await session.RedoAsync();
                Check( session.Project.After.SourcePath == path );
                var comparison = ComparisonEngine.Compare( session.Project.Before!, session.Project.After, new CompareOptions() );
                var change = comparison.Changes.First();
                await session.ReplaceChangeAsync( comparison, change, change.BeforeText );
                Check( session.Project.After.SourcePath == path );
            } );
        // Issue #108 (EPUB-01): the resource tree shows every resource in its group; the catalog uses manifest media types
        // and spine order without decoding binary assets. Issue #512 (TD-65): the EPUB is built through the asynchronous
        // EpubBytes fixture.
        await Test( "Resource catalog uses manifest types and spine order without decoding binary assets",
            async () =>
            {
                using var memory = new MemoryStream( await EpubBytes( "OPS/package.opf",
                    new Dictionary<string, byte[]>
                    {
                        [ "OPS/package.opf" ] = [ .. "<package><metadata/><manifest><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/><item id='b' href='b.xhtml' media-type='application/xhtml+xml'/><item id='nav' href='nav.xhtml' media-type='application/xhtml+xml'/><item id='style' href='strange-style' media-type='text/css'/><item id='image' href='strange-image' media-type='image/png'/><item id='font' href='strange-font' media-type='font/woff2'/></manifest><spine><itemref idref='b'/><itemref idref='a'/></spine></package>"u8 ],
                        [ "OPS/a.xhtml" ] = [ .. "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p>A</p></body></html>"u8 ],
                        [ "OPS/b.xhtml" ] = [ .. "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>B</title></head><body><p>B</p></body></html>"u8 ],
                        [ "OPS/nav.xhtml" ] = [ .. "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Navigation</title></head><body><p>Contents</p></body></html>"u8 ],
                        [ "OPS/strange-style" ] = [ .. "p { color: #123456; }"u8 ],
                        [ "OPS/strange-image" ] = [ 0xff, 0x89, 0 ],
                        [ "OPS/strange-font" ] = [ 0xff, 0, 1 ],
                        [ "OPS/unknown.bin" ] = [ 0xff, 0xfe, 0xff ]
                    } ) );
                var book = await Book.LoadStreamAsync( "catalog.epub", memory );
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
            } );
        // Introduced by commit 7000b5e6 ("Keep file format and markup syntax vocabulary in Core/Markup"); no issue is
        // recorded for it. It protects the rule in AGENTS.md that one owner in Core/Markup supplies media types, text
        // resources and CSS references.
        await Test( "Format vocabulary infers media types text resources XML markers and CSS references from one owner",
            async () =>
            {
                var book = await Html( "<p>Body</p>" );
                book.Resources[ "art.svg" ] = [ .. "<svg xmlns='http://www.w3.org/2000/svg'/>"u8 ];
                book.Resources[ "toc.ncx" ] = [ .. "<ncx/>"u8 ];
                book.Resources[ "data.xml" ] = [ .. "<data/>"u8 ];
                book.Resources[ "blob.bin" ] = [ 0xff ];
                Check( book.GetResource( "art.svg" ) is { MediaType: "image/svg+xml", Group: ResourceGroup.Images, IsText: true } );
                Check( book.GetResource( "toc.ncx" ) is { MediaType: "application/x-dtbncx+xml", Group: ResourceGroup.Package, IsText: true } );
                Check( book.GetResource( "data.xml" ) is { MediaType: "application/xml", Group: ResourceGroup.Package, IsText: true } );
                Check( book.GetResource( "blob.bin" ) is { MediaType: "application/octet-stream", Group: ResourceGroup.Other, IsText: false } );
                Check( WorkspaceState.IsTextResource( book, "art.svg" ) && WorkspaceState.IsTextResource( book, "toc.ncx" ) && !WorkspaceState.IsTextResource( book, "blob.bin" ) );
                book.Documents[ 0 ].Edit( dom => dom.Body!.SetAttribute( MarkupAttributes.Lang, "sr-Latn" ) );
                Check( book.Documents[ 0 ].Serialize().StartsWith( "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n", StringComparison.Ordinal ), "Edited markup lost its UTF-8 XML declaration" );
                Check( ( await Html( "<p>Legacy</p>", name: "legacy.htm" ) ).Documents.Count == 1 );
                var rejected = false;
                try
                {
                    await Html( "<p>Plain</p>", name: "notes.txt" );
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
            } );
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

                var book = await Html( "<p>x</p>", "<meta name='author' content='Ana'/>" );
                Check( book.Metadata.Any( item => item is { Name: "title", Attributes: "title" } ) && book.Metadata.Any( item => item is { Name: "author", Value: "Ana", Attributes: "meta[name]" } ),
                    "Standalone metadata provenance used prose instead of markup names" );

                var before = await Html( "<p>A<a href='#n1' epub:type='noteref'>1</a></p><aside id='n1' epub:type='footnote'><p>Note</p></aside>" );
                var after = await Html( "<p>A</p>" );
                var wholeBook = Inspector.CompareSemantics( before, after ).First( row => row.Location == "Whole book" );
                Check( wholeBook.DisplayLocation == ErrorText.InspectionWholeBookLocation, "Book-wide comparison locations bypassed the catalog" );
            } );
        await Test( "Resource catalog reports committed edited sizes and preserves standalone assets",
            async () =>
            {
                var book = await Html( "<p>Short</p>" );
                book.Resources[ "image.png" ] = [ 0xff, 0x80 ];
                book.Resources[ "font.woff2" ] = [ 0x80, 0xff ];
                book.Resources[ "main.css" ] = [ .. "p { color: blue; }"u8 ];
                var projection = TextProjection.Build( book, new CompareOptions() );
                TextEditor.Replace( projection, 0, 5, "Longer committed text" );
                var catalog = book.GetResourceCatalog();
                Check( catalog.Single( r => r.IsContent ).ByteLength == Encoding.UTF8.GetByteCount( book.Documents[ 0 ].Serialize() ) );
                Check( book.GetResource( book.Documents[ 0 ].Path ) == catalog.Single( resource => resource.IsContent ) );
                Check( catalog.Single( r => r.Path == "image.png" ).Group == ResourceGroup.Images && catalog.Single( r => r.Path == "font.woff2" ).Group == ResourceGroup.Fonts && catalog.Single( r => r.Path == "main.css" ).Group == ResourceGroup.Styles );
            } );
    }
}
