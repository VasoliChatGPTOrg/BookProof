using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // Introduced by 2c3d0677 "Make project archive and PDF input operations cancellable" (no issue cited): a project
    // archive owns its source bytes and saves the captured version despite later replacement, and a cancelled save or
    // load leaves the file unchanged. Issue #512 (TD-65): the pre-cancelled token source is scoped to the calls that
    // must observe it.
    [ Fact( DisplayName = "Project archives own source bytes and save the captured version despite later replacement" ) ]
    public async Task ProjectArchive()
    {
        var path = Path.Combine( Path.GetTempPath(), $"bookproof-{Guid.NewGuid():N}.bookproof" );
        try
        {
            var html = "<html><body><p>Captured original</p></body></html>"u8.ToArray();
            var original = await Book.LoadBytesAsync( "original.html", html, ct: TestContext.Current.CancellationToken );
            var pdf = new byte[] { 1, 2, 3 };
            var project = new ReviewProject
            {
                Before = original,
                PdfContent = [ .. pdf ]
            };
            html[ 0 ] = 0;
            pdf[ 0 ] = 0;
            var replacement = await Book.LoadBytesAsync( "replacement.html", [ .. "<html><body><p>Replacement</p></body></html>"u8 ], ct: TestContext.Current.CancellationToken );
            var session = new EditingSession( project );
            var saving = project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            session.SetBook( BookSide.Original, replacement );
            session.ReplacePdf( [ 4, 5, 6 ], null, 1, preserveAlignment: false );
            await saving;
            var restored = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( restored.Before is { Name: "original.html" } && restored.Before.OriginalContent[ 0 ] == ( byte ) '<' );
            Assert.True( restored.PdfContent.SequenceEqual( new byte[] { 1, 2, 3 } ) );
            var saved = await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            using ( var cancellation = new CancellationTokenSource() )
            {
                await cancellation.CancelAsync();
                await ExpectCanceled( () => project.SaveAsync( path, cancellation.Token ) );
                await ExpectCanceled( () => ReviewProject.LoadAsync( path, cancellation.Token ) );
            }

            Assert.True( ( await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken ) ).SequenceEqual( saved ) );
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
    }

    // Issue #96 (MODE-10): modes and focus persist in a versioned project; its workspace axes and source state restore
    // independently.
    [ Fact( DisplayName = "Versioned projects restore independent workspace axes and source state" ) ]
    public async Task VersionedProject()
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
        Assert.True( ReferenceEquals( project.Workspace, state ) && ReferenceEquals( session.Workspace, state ) );
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
        try
        {
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var restored = loaded.Workspace;
            Assert.True( restored is { Mode: WorkMode.Compare, Editor: EditorView.Code, Flow: DocumentFlow.Continuous, PageBreaks: PageBreakDisplay.Line, Scope: BookViewScope.EntireEpub } );
            Assert.True( restored is { ActiveSide: BookSide.Original, ActivePath: "original.html", ThreeWay: true, PdfFocused: true } );
            Assert.True( restored is { FollowPdf: false, SyncScrolling: false, ShowRuler: true, ManualCompletionOnly: true, DarkPaper: true, RibbonCollapsed: true, RibbonTab: StudioRibbonTab.Epub, InspectorPinned: true, NavigatorPinned: true } );
            var view = restored.ViewFor( BookSide.Original, "original.html" );
            Assert.True( view is { SelectionStart: 10, SelectionEnd: 15, SourceFontSize: 21, Zoom: 1.4, Position.SourceOffset: 12 } );
            Assert.True( restored.ViewFor( BookSide.Revision, "book.xhtml" ).Editor == EditorView.Split
                && restored.ViewFor( BookSide.Revision, "book.xhtml" ).SelectionStart == 20
                && restored.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == .62 );
            Assert.True( project.After.Resources.All( p => loaded.After!.Resources[ p.Key ].SequenceEqual( p.Value ) ), "View persistence changed EPUB resources" );
            await using var zip = await ZipFile.OpenReadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            using var manifest = await JsonDocument.ParseAsync( await zip.GetEntry( "project.json" )!.OpenAsync( cancellationToken: TestContext.Current.CancellationToken ), cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( manifest.RootElement.GetProperty( "Version" ).GetInt32() == 2
                && manifest.RootElement.GetProperty( "Workspace" ).GetProperty( "Version" ).GetInt32() == 1 );
        }
        finally
        {
            File.Delete( path );
        }
    }

    // TD-75 (#621): the project manifest, workspace settings and validation profile (recovery now in Shell, #651) are
    // serialized with generated metadata so trimmed and AOT builds keep them; the issue requires existing formats to stay
    // byte for byte and readable. Reflection with the previous options is the reference for each public type, the saved
    // manifest embeds exactly that profile and workspace, every saved entry type has generated metadata, and the saved
    // entry lists read back.
    [ Fact( DisplayName = "Generated project workspace and profile JSON matches the reflection serializer" ) ]
    public async Task GeneratedProject()
    {
        var reflection = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };
        var project = ( await GeneratedProjectSession() ).Project;
        var profile = project.Profile;
        var state = project.Workspace;
        // Each saved entry list reads and writes its entries with metadata the generated context must declare.
        var entryTypes = typeof( WorkspaceState ).GetProperties()
            .Select( property => property.GetCustomAttributes( typeof( JsonConverterAttribute ), false ) )
            .SelectMany( attributes => attributes.Cast<JsonConverterAttribute>() )
            .Select( attribute => attribute.ConverterType )
            .Where( converter => converter is { IsGenericType: true }
            && converter.Name.StartsWith( "SavedEntry", StringComparison.Ordinal ) )
            .Select( converter => converter!.GetGenericArguments()[ 0 ] )
            .ToArray();
        Assert.True( entryTypes.Length >= 7
            && entryTypes.All( type => ValidationProfile.JsonOptions.TryGetTypeInfo( type, out _ ) ),
            "The project context lacks the metadata of a saved entry type: " + string.Join( ", ", entryTypes.Where( type => !ValidationProfile.JsonOptions.TryGetTypeInfo( type, out _ ) ) ) );
        Assert.True( profile.ToJson() == ReflectionReference.Serialize( profile, reflection ), "The generated profile JSON differs from the reflection output" );
        Assert.True( JsonSerializer.Serialize( state, WorkspaceJson ) == ReflectionReference.Serialize( state, reflection ), "The generated workspace JSON differs from the reflection output" );
        Assert.True( ValidationProfile.FromJson( profile.ToJson() ).AllowedClasses.SequenceEqual( profile.AllowedClasses ), "The profile name set lost its listed order" );
        var root = Directory.CreateTempSubdirectory( "bookproof-generated-json" ).FullName;
        try
        {
            var path = Path.Combine( root, "project.bookproof" );
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var saved = await ProjectJsonBytes( path );
            var manifest = JsonNode.Parse( saved )!;
            Assert.True( JsonNode.DeepEquals( manifest[ "Workspace" ], ReflectionReference.SerializeToNode( WorkspaceState.Restore( project.Workspace, project.Before, project.After, false ), reflection ) )
                && JsonNode.DeepEquals( manifest[ "Profile" ], ReflectionReference.SerializeToNode( profile, reflection ) ),
                "The saved manifest does not embed the reflection workspace and profile" );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( loaded.LoadWarnings.Count == 0
                && loaded.Profile.AllowedClasses.SequenceEqual( profile.AllowedClasses )
                && loaded.Profile.AllowInlineStyles, "The saved profile did not read back: " + string.Join( "; ", loaded.LoadWarnings ) );
            Assert.True( loaded.Workspace is { Bookmarks: [ { Id: "b1" } ], ProofingIgnoreRules: [ { Text: "teh" } ], ProofingExclusions: [ { Start: 1, Length: 2 } ], DisabledProofingRules: [ { Rule: ProofingRuleKind.OcrLookalike } ] }
                && loaded.Workspace.SplitOf( BookSide.Revision, "book.xhtml" ) is { Orientation: DocumentSplitOrientation.Down }
                && loaded.Workspace.Annotations is [ { Note: "čitanje" } ]
                && loaded.Workspace.Ink is [ { Points: [ _, { Pressure: 0.4 } ] } ],
                "The saved entry lists did not read back" );
        }
        finally
        {
            Directory.Delete( root, true );
        }

        return;
        static async Task<byte[]> ProjectJsonBytes( string archive )
        {
            await using var zip = await ZipFile.OpenReadAsync( archive, cancellationToken: TestContext.Current.CancellationToken );
            await using var entry = await zip.GetEntry( "project.json" )!.OpenAsync( cancellationToken: TestContext.Current.CancellationToken );
            using var bytes = new MemoryStream();
            await entry.CopyToAsync( bytes );
            return bytes.ToArray();
        }
    }

    // Issue #96 (MODE-10): modes persist with versioning and a safe fallback for older projects; legacy, future and
    // malformed workspace settings keep the books and restore safe views. Issue #512 (TD-65): the manifest is rewritten
    // through the asynchronous RewriteProjectJson fixture.
    [ Fact( DisplayName = "Legacy and malformed workspace settings retain books and use safe views" ) ]
    public async Task LegacyProject()
    {
        var project = new ReviewProject
        {
            After = await Sample( "revision.epub" ),
            Reviewed = [ "retained" ]
        };
        foreach ( var kind in new[] { "legacy", "future", "malformed" }

        )
        {
            var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
            try
            {
                await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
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
                var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
                Assert.True( loaded.After!.GetDocumentSource( "book.xhtml" ) == project.After.GetDocumentSource( "book.xhtml" )
                    && loaded.Reviewed.Contains( "retained" ) );
                Assert.True( loaded.Workspace is { Mode: WorkMode.Edit, ActiveSide: BookSide.Revision, ActivePath: "book.xhtml" } );
                Assert.True( loaded.Citations.Items.IsEmpty && loaded.Citations.Occurrences.IsEmpty );
                Assert.True( loaded.LoadWarnings.Count == ( kind == "legacy" ? 0 : 2 ) && loaded.RequiresCompatibilityCopy == ( kind != "legacy" ) );
            }
            finally
            {
                File.Delete( path );
            }
        }
    }

    [ Fact( DisplayName = "Workspace restoration rejects stale resources and bounds invalid view values without mutating live state" ) ]
    public async Task RestoreWorkspace()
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
        Assert.True( restored is { Mode: WorkMode.Edit, ActiveSide: BookSide.Revision, ActivePath: "book.xhtml", PdfFocused: false } );
        Assert.True( clean.SelectionStart == 0
            && clean.SelectionEnd == after.GetDocumentSource( "book.xhtml" ).Length
            && clean is { SourceFontSize: 13, Zoom: 1, SplitRatio: .5 } );
        Assert.True( clean.Position is { Side: BookSide.Revision, Path: "book.xhtml", ElementId: null } && restored.Documents.Count == 1 );
        Assert.True( view is { SelectionEnd: int.MaxValue, SourceFontSize: double.NaN }, "Restoration mutated live state" );
    }

    [ Fact( DisplayName = "Workspace retains a different current resource for each source" ) ]
    public async Task RetainWorkspace()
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
        Assert.True( restored.ResourceFor( BookSide.Revision, after ) == "nav.xhtml"
            && restored is { ActiveSide: BookSide.Original, ActivePath: "original.html" } );
        restored.ActiveSide = BookSide.Revision;
        restored.ActivePath = "missing.xhtml";
        Assert.True( restored.ResourceFor( BookSide.Revision, after ) == "nav.xhtml" && restored.ActivePath == "nav.xhtml" );
    }

    // TD-83/TD-82 (#636/#635): readers such as availability checks resolve a side's resource without remembering it, so
    // asking which document a side shows never moves the active document; ResourceFor resolves the same one and records it.
    [ Fact( DisplayName = "Peeking a side's resource resolves what ResourceFor resolves without changing the active document" ) ]
    public async Task SidePreview()
    {
        var after = await Sample( "revision.epub" );
        var state = new WorkspaceState
        {
            ActiveSide = BookSide.Revision,
            ActivePath = "missing.xhtml",
            Scope = BookViewScope.CurrentHtml
        };
        var peeked = state.PeekResourceFor( BookSide.Revision, after );
        Assert.True( peeked is not null
            && state.ActivePath == "missing.xhtml"
            && !state.ActiveResources.ContainsKey( BookSide.Revision ), "Peeking changed the active document: " + state.ActivePath );
        Assert.True( state.ResourceFor( BookSide.Revision, after ) == peeked
            && state.ActivePath == peeked
            && state.ActiveResources[ BookSide.Revision ] == peeked, "ResourceFor did not resolve and record the peeked resource" );
    }

    [ Fact( DisplayName = "Source encoding metadata agrees with decoding declarations and byte-order marks" ) ]
    public void SourceEncoding()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        var legacy = Encoding.GetEncoding( 1250 ).GetBytes( "<html><head><meta charset='windows-1250'/></head><body>Encoding fixture</body></html>" );
        Assert.True( Book.SourceEncodingName( legacy ) == "windows-1250" && Book.Decode( legacy ).Contains( "Encoding fixture" ) );
        var utf16 = Encoding.Unicode.GetPreamble().Concat( Encoding.Unicode.GetBytes( "<html><body>UTF16 fixture</body></html>" ) ).ToArray();
        Assert.True( Book.SourceEncodingName( utf16 ) == "utf-16" && Book.Decode( utf16 ).Contains( "UTF16 fixture" ) );
        var utf8 = Encoding.UTF8.GetPreamble().Concat( "<html><body>UTF8 fixture</body></html>"u8.ToArray() ).ToArray();
        Assert.True( Book.SourceEncodingName( utf8 ) == "utf-8" && Book.Decode( utf8 ).Contains( "UTF8 fixture" ) );
    }

    [ Fact( DisplayName = "Untouched standalone encodings survive export and portable projects byte-for-byte" ) ]
    public async Task UnchangedStandalone()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        foreach ( var encoding in new[] { Encoding.GetEncoding( 1250 ), Encoding.Unicode }

        )
        {
            var text = "<html><head><meta charset='" + encoding.WebName + "'/></head><body><p>č ć š ж</p></body></html>";
            if ( encoding.CodePage == 1250 )
            {
                text = text.Replace( "ж", "ž" );
            }

            var bytes = encoding.GetPreamble().Concat( encoding.GetBytes( text ) ).ToArray();
            var book = await Book.LoadBytesAsync( "legacy.html", bytes, ct: TestContext.Current.CancellationToken );
            Assert.True( ( await book.ExportBytesAsync( ct: TestContext.Current.CancellationToken ) ).SequenceEqual( bytes ) );
            var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
            try
            {
                await new ReviewProject
                {
                    Before = book
                }.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
                var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
                Assert.True( loaded.Before!.GetDocumentSource( "legacy.html" ) == book.GetDocumentSource( "legacy.html" ) );
                Assert.True( ( await loaded.Before.ExportBytesAsync( ct: TestContext.Current.CancellationToken ) ).SequenceEqual( bytes ) && loaded.Before.Resources[ "legacy.html" ].SequenceEqual( bytes ) );
            }
            finally
            {
                File.Delete( path );
            }
        }
    }

    // Issue #101 (SAVE-06): unchanged resources keep their bytes and legacy HTML encodings recover; edited standalone
    // HTML exports as UTF-8, and old main assets of a version one project cannot overwrite the edits. Issue #512
    // (TD-65): the manifest is rewritten through the asynchronous RewriteProjectJson fixture.
    [ Fact( DisplayName = "Edited standalone HTML exports UTF8 and old main assets cannot overwrite edits" ) ]
    public async Task EditedStandalone()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        const string original = "<html><head><meta charset='windows-1250'/></head><body><p>Old text.</p></body></html>";
        var bytes = Encoding.GetEncoding( 1250 ).GetBytes( original );
        var book = await Book.LoadBytesAsync( "legacy.html", bytes, ct: TestContext.Current.CancellationToken );
        var projection = TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );
        TextEditor.Replace( projection, 0, 3, "Edited" );
        var edited = await book.ExportBytesAsync( ct: TestContext.Current.CancellationToken );
        var reloaded = await Book.LoadBytesAsync( "legacy.html", edited, ct: TestContext.Current.CancellationToken );
        Assert.True( reloaded.Documents[ 0 ].Dom.Body!.TextContent.Contains( "Edited text." ) && Book.SourceEncodingName( edited ) == "utf-8" );
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
        try
        {
            await new ReviewProject
            {
                After = book
            }.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            await RewriteProjectJson( path, json =>
            {
                json[ "Version" ] = 1;
                json.Remove( "Workspace" );
            }, changeEntries: zip => AddEntry( zip, "after-assets/legacy.html", bytes ) );
            var restored = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.Contains( "Edited text.", restored.After!.Documents[ 0 ].Dom.Body!.TextContent );
            Assert.True( ( await restored.After.ExportBytesAsync( ct: TestContext.Current.CancellationToken ) ).SequenceEqual( edited ) );
        }
        finally
        {
            File.Delete( path );
        }
    }

    // Issue #101 (SAVE-06): legacy HTML encodings recover; a version one project restores re-encoded unchanged HTML
    // from its preserved assets. Issue #512 (TD-65): the manifest is rewritten through the asynchronous
    // RewriteProjectJson fixture.
    [ Fact( DisplayName = "Version one projects recover re-encoded unchanged HTML from preserved assets" ) ]
    public async Task VersionOne()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        foreach ( var encoding in new[] { Encoding.GetEncoding( 1250 ), Encoding.Unicode }

        )
        {
            var source = "<html><head><meta charset='" + encoding.WebName + "'/></head><body><p>č ć ž</p></body></html>";
            var raw = encoding.GetPreamble().Concat( encoding.GetBytes( source ) ).ToArray();
            var project = new ReviewProject
            {
                Before = await Book.LoadBytesAsync( "legacy.html", raw, ct: TestContext.Current.CancellationToken )
            };
            var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
            try
            {
                await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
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
                var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
                Assert.True( ( await loaded.Before!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ) ).SequenceEqual( raw ) );
                Assert.True( loaded.Before.GetDocumentSource( "legacy.html" ) == source );
            }
            finally
            {
                File.Delete( path );
            }
        }
    }

    [ Fact( DisplayName = "Save acknowledgements only clear the captured version and cannot hide drafts" ) ]
    public async Task SaveAcknowledgement()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
        var version = session.ChangeVersion;
        session.Touch();
        Assert.True( !session.MarkSaved( version ) && session.Dirty );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Version draft" ) );
        Assert.True( !session.MarkSaved( session.ChangeVersion ) && session.HasDrafts );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.MarkSaved( session.ChangeVersion ) && session is { Dirty: false, HasDrafts: false } );
    }

    [ Fact( DisplayName = "Applying captured drafts retains newer edits from buffer notifications" ) ]
    public async Task ApplySnapshot()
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
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( delivered && nav.Draft == newer && nav.Modified && session.Dirty );
        Assert.True( session.Project.After!.GetDocumentSource( "nav.xhtml" ).Contains( " captured</title>" )
            && !session.Project.After.GetDocumentSource( "nav.xhtml" ).Contains( " newer</title>" ) );
        Assert.False( session.MarkSaved( session.ChangeVersion ) );
    }

    [ Fact( DisplayName = "Failed project serialization leaves the previous file and removes staging files" ) ]
    public async Task FailedProjectSave()
    {
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
        var project = new ReviewProject
        {
            Before = await Html( "<p>Preserved project.</p>" )
        };
        try
        {
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var previous = await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken );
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
                await broken.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            }
            catch ( ArgumentOutOfRangeException )
            {
                failed = true;
            }

            Assert.True( failed && ( await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken ) ).SequenceEqual( previous ) );
            Assert.Empty( Directory.GetFiles( Path.GetDirectoryName( path )!, Path.GetFileName( path ) + ".*.tmp" ) );
        }
        finally
        {
            File.Delete( path );
        }
    }

    // Issue #104 (SAVE-05): an exported revision copy keeps the EPUB mimetype, manifest, spine and encoding
    // requirements, its package resources and the required ZIP layout.
    [ Fact( DisplayName = "Reviewed EPUB copy retains package resources, spine and required ZIP layout" ) ]
    public async Task ReviewedEpub()
    {
        var book = await Sample( "revision.epub" );
        var resources = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", "Č ć Ж — exported" ), ct: TestContext.Current.CancellationToken );
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".epub" );
        try
        {
            await EpubExport.WriteCopyAsync( book, path, [], ct: TestContext.Current.CancellationToken );
            var bytes = await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( BitConverter.ToUInt32( bytes, 0 ) == 0x04034b50
                && BitConverter.ToUInt16( bytes, 8 ) == 0
                && BitConverter.ToUInt16( bytes, 28 ) == 0, "mimetype must be the first stored entry with no extra fields" );
            await using ( var zip = await ZipFile.OpenReadAsync( path, cancellationToken: TestContext.Current.CancellationToken ) )
            {
                Assert.Equal( "mimetype", zip.Entries[ 0 ].FullName );
                using var reader = new StreamReader( await zip.Entries[ 0 ].OpenAsync( cancellationToken: TestContext.Current.CancellationToken ) );
                Assert.Equal( "application/epub+zip", await reader.ReadToEndAsync( TestContext.Current.CancellationToken ) );
            }

            var loaded = await Book.LoadAsync( path, ct: TestContext.Current.CancellationToken );
            Assert.True( loaded.PackagePath == book.PackagePath && loaded.Documents.Select( d => d.Path ).SequenceEqual( book.Documents.Select( d => d.Path ) ) );
            Assert.True( loaded.GetDocumentSource( "book.xhtml" ).Contains( "Č ć Ж — exported" )
                && Book.SourceEncodingName( loaded.Resources[ "book.xhtml" ] ) == "utf-8" );
            foreach ( var ( resource, original ) in resources.Where( r => r.Key != "book.xhtml" && r.Key != "mimetype" ) )
            {
                Assert.True( loaded.Resources[ resource ].SequenceEqual( original ), "Changed unrelated resource: " + resource );
            }

            Assert.True( ( await File.ReadAllBytesAsync( book.SourcePath!, cancellationToken: TestContext.Current.CancellationToken ) ).SequenceEqual( book.OriginalContent ) );
        }
        finally
        {
            File.Delete( path );
        }
    }

    // Issue #104 (SAVE-05): exporting a revision copy never modifies its inputs; export refuses input aliases, and a
    // failed or cancelled write keeps the existing destination. Issue #512 (TD-65): the check inside the cancelled
    // scope reads with CancellationToken.None, since only the export must observe the cancelled token.
    [ Fact( DisplayName = "EPUB export rejects input aliases and failed writes retain the destination" ) ]
    public async Task InvalidEpubExport()
    {
        var directory = Path.Combine( Path.GetTempPath(), "bookproof-export-" + Guid.NewGuid().ToString( "N" ) );
        Directory.CreateDirectory( directory );
        try
        {
            var input = Path.Combine( directory, "input.epub" );
            File.Copy( Path.Combine( SamplesDirectory, "revision.epub" ), input );
            var book = await Book.LoadAsync( input, ct: TestContext.Current.CancellationToken );
            var previous = await File.ReadAllBytesAsync( input, cancellationToken: TestContext.Current.CancellationToken );
            foreach ( var path in new[]
            {
                input,
                Path.Combine( directory, ".", "input.epub" ),
                Path.Combine( directory, "output.pdf" )
            }

            )
            {
                var rejected = false;
                try
                {
                    await EpubExport.WriteCopyAsync( book, path, [], ct: TestContext.Current.CancellationToken );
                }
                catch ( Exception ex ) when ( ex is InvalidOperationException or InvalidDataException )
                {
                    rejected = true;
                }

                Assert.True( rejected );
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
                foreach ( var path in new[] { alias, Path.Combine( linkedDirectory, "input.epub" ), throughLink }

                )
                {
                    var rejected = false;
                    try
                    {
                        await EpubExport.WriteCopyAsync( book, path, [], ct: TestContext.Current.CancellationToken );
                    }
                    catch ( InvalidOperationException )
                    {
                        rejected = true;
                    }

                    Assert.True( rejected );
                }

                Directory.Delete( linkedDirectory );
                File.Delete( alias );
            }

            var destination = Path.Combine( directory, "reviewed.epub" );
            await File.WriteAllTextAsync( destination, "Existing reviewed output", cancellationToken: TestContext.Current.CancellationToken );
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

                Assert.True( rejected && await File.ReadAllTextAsync( destination, CancellationToken.None ) == "Existing reviewed output" );
            }

            var blocked = Path.Combine( directory, "blocked.epub" );
            Directory.CreateDirectory( blocked );
            var failed = false;
            try
            {
                await EpubExport.WriteCopyAsync( book, blocked, [], ct: TestContext.Current.CancellationToken );
            }
            catch ( IOException )
            {
                failed = true;
            }

            Assert.True( failed && Directory.Exists( blocked ) && Directory.GetFiles( directory, "*.tmp" ).Length == 0 );
            Assert.True( ( await File.ReadAllBytesAsync( input, cancellationToken: TestContext.Current.CancellationToken ) ).SequenceEqual( previous ) );
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }

    [ Fact( DisplayName = "Revision input identity survives draft, style, correction and Undo transactions" ) ]
    public async Task RevisionIdentity()
    {
        var path = Path.Combine( SamplesDirectory, "revision.epub" );
        var session = new EditingSession( new ReviewProject
        {
            Before = await Sample( "original.html" )
        } );
        session.SetBook( BookSide.Revision, await Book.LoadAsync( path, ct: TestContext.Current.CancellationToken ) );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Identity edit" ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.SourcePath == path );
        await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ), ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After.SourcePath == path );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After.SourcePath == path );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After.SourcePath == path );
        var comparison = ComparisonEngine.Compare( session.Project.Before!, session.Project.After, new CompareOptions(), ct: TestContext.Current.CancellationToken );
        var change = comparison.Changes.First();
        await session.ReplaceChangeAsync( comparison, change, change.BeforeText, ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After.SourcePath == path );
    }

    // Issue #108 (EPUB-01): the resource tree shows every resource in its group; the catalog uses manifest media types
    // and spine order without decoding binary assets. Issue #512 (TD-65): the EPUB is built through the asynchronous
    // EpubBytes fixture.
    [ Fact( DisplayName = "Resource catalog uses manifest types and spine order without decoding binary assets" ) ]
    public async Task ResourceCatalogIdentity()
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
        var book = await Book.LoadStreamAsync( "catalog.epub", memory, ct: TestContext.Current.CancellationToken );
        Assert.True( book.SourcePath is null && book.OriginalContent.SequenceEqual( memory.ToArray() ), "Stream loading changed the selected EPUB bytes" );
        var catalog = book.GetResourceCatalog();
        Assert.True( catalog.Count == book.Resources.Count && catalog.Select( r => r.Path ).Distinct().Count() == catalog.Count );
        Assert.True( catalog.All( resource => resource == book.GetResource( resource.Path ) ) && book.FindResource( "missing.txt" ) is null );
        Assert.True( catalog.Where( r => r.SpineIndex is not null ).Select( r => r.Path ).SequenceEqual( new[] { "OPS/b.xhtml", "OPS/a.xhtml" } ) );
        Assert.True( catalog.Single( r => r.Path == "OPS/nav.xhtml" ) is { Group: ResourceGroup.Text, IsContent: true, SpineIndex: null } );
        Assert.True( catalog.Single( r => r.Path == "OPS/strange-style" ) is { Group: ResourceGroup.Styles, IsText: true } );
        Assert.True( catalog.Single( r => r.Path == "OPS/strange-image" ) is { Group: ResourceGroup.Images, IsText: false, ByteLength: 3 } );
        Assert.True( catalog.Single( r => r.Path == "OPS/strange-font" ) is { Group: ResourceGroup.Fonts, IsText: false } );
        Assert.Equal( ResourceGroup.Other, catalog.Single( r => r.Path == "OPS/unknown.bin" ).Group );
        Assert.True( WorkspaceState.IsTextResource( book, "OPS/strange-style" ) && !WorkspaceState.IsTextResource( book, "OPS/strange-image" ) );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        Assert.False( session.Open( BookSide.Revision, "OPS/strange-style" ).ReadOnly );
        var before = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
        book.GetResourceCatalog();
        Assert.True( before.All( r => r.Value.SequenceEqual( book.Resources[ r.Key ] ) ) );
        var packagePath = book.PackagePath!;
        var package = Book.Decode( book.Resources[ packagePath ] );
        book.Resources[ packagePath ] = [ .. Encoding.UTF8.GetBytes( package.Replace( "media-type='image/png'", "media-type='text/plain'", StringComparison.Ordinal ) ) ];
        Assert.True( book.GetResource( "OPS/strange-image" ) is { Group: ResourceGroup.Other, MediaType: "text/plain", IsText: true } );
        Assert.Contains( book.GetResource( "OPS/strange-image" ), book.GetResourceCatalog() );
        book.Resources.Remove( "OPS/strange-image" );
        Assert.True( book.FindResource( "OPS/strange-image" ) is null );
    }

    // Introduced by commit 7000b5e6 ("Keep file format and markup syntax vocabulary in Core/Markup"); no issue is
    // recorded for it. It protects the rule in AGENTS.md that one owner in Core/Markup supplies media types, text
    // resources and CSS references.
    [ Fact( DisplayName = "Format vocabulary infers media types text resources XML markers and CSS references from one owner" ) ]
    public async Task VocabularyRoundTrip()
    {
        var book = await Html( "<p>Body</p>" );
        book.Resources[ "art.svg" ] = [ .. "<svg xmlns='http://www.w3.org/2000/svg'/>"u8 ];
        book.Resources[ "toc.ncx" ] = [ .. "<ncx/>"u8 ];
        book.Resources[ "data.xml" ] = [ .. "<data/>"u8 ];
        book.Resources[ "blob.bin" ] = [ 0xff ];
        Assert.True( book.GetResource( "art.svg" ) is { MediaType: "image/svg+xml", Group: ResourceGroup.Images, IsText: true } );
        Assert.True( book.GetResource( "toc.ncx" ) is { MediaType: "application/x-dtbncx+xml", Group: ResourceGroup.Package, IsText: true } );
        Assert.True( book.GetResource( "data.xml" ) is { MediaType: "application/xml", Group: ResourceGroup.Package, IsText: true } );
        Assert.True( book.GetResource( "blob.bin" ) is { MediaType: "application/octet-stream", Group: ResourceGroup.Other, IsText: false } );
        Assert.True( WorkspaceState.IsTextResource( book, "art.svg" )
            && WorkspaceState.IsTextResource( book, "toc.ncx" )
            && !WorkspaceState.IsTextResource( book, "blob.bin" ) );
        book.Documents[ 0 ].Edit( dom => dom.Body!.SetAttribute( MarkupAttributes.Lang, "sr-Latn" ) );
        Assert.True( book.Documents[ 0 ].Serialize().StartsWith( "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n", StringComparison.Ordinal ), "Edited markup lost its UTF-8 XML declaration" );
        Assert.Single( ( await Html( "<p>Legacy</p>", name: "legacy.htm" ) ).Documents );
        var rejected = false;
        try
        {
            await Html( "<p>Plain</p>", name: "notes.txt" );
        }
        catch ( InvalidDataException )
        {
            rejected = true;
        }

        Assert.True( rejected, "A non-HTML standalone extension was accepted" );
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title></head><body><!-- <p id='x'> --><![CDATA[<p id='x'>]]><?note <p id='x'> ?><p id='x'>Text</p></body></html>";
        var target = SourceNavigation.FindId( source, "x", ct: TestContext.Current.CancellationToken );
        Assert.True( target == new SourceSpan( source.LastIndexOf( "<p id='x'>", StringComparison.Ordinal ), "<p id='x'>".Length ), "Comment, CDATA or processing instruction markers hid the element: " + target );
        const string css = "@import \"base.css\";\np { background: url(paper.png) }";
        Assert.Equal( "base.css", SourceNavigation.ReferenceAt( css, css.IndexOf( "base", StringComparison.Ordinal ) + 1, css: true, ct: TestContext.Current.CancellationToken ).Value );
        Assert.Equal( "paper.png", SourceNavigation.ReferenceAt( css, css.IndexOf( "paper", StringComparison.Ordinal ) + 1, css: true, ct: TestContext.Current.CancellationToken ).Value );
    }

    [ Fact( DisplayName = "Resource catalog reports committed edited sizes and preserves standalone assets" ) ]
    public async Task ResourceCatalogChanges()
    {
        var book = await Html( "<p>Short</p>" );
        book.Resources[ "image.png" ] = [ 0xff, 0x80 ];
        book.Resources[ "font.woff2" ] = [ 0x80, 0xff ];
        book.Resources[ "main.css" ] = [ .. "p { color: blue; }"u8 ];
        var projection = TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );
        TextEditor.Replace( projection, 0, 5, "Longer committed text" );
        var catalog = book.GetResourceCatalog();
        Assert.True( catalog.Single( r => r.IsContent ).ByteLength == Encoding.UTF8.GetByteCount( book.Documents[ 0 ].Serialize() ) );
        Assert.True( book.GetResource( book.Documents[ 0 ].Path ) == catalog.Single( resource => resource.IsContent ) );
        Assert.True( catalog.Single( r => r.Path == "image.png" ).Group == ResourceGroup.Images
            && catalog.Single( r => r.Path == "font.woff2" ).Group == ResourceGroup.Fonts
            && catalog.Single( r => r.Path == "main.css" ).Group == ResourceGroup.Styles );
    }
}
