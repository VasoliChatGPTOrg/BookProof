using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.References.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #606 (parent #605, vision #428): versioned reference schemes and stable textual coordinates that reuse the #383 citation
/// anchors. The fixtures are Kant A/B with A-only and B-only passages, Plato Stephanus, Aristotle Bekker, Bible book/chapter/verse
/// and the page labels of a source edition; a user-defined Aquinas scheme shows that these are data, not built-in schemas.
/// </summary>
public sealed partial class ReferenceSuite
{
    // Issue #606: "scheme and ordered structured labels, single/range locators". Protects parsing, formatting, ordering and containment
    // of the five motivating systems, abbreviated range ends as scholars write them, and NFC normalization of Unicode labels.
    [ Fact( DisplayName = "Reference schemes read, write and order Kant A/B, Stephanus, Bekker, Bible and source page labels and ranges" ) ]
    public void StructuredCoordinateLabels()
    {
        foreach ( var ( scheme, text, values ) in new ( ReferenceScheme, string, string[] )[]
        {
            ( KantA, "A51", [ "51" ] ),
            ( KantB, "B75", [ "75" ] ),
            ( MeinerPages, "xii", [ "xii" ] ),
            ( Stephanus, "514a", [ "514", "a" ] ),
            ( Stephanus, "514", [ "514" ] ),
            ( Bekker, "1094a1", [ "1094", "a", "1" ] ),
            ( Bible, "Јн 1:14", [ "Јн", "1", "14" ] ),
            ( Bible, "1 Јн 4:8", [ "1 Јн", "4", "8" ] ),
            ( Bible, "Мт 5", [ "Мт", "5" ] )
        }

        )
        {
            var label = scheme.Parse( text );
            Assert.True( label is not null
                && label == Label( values )
                && scheme.Format( label ) == text, $"{scheme.Name} did not read and write {text}: {label}" );
        }

        foreach ( var ( scheme, text ) in new[]
        {
            ( KantA, "B75" ),
            ( KantA, "A051" ),
            ( KantA, "A" ),
            ( Stephanus, "514f" ),
            ( Stephanus, "514aa" ),
            ( Bekker, "1094c1" ),
            ( Bible, "Јн 1:" ),
            ( Bible, "Лк 1:1" ),
            ( MeinerPages, " 12" ),
            ( MeinerPages, "" )
        }

        )
        {
            Assert.True( scheme.Parse( text ) is null, $"{scheme.Name} accepted {text}" );
        }

        Assert.True( MeinerPages.Parse( "e\u0301" ) == Label( "\u00e9" ), "A decomposed label was not read as its NFC form" );
        foreach ( var ( scheme, text, start, end ) in new ( ReferenceScheme, string, string[], string[] )[]
        {
            ( KantA, "A51–53", [ "51" ], [ "53" ] ),
            ( Stephanus, "514a–c", [ "514", "a" ], [ "514", "c" ] ),
            ( Stephanus, "514a–515b", [ "514", "a" ], [ "515", "b" ] ),
            ( Bekker, "1094a1–b3", [ "1094", "a", "1" ], [ "1094", "b", "3" ] ),
            ( Bekker, "1094a1–5", [ "1094", "a", "1" ], [ "1094", "a", "5" ] ),
            ( Bible, "Јн 1:14–18", [ "Јн", "1", "14" ], [ "Јн", "1", "18" ] ),
            ( Bible, "Јн 1:14–2:3", [ "Јн", "1", "14" ], [ "Јн", "2", "3" ] ),
            ( MeinerPages, "xii–xv", [ "xii" ], [ "xv" ] )
        }

        )
        {
            var locator = scheme.ParseLocator( text );
            Assert.True( locator is not null
                && locator == new ReferenceLocator( scheme.Id, Label( start ), Label( end ) )
                && scheme.Format( locator ) == text,
                $"{scheme.Name} did not read and write the range {text}: {locator}" );
        }

        Assert.True( KantA.ParseLocator( "A51-A53" ) == KantA.ParseLocator( "A51–53" ), "A hyphen and a full end label did not read as the same range" );
        Assert.True( KantA.ParseLocator( "A53–51" ) is null
            && Stephanus.ParseLocator( "514a–514" ) is null
            && KantA.ParseLocator( "A51–A51" ) is null, "A reversed, mixed-depth or empty range was accepted" );
        Assert.True( Stephanus.Compare( Label( "514", "e" ), Label( "515", "a" ) ) < 0
            && Bekker.Compare( Label( "1094", "b", "2" ), Label( "1094", "a", "30" ) ) > 0
            && Bible.Compare( Label( "1 Јн", "1" ), Label( "Јн", "21" ) ) > 0,
            "Labels did not follow their levels' order" );
        Assert.True( MeinerPages.Compare( Label( "xii" ), Label( "1" ) ) is null
            && Stephanus.Compare( Label( "514" ), Label( "514", "a" ) ) < 0, "Free text labels were ordered, or a page did not precede its sections" );
        Assert.True( Label( "514" ).Contains( Label( "514", "c" ) ) && !Label( "514", "a" ).Contains( Label( "514" ) ) && !Label( "51" ).Contains( Label( "514" ) ) );
    }

    // Issue #606: "do not hardcode these as the only schemas". Protects a scheme defined only by data (Aquinas, part/question/article)
    // and the refusal of definitions whose labels could not be read back unambiguously.
    [ Fact( DisplayName = "A user-defined reference scheme needs no application code, and unreadable scheme definitions are refused" ) ]
    public void ReferenceSchemeDefinitions()
    {
        var aquinas = new ReferenceScheme( "aquinas-st",
            1,
            "Summa theologiae",
            "aquinas-st",
            [ new( "part", ReferenceLevelKind.Enumeration, "ST " )
{
    Values = [ "I", "I-II", "II-II", "III" ]
},
                new( "question", ReferenceLevelKind.Number, " q. " ),
                new( "article", ReferenceLevelKind.Number, " a. " ) ] );
        var library = new ReferenceSystemLibrary
        {
            Works = [ new( "aquinas-st", "Summa theologiae" ) ],
            Schemes = [ aquinas ]
        };
        library.Validate();
        Assert.True( aquinas.Parse( "ST I-II q. 90 a. 4" ) == Label( "I-II", "90", "4" ) && aquinas.Format( Label( "II-II", "1" ) ) == "ST II-II q. 1" );
        Assert.True( aquinas.ParseLocator( "ST I-II q. 90 a. 1–4" ) == new ReferenceLocator( aquinas.Id, Label( "I-II", "90", "1" ), Label( "I-II", "90", "4" ) ) );
        ReferenceLevel page = new( "page", ReferenceLevelKind.Number );
        ReferenceScheme[] unreadable = [ aquinas with
        {
            Revision = 0
        },
            aquinas with
        {
            Levels = []
        },
            aquinas with
        {
            Id = "with space"
        },
            aquinas with
        {
            Levels = [ page, page with
            {
                Name = "line"
            }

            ]
        },
            aquinas with
        {
            Levels = [ new( "label", ReferenceLevelKind.Text ), page ]
        },
            aquinas with
        {
            Levels = [ page, page ]
        },
            aquinas with
        {
            Levels = [ new( "column", ReferenceLevelKind.Enumeration )
            {
                Values = [ "a", "a" ]
            }

            ]
        },
            aquinas with
        {
            Levels = [ new( "column", ReferenceLevelKind.Enumeration ) ]
        },
            aquinas with
        {
            Levels = [ page with
            {
                Values = [ "1" ]
            }

            ]
        },
            aquinas with
        {
            Levels = [ page with
            {
                Prefix = "e\u0301"
            }

            ]
        },
            aquinas with
        {
            Levels = [ .. Enumerable.Repeat( 0, ReferenceScheme.MaximumLevels + 1 ).Select( ( _, index ) => new ReferenceLevel( "level" + index, ReferenceLevelKind.Number, "." ) ) ]
        }

        ];
        foreach ( var scheme in unreadable )
        {
            SourceRejected( () => ( library with
            {
                Schemes = [ scheme ]
            } ).Validate() );
        }
    }

    // Issue #606: "multiple coexisting systems", "stable canonical document anchors" and "model unresolved, duplicate and ambiguous
    // coordinates explicitly". Protects A/B coexistence with A-only and B-only passages, explicit ranges, lookup by locator and the
    // reported states, none of which changes the book.
    [ Fact( DisplayName = "Coexisting reference coordinates resolve, and unplaced, duplicate, ambiguous, uncertain and changed ones are reported" ) ]
    public async Task ReferenceCoordinateStates()
    {
        var book = await ReferenceBook();
        var resources = book.Resources.ToDictionary();
        Assert.True( PlatoEndOffset == ( PlatoStart + PlatoMiddle ).Length, "The fixture's end offset does not match its text" );
        var library = ReferenceSystems();
        library.Validate();
        var states = library.Resolve( book );
        Assert.True( states.Count( state => state.Status == ReferenceCoordinateStatus.Resolved ) == 8
            && states.All( state => state is { Duplicate: false, Uncertain: false } ), "The fixture coordinates did not all resolve once" );
        var unplaced = states.Single( state => state.Status == ReferenceCoordinateStatus.Unplaced );
        Assert.True( unplaced.Coordinate.Label == Label( "275" ) && unplaced.Start is null );
        var stephanus = states.Single( state => state.Coordinate.Scheme == Stephanus.Id );
        Assert.True( stephanus is { Start: { Path: GreekChapter, Start: 0 }, End: { Start: PlatoEndOffset, Length: var length } }
            && length == PlatoEnd.Length );
        var k1 = library.Coordinates.Where( coordinate => coordinate.Anchor?.ElementId == "k1" ).Select( coordinate => coordinate.Scheme ).ToArray();
        Assert.True( k1.SequenceEqual( [ KantA.Id, KantB.Id, MeinerPages.Id ] ), "A/B and the source page did not coexist on one passage" );
        Assert.True( library.Find( new( KantA.Id, Label( "341" ) ) ).Single().Anchor!.ElementId == "k2"
            && library.Find( new( KantB.Id, Label( "341" ) ) ).IsEmpty,
            "The A-only passage was found in B" );
        Assert.True( library.Find( new( KantB.Id, Label( "274" ) ) ).Single().Anchor!.ElementId == "k3"
            && library.Find( new( KantA.Id, Label( "274" ) ) ).IsEmpty,
            "The B-only passage was found in A" );
        Assert.True( library.Find( KantA.ParseLocator( "A1–400" )! ).Length == 2
            && library.Find( new( Stephanus.Id, Label( "514" ) ) ).Single().Label == Label( "514", "a" ),
            "A range or a page did not find the coordinates it contains" );
        Assert.True( library.Find( Bible.ParseLocator( "Јн 1:14" )! ).Single().Anchor!.ElementId == "v14" && library.Find( new( "unknown", Label( "1" ) ) ).IsEmpty );
        var a19 = library.Coordinates[ 0 ];
        var uncertain = new ReferenceCoordinate( Guid.NewGuid(), KantA.Id, Label( "51" ), new( KantChapter, "k2", KantFirstOnly ) )
        {
            Alternatives = [ Label( "57" ) ]
        };
        var reported = library with
        {
            Coordinates = [ .. library.Coordinates,
                a19 with
            {
                Id = Guid.NewGuid(),
                Anchor = a19.Anchor!with
                {
                    ElementId = "k3",
                    Text = KantSecondOnly
                }
            },
                uncertain,
                a19 with
            {
                Id = Guid.NewGuid(),
                Label = Label( "20" ),
                Anchor = a19.Anchor!with
                {
                    ElementId = "removed"
                }
            },
                a19 with
            {
                Id = Guid.NewGuid(),
                Label = Label( "21" ),
                Anchor = a19.Anchor!with
                {
                    Text = "edited away"
                }
            }

            ]
        };
        reported.Validate();
        var after = reported.Resolve( book );
        Assert.True( after.Count( state => state.Duplicate ) == 2
            && after.Where( state => state.Duplicate ).All( state => state.Coordinate.Label == Label( "19" ) ),
            "A repeated A19 was not reported on both coordinates" );
        Assert.True( after.Single( state => state.Coordinate.Id == uncertain.Id ) is { Uncertain: true, Status: ReferenceCoordinateStatus.Resolved }
            && reported.Find( new( KantA.Id, Label( "57" ) ) ).Single().Id == uncertain.Id,
            "An uncertain reading was not found under its alternative" );
        Assert.True( after.Single( state => state.Coordinate.Label == Label( "20" ) ).Status == ReferenceCoordinateStatus.Missing
            && after.Single( state => state.Coordinate.Label == Label( "21" ) ).Status == ReferenceCoordinateStatus.TextChanged );
        var repeated = await ChapterBook( ( KantChapter, $"<p id='k1'>{KantBoth} {KantBoth}</p>" ), ( "copy.xhtml", $"<p id='k1'>{KantBoth}</p>" ) );
        var shifted = library with
        {
            Coordinates = [ a19 with
            {
                Anchor = a19.Anchor!with
                {
                    Start = 3
                }
            }

            ]
        };
        Assert.True( shifted.Resolve( repeated ).Single().Status == ReferenceCoordinateStatus.Ambiguous, "A repeated passage was resolved to one of its copies" );
        Assert.True( resources.All( entry => entry.Value.SequenceEqual( book.Resources[ entry.Key ] ) ), "Resolving coordinates changed the book" );
    }

    // Issue #606: "work vs edition/source identity" and "model unresolved, duplicate and ambiguous coordinates explicitly": a library is
    // refused as a whole rather than repaired when an identity dangles or repeats or a label does not fit its scheme.
    [ Fact( DisplayName = "Reference systems refuse dangling, duplicate, unreadable and non-NFC entries" ) ]
    public void ReferenceSystemValidation()
    {
        var library = ReferenceSystems();
        var coordinate = library.Coordinates[ 0 ];
        ReferenceSystemLibrary[] invalid = [ library with
        {
            SchemaVersion = ReferenceSystemLibrary.CurrentVersion + 1
        },
            library with
        {
            Works = [ .. library.Works, library.Works[ 0 ] ]
        },
            library with
        {
            Sources = [ library.Sources[ 0 ] with
            {
                Work = "unknown"
            }, .. library.Sources.Skip( 1 ) ]
        },
            library with
        {
            Schemes = [ .. library.Schemes, KantA ]
        },
            library with
        {
            Schemes = [ .. library.Schemes, Stephanus with
            {
                Id = "stephanus-in-kant",
                Source = "kant-kdrv-1781"
            }

            ]
        },
            library with
        {
            Coordinates = [ coordinate, coordinate ]
        },
            library with
        {
            Coordinates = [ coordinate with
            {
                Id = Guid.Empty
            }

            ]
        },
            library with
        {
            Coordinates = [ coordinate with
            {
                Scheme = "unknown"
            }

            ]
        },
            library with
        {
            Coordinates = [ coordinate with
            {
                Label = Label( "19", "a" )
            }

            ]
        },
            library with
        {
            Coordinates = [ coordinate with
            {
                Label = Label( "019" )
            }

            ]
        },
            library with
        {
            Coordinates = [ coordinate with
            {
                Alternatives = [ Label( "19" ) ]
            }

            ]
        },
            library with
        {
            Coordinates = [ coordinate with
            {
                Anchor = null,
                End = coordinate.Anchor
            }

            ]
        },
            library with
        {
            Coordinates = [ coordinate with
            {
                Anchor = coordinate.Anchor!with
                {
                    Text = " "
                }
            }

            ]
        },
            library with
        {
            Works = [ library.Works[ 0 ] with
            {
                Title = "A\u0308sthetik"
            }, .. library.Works.Skip( 1 ) ]
        },
            library with
        {
            Coordinates = [ coordinate with
            {
                Scheme = MeinerPages.Id,
                Label = Label( "e\u0301" )
            }

            ]
        }

        ];
        foreach ( var candidate in invalid )
        {
            SourceRejected( candidate.Validate );
        }
    }

    // Issue #606: "versioned persistence, migration, save/reopen, deterministic roundtrip and Unicode" and the #383 boundary that the
    // project, not the exported EPUB, carries project metadata. Protects identical bytes on every save, the absent entry of a project
    // without reference systems (older projects open unchanged), and the untouched original, revision and PDF bytes.
    [ Fact( DisplayName = "Reference systems survive save and reopen byte for byte with Unicode, and stay out of older projects and the EPUB" ) ]
    public async Task ReferenceSystemPersistence()
    {
        var session = new EditingSession( new()
        {
            Before = await Html( "<p>Original</p>" ),
            After = await ReferenceBook(),
            PdfContent = [ 3, 1, 4 ]
        } );
        var project = session.Project;
        var ( original, revision ) = ( project.Before!, project.After! );
        var library = ReferenceSystems();
        var directory = Path.Combine( Path.GetTempPath(), "bookproof-references-" + Guid.NewGuid().ToString( "N" ) );
        Directory.CreateDirectory( directory );
        try
        {
            var empty = Path.Combine( directory, "empty" + ReviewProject.FileExtension );
            await project.SaveAsync( empty, cancellationToken: TestContext.Current.CancellationToken );
            await using ( var archive = await ZipFile.OpenReadAsync( empty, cancellationToken: TestContext.Current.CancellationToken ) )
            {
                Assert.True( archive.GetEntry( "references.json" ) is null, "A project without reference systems wrote an entry" );
            }

            Assert.True( ( await ReviewProject.LoadAsync( empty, cancellationToken: TestContext.Current.CancellationToken ) ).References.IsEmpty );
            session.ChangeReferences( project.References, library );
            var ( first, saved ) = await SavedAndReopened( project, directory, "first", library );
            Assert.True( saved.References.Works[ 1 ].Title == "Πολιτεία"
                && saved.References.Schemes.Single( scheme => scheme.Id == Bible.Id ).Levels[ 0 ].Values[ 2 ] == "1 Јн" );
            Assert.True( saved.References.Resolve( saved.After! ).Select( state => state.Status ).SequenceEqual( library.Resolve( revision ).Select( state => state.Status ) ) );
            var second = Path.Combine( directory, "second" + ReviewProject.FileExtension );
            await saved.SaveAsync( second, cancellationToken: TestContext.Current.CancellationToken );
            var bytes = await EntryBytes( first );
            var again = await EntryBytes( second );
            Assert.True( bytes.AsSpan().SequenceEqual( again ), "Saving the reopened reference systems wrote different bytes" );
            // #607 raised the format to version 2; the entry still states the version it was written in.
            Assert.True( Encoding.UTF8.GetString( bytes ).Contains( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", StringComparison.Ordinal ), "The entry does not state its format version" );
            Assert.True( saved.Before!.OriginalContent.SequenceEqual( original.OriginalContent ) && saved.PdfContent.SequenceEqual( project.PdfContent ) );
            Assert.True( revision.Resources.All( entry => entry.Value.SequenceEqual( saved.After!.Resources[ entry.Key ] ) ), "Recording coordinates changed the revision" );
            var exported = await saved.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken );
            var text = Encoding.UTF8.GetString( exported ) + string.Concat( ( await Book.LoadBytesAsync( "plain.epub", exported, ct: TestContext.Current.CancellationToken ) ).Resources.Values.Select( Book.Decode ) );
            string[] projectOnly = [ KantA.Id, "kant-kdrv-meiner", "MEINER98", .. library.Coordinates.Select( coordinate => coordinate.Id.ToString() ) ];
            Assert.True( projectOnly.All( value => !text.Contains( value, StringComparison.Ordinal ) ), "The exported EPUB carries project-only reference data" );
        }
        finally
        {
            Directory.Delete( directory, true );
        }

        return;
        static async Task<byte[]> EntryBytes( string path )
        {
            await using var archive = await ZipFile.OpenReadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var token = TestContext.Current.CancellationToken;
            await using var stream = await archive.GetEntry( "references.json" )!.OpenAsync( cancellationToken: token );
            using var memory = new MemoryStream();
            await stream.CopyToAsync( memory, token );
            return memory.ToArray();
        }
    }

    // Issue #606: "versioned persistence, migration". Protects that a newer format, a malformed or unknown member and an invalid library
    // stop loading with a localized message instead of being dropped or silently repaired.
    [ Fact( DisplayName = "Unsupported, malformed and invalid reference system entries fail loading with a localized error" ) ]
    public async Task ReferenceSystemLoadErrors()
    {
        var project = new ReviewProject
        {
            After = await ReferenceBook()
        };
        new EditingSession( project ).ChangeReferences( project.References, ReferenceSystems() );
        var path = Path.Combine( Path.GetTempPath(), "bookproof-damaged-references-" + Guid.NewGuid().ToString( "N" ) + ReviewProject.FileExtension );
        await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
        try
        {
            var saved = await ReadReferenceEntry( path );
            ( string Json, string Expected )[] damaged = [ ( saved.Replace( Version( ReferenceSystemLibrary.CurrentVersion ), Version( ReferenceSystemLibrary.CurrentVersion + 1 ), StringComparison.Ordinal ), ErrorText.Format( ReferencesErrors.UnsupportedReferenceSystemsVersion, ReferenceSystemLibrary.CurrentVersion + 1, ReferenceSystemLibrary.CurrentVersion ) ),
                ( saved.Replace( "\"works\":", "\"future\": 1, \"works\":", StringComparison.Ordinal ), ErrorText.Format( ReferencesErrors.MalformedReferenceSystems, "$" ) ),
                ( saved.Replace( "\"works\":", "\"schemaVersion\": 1, \"works\":", StringComparison.Ordinal ), ErrorText.Format( ReferencesErrors.MalformedReferenceSystems, "$" ) ),
                ( saved.Replace( "\"revision\": 1", "\"revision\": 0", StringComparison.Ordinal ), ReferencesErrors.InvalidReferenceSystems ),
                ( "[]", ReferencesErrors.InvalidReferenceSystems ) ];
            await RefusedReferenceEntries( path, saved, damaged );
        }
        finally
        {
            File.Delete( path );
        }

        return;
        // #607 raised the format to version 2; a version newer than the current one is still refused.
        static string Version( int version ) => $"\"schemaVersion\": {version}";
    }

    // Issue #606: "Undo" with the #383 transaction contract: a metadata edit is one history step that keeps pending drafts, an identical
    // edit records nothing, and a stale snapshot, a drafted document or an anchor that does not match committed XHTML is refused.
    [ Fact( DisplayName = "A reference system edit is one Undo step that keeps drafts; stale, drafted and mismatched anchors are refused" ) ]
    public async Task ReferenceSystemEditing()
    {
        var ( session, bible, draft ) = await DraftedReferenceSession( default );
        var library = ReferenceSystems();
        var definitions = library with
        {
            Coordinates = []
        };
        var empty = session.Project.References;
        session.ChangeReferences( empty, definitions );
        Assert.True( session is { Dirty: true, HistoryCount: 1 }
            && bible is { Draft: var kept, Modified: true }
            && kept == draft, "Defining schemes lost the draft" );
        Refused( () => session.ChangeReferences( empty, library ), ReferencesErrors.ReferenceSystemsChanged );
        Refused( () => session.ChangeReferences( session.Project.References, library ), ReferencesErrors.ReferenceAnchorDraftPending );
        var kant = library with
        {
            Coordinates = [ .. library.Coordinates.Where( coordinate => coordinate.Anchor?.Path != BibleChapter ) ]
        };
        var moved = kant.Coordinates[ 0 ];
        Refused( () => session.ChangeReferences( session.Project.References, kant with
        {
            Coordinates = [ moved with
        {
            Anchor = moved.Anchor! with
        {
            Start = 1
        }
        } ]
        } ),
            ReferencesErrors.ReferenceAnchorChanged );
        Assert.True( session.HistoryCount == 1 && session.Project.References == definitions );
        session.ChangeReferences( session.Project.References, kant );
        var version = session.ChangeVersion;
        session.ChangeReferences( session.Project.References, kant with
        {
            Coordinates = [ .. kant.Coordinates ]
        } );
        Assert.True( session.HistoryCount == 2 && session.ChangeVersion == version, "An identical edit created a transaction" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.References == definitions && bible.Draft == draft );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.References.IsEmpty && bible.Draft == draft, "Undo did not restore the empty reference systems" );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.References == kant && bible.Draft == draft, "Redo did not restore the coordinates" );
    }
    // Issue #606: "split/merge/rename/Undo" through the shared #383 relocation. Protects that start and end anchors follow a split and a
    // rename, that content merged into another document by hand still resolves, that Undo restores each step, and that replacing the
    // revision keeps the schemes and labels but no longer claims their places.
}
