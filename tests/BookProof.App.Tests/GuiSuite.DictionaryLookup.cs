using System.Buffers.Binary;
using System.Text;
using Vipl.BookProof.Lexicon;
using Vipl.BookProof.Lexicon.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #646 (module-owned availability): a real PDF focus change updates the feature's placed controls and search.
    private void DictionaryCommandAvailabilityChecks() => Test( "Dictionary command placements follow the active source capability",
        () =>
        {
            var studio = PdfFocusedDemo();
            const string id = DictionaryLookupCommand.CommandId;
            var title = DictionaryUiText.DictionaryLookupCommandTitle;
            Check( studio.State.PdfFocused && CommandMenuItems( studio, id ).All( item => !item.IsEnabled )
                && studio.SearchCommandsFor( title ).Single( match => match.Id == id ).DisabledReason == UiText.SelectXhtmlForFormatting,
                "The dictionary menu and command search disagreed with the PDF context" );
            Execute( studio, id );
            Check( studio.GlobalStatus.Text == UiText.SelectXhtmlForFormatting, "Command execution reported a different refusal" );

            var originalPath = studio.Session.Project.Before!.Documents[ 0 ].Path;
            studio.ActivateBookSource( BookSide.Original, originalPath );
            Execute( studio, "view-code" );
            Check( !studio.State.PdfFocused && CommandMenuItems( studio, id ).Any( item => item.IsEnabled )
                && studio.SearchCommandsFor( title ).Single( match => match.Id == id ).DisabledReason is null,
                "The read-only XHTML context did not re-enable the dictionary command" );
            studio.CloseTestSession();
        } );

    // #653 and #440: restarting from legacy preferences must not import a single dictionary twice through path aliases.
    private void DictionarySourceChecks() => Test( "Dictionary preferences load one copy of an aliased dictionary after restart",
        () =>
        {
            var folder = Directory.CreateDirectory( Path.Combine( TempDirectory, "dictionary-restart" ) ).FullName;
            var appearance = new StudioAppearance( Path.Combine( folder, "appearance.json" ) );
            var path = WriteLexicon( folder, "bilingual", ( "bank", "land beside a river" ) );
            var alias = Path.Combine( folder, ".", Path.GetFileName( path ) );
            var settings = new DictionaryPreferenceFile( appearance );
            Check( settings.SettingsPath == Path.Combine( folder, "lexical-dictionaries.json" ) &&
                settings.TryWrite( [ new( path, "en" ), new( alias, "sr" ) ] ), "Could not save the existing dictionary preferences" );

            var library = new LexicalDictionaryLibrary( new DictionaryPreferenceFile( appearance ), LanguageTag.Normalize );
            var loading = library.LoadAsync( CancellationToken.None );
            Pump( loading );
            Check( loading.Result is { Available: [ { Info.Language: "en" } ], Unavailable.IsEmpty: true },
                "The first saved language was lost or the dictionary was loaded more than once" );
            Check( library.Remove( alias ) && new DictionaryPreferenceFile( appearance ).Current.Count == 0 && File.Exists( path ),
                "Removing by alias must forget the source without deleting the dictionary" );
        } );

    private void StaleDictionaryLookupChecks()
    {
        // #440 and #653. Distinct workspace stores cache the same preference file. Repeat
        // the 435f5b07 protection with a real second writer and the shared settings lock.
        Test( "Dictionary preferences retain another window's additions and replacement language",
            () =>
            {
                var appearance = new StudioAppearance( Path.Combine( TempDirectory, "shared-lexicon", "appearance.json" ) );
                var first = new DictionaryPreferenceFile( appearance );
                var second = new DictionaryPreferenceFile( appearance );
                LexicalDictionarySource selected = new( Path.Combine( TempDirectory, "first.ifo" ), "en" );
                LexicalDictionarySource extra = new( Path.Combine( TempDirectory, "second.ifo" ), "sr" );
                Check( first.TryWrite( [ selected ] ) );
                var library = new LexicalDictionaryLibrary( first, LanguageTag.Normalize );
                Check( second.TryWrite( [ selected, extra ] ) );
                Check( library.Remove( selected.Path ) );
                Check( new DictionaryPreferenceFile( appearance ).Current.SequenceEqual( [ extra ] ) );

                using ( PreferenceFile.LockForUpdate( first.SettingsPath ) )
                {
                    Check( !library.Remove( extra.Path ) );
                    Check( library.Sources.SequenceEqual( [ extra ] ) );
                }
                Check( new DictionaryPreferenceFile( appearance ).Current.SequenceEqual( [ extra ] ) );

                var replacement = extra with
                {
                    Language = "de"
                };
                Check( second.TryWrite( [ replacement ] ) );
                var saved = File.ReadAllBytes( first.SettingsPath );
                Check( !library.Remove( extra.Path ) );
                Check( library.Sources.SequenceEqual( [ replacement ] ) );
                Check( saved.AsSpan().SequenceEqual( File.ReadAllBytes( first.SettingsPath ) ) );

                const string damaged = "[{";
                File.WriteAllText( first.SettingsPath, damaged );
                Check( !first.TryWrite( [ selected ] ) );
                Check( first.Current.SequenceEqual( [ replacement ] ) && File.ReadAllText( first.SettingsPath ) == damaged );
            } );

        // Issues #440 and #653: an explicit online lookup still belongs to the document and command that showed the dialog.
        Test( "Replacing the revision discards a dictionary dialog's pending online choice",
            () =>
            {
                var ( studio, lookup, answer ) = OpenPendingDictionaryLookup();
                var replacement = NavigationBook();
                Pump( studio.LoadBookAsync( BookSide.Revision, replacement ) );
                answer.SetResult( new( DictionaryLookupAction.OpenOnline, "bank", "en" ) );
                Pump( lookup );
                Check( studio.Links.Opened.Count == 0 && ReferenceEquals( studio.Session.Project.After, replacement ),
                    "The superseded dictionary lookup opened a page for the previous revision" );
                studio.CloseTestSession();
            } );

        // Issue #646: an installed content handler also loses its source when the draft changes in the same editor.
        Test( "Changing the active draft discards a dictionary dialog's pending online choice",
            () =>
            {
                var ( studio, lookup, answer ) = OpenPendingDictionaryLookup();
                var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
                var draft = buffer.Draft.Replace( "bank", "shore", StringComparison.Ordinal );
                studio.Session.UpdateDraft( buffer, draft );
                answer.SetResult( new( DictionaryLookupAction.OpenOnline, "bank", "en" ) );
                Pump( lookup );
                Check( studio.Links.Opened.Count == 0 && buffer.Draft == draft && buffer.Modified,
                    "The superseded dictionary lookup opened a page or changed the newer draft" );
                studio.CloseTestSession();
            } );
    }

    private ( StudioWindow Studio, Task Lookup, TaskCompletionSource<DictionaryLookupChoice?> Answer ) OpenPendingDictionaryLookup()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><body><p>river bank</p></body></html>" );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "bank", 2 );
        TaskCompletionSource<DictionaryLookupChoice?> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        DictionaryLookupRequest? shown = null;
        studio.DialogAnswers.DictionaryLookup = request =>
        {
            shown = request;
            return answer.Task;
        };
        var lookup = studio.ExecuteAsync( "dictionary-lookup" );
        WaitForUi( () => shown is not null );
        Check( shown is { Word: "bank", Language: "en" }, "The dialog did not offer the original revision's word" );
        return ( studio, lookup, answer );
    }

    /// <summary>Writes a plain-text StarDict dictionary with the headwords in the given order; returns its information file.</summary>
    private static string WriteLexicon( string folder, string name, params ( string Headword, string Article )[] entries )
    {
        var stem = Path.Combine( folder, name );
        List<byte> index = [], articles = [];
        var number = new byte[ sizeof( uint ) ];

        foreach ( var ( headword, article ) in entries )
        {
            var text = Encoding.UTF8.GetBytes( article );
            index.AddRange( [ .. Encoding.UTF8.GetBytes( headword ), 0 ] );
            Number( articles.Count );
            Number( text.Length );
            articles.AddRange( text );
        }

        File.WriteAllBytes( stem + ".idx", [ .. index ] );
        File.WriteAllBytes( stem + ".dict", [ .. articles ] );
        File.WriteAllText( stem + StarDictDictionary.InfoExtension,
            $"StarDict's dict ifo file\nversion=2.4.2\nbookname={name}\nwordcount={entries.Length}\nidxfilesize={index.Count}\nauthor=Test Lexicographer\nsametypesequence=m\n" );
        return stem + StarDictDictionary.InfoExtension;

        void Number( int value )
        {
            BinaryPrimitives.WriteUInt32BigEndian( number, ( uint ) value );
            index.AddRange( number );
        }
    }

    // Issue #440 ("Provider-neutral offline lexical dictionaries distinct from spelling lists; ... Unicode words,
    // language/script, ... definitions/POS/translation and attribution, missing/error states"; "Look up selected/caret
    // word locally without network; ... show nearest matches, source and language"; "Test real dictionary files,
    // missing/ambiguous word, RTL/Serbian scripts ..., no document mutation"): the look-up command takes the word and
    // language at the caret, reads only the dictionaries the user imported, shows every article with its dictionary,
    // states a missing word, a missing dictionary and an unreadable dictionary, and changes neither book nor draft.
    // ("Optional explicit online lookup with no automatic text transmission"; "Test ... privacy"): the word's online
    // page is opened only by the explicit request.
    private void DictionaryLookupChecks() => Test( "Looking a word up reads the imported dictionaries of the caret's language, shows articles with attribution and states missing words and dictionaries without changing the book",
        () =>
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Words</title></head><body><p>The river bank was high. <span lang='sr'>Нова реч</span> stays.</p></body></html>";
        var studio = OpenRevisionSource( source );
        var library = studio.ContentCommands.OfType<DictionaryLookupCommand>().Single().Library;
        var preferenceFile = new DictionaryPreferenceFile( studio.Appearance );
        var ( buffer, draft, baseline ) = DraftParagraph( studio, "Drafted before the look-up." );
        var version = studio.Session.ChangeVersion;
        var folder = Directory.CreateDirectory( Path.Combine( TempDirectory, "lexicon" ) ).FullName;
        var english = WriteLexicon( folder, "english", ( "Bank", "a proper name" ), ( "bank", "an institution that keeps money" ), ( "bank", "the land beside a river" ) );
        var serbian = WriteLexicon( folder, "srpski", ( "reč", "jedinica jezika" ) );
        var damaged = Path.Combine( folder, "damaged" + StarDictDictionary.InfoExtension );
        File.WriteAllText( damaged, "not a dictionary" );
        Check( studio.SearchCommandsFor( DictionaryUiText.DictionaryLookupCommandTitle ).Any( match => match is { Id: "dictionary-lookup", DisabledReason: null } ), "The look-up is not a searchable, available command" );
        // #653: the module's Proofing menu entry uses the same localized definition as search and Reading.
        Check( Equals( CommandMenuItems( studio, "dictionary-lookup" ).Single().Header, DictionaryUiText.DictionaryLookupCommandTitle ),
            "The Proofing dictionaries menu lost its lookup command title" );

        List<DictionaryLookupRequest> offered = [];
        Queue<Func<DictionaryLookupRequest, DictionaryLookupChoice?>> answers = [];
        studio.DialogAnswers.DictionaryLookup = request =>
        {
            offered.Add( request );
            return Task.FromResult( answers.TryDequeue( out var answer ) ? answer( request ) : null );
        };
        string? picked = null;
        studio.Files.Pick = ( _, patterns ) => Task.FromResult( patterns.Contains( "*.ifo" ) ? picked : null );

        // Without a dictionary the word and language of the caret are offered; adding one reopens the look-up on the same word.
        var first = LookUp( "bank", english, Add );
        Check( first is [ { Word: "bank", Language: "en", Dictionaries: { Available.IsEmpty: true, Unavailable.IsEmpty: true } }, { Word: "bank", Language: "en", Dictionaries.Available: [ { Info: { Name: "english", Language: "en", WordCount: 3 } } ] } ]
            && studio.GlobalStatus.Text == UiText.Format( DictionaryUiText.DictionaryLookupAdded, "english", 3 ) && library.Sources is [ { Language: "en" } ] && File.Exists( preferenceFile.SettingsPath ),
            "Adding a dictionary did not remember it and reopen the look-up: " + studio.GlobalStatus.Text );

        // A file that is not a dictionary is refused with its reason and is not remembered.
        var refused = LookUp( "bank", damaged, Add );
        Check( refused is [ _, { Dictionaries.Available.Length: 1 } ] && library.Sources.Length == 1 && studio.GlobalStatus.Text!.StartsWith( UiText.Format( DictionaryUiText.DictionaryLookupRefused, "" ), StringComparison.Ordinal )
            && studio.GlobalStatus.Text.Length > UiText.Format( DictionaryUiText.DictionaryLookupRefused, "" ).Length,
            "A damaged dictionary was not refused with a reason: " + studio.GlobalStatus.Text );

        // A Serbian word in Cyrillic takes the language of its element and is found in a dictionary written in Latin.
        var cyrillic = LookUp( "реч", serbian, Add );
        Check( cyrillic is [ { Word: "реч", Language: "sr" }, { Dictionaries.Available.Length: 2 } ] && library.Sources.Any( remembered => remembered.Path == serbian && remembered.Language == "sr" ),
            "The Serbian word did not carry its language to the look-up and its dictionary" );
        var transliterated = LexicalLookup.Find( cyrillic[ 1 ].Dictionaries.Available, cyrillic[ 1 ].Word, cyrillic[ 1 ].Language, SerbianScript.OtherScript );
        Check( transliterated is { Status: LexicalLookupStatus.Found, Matches: [ { Kind: LexicalMatchKind.Transliterated, Entry.Headword: "reč", Dictionary.Name: "srpski" } ] },
            "The Cyrillic word was not found in the Latin dictionary of its language" );
        // Issues #440 and #653 (nearest language): a range spanning two languages takes the language of its first selected word.
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "реч", 0 );
        var selectedWord = code.Text.IndexOf( "реч", StringComparison.Ordinal );
        code.Select( selectedWord, code.Text.IndexOf( "stays", StringComparison.Ordinal ) + "stays".Length - selectedWord );
        offered.Clear();
        Execute( studio, "dictionary-lookup" );
        Check( offered is [ { Word: "реч", Language: "sr" } ], "A selection spanning languages used the language of its enclosing paragraph" );
        // #440 / #653: the module uses the application's existing script rules,
        // including Latin digraphs and uppercase queries.
        Check( SerbianScript.OtherScript( "љубав" ) == "ljubav" && SerbianScript.OtherScript( "knjiga" ) == "књига"
            && SerbianScript.OtherScript( "БЕОГРАД" ) == "BEOGRAD", "The application's dictionary script conversion changed" );

        // The native dialog lists every article with its dictionary and words the missing states.
        var dialog = new DictionaryLookupDialog( first[ 1 ] with
        {
            Dictionaries = cyrillic[ 1 ].Dictionaries
        } );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var word = Find<TextBox>( dialog, "DictionaryLookupWord" );
        var language = Find<TextBox>( dialog, "DictionaryLookupLanguage" );
        var results = Find<ListBox>( dialog, "DictionaryLookupResults" );
        var status = Find<TextBlock>( dialog, "DictionaryLookupStatus" );
        var remove = Find<Button>( dialog, "DictionaryLookupRemove" );

        Check( Rows().Length == 3 && Rows()[ 0 ] == UiText.Format( DictionaryUiText.DictionaryLookupMatchRow, "bank", "english", DictionaryUiText.DictionaryLookupMatchExact, "an institution that keeps money" )
                                  && Rows()[ 2 ] == UiText.Format( DictionaryUiText.DictionaryLookupMatchRow, "Bank", "english", DictionaryUiText.DictionaryLookupMatchCase, "a proper name" )
                                  && status.Text == UiText.Format( DictionaryUiText.DictionaryLookupFound, 3, "bank" ) && !remove.IsEnabled,
            "The dialog does not list the homographs with their dictionary, exact spelling first: " + status.Text );
        Check( Find<ListBox>( dialog, "DictionaryLookupDictionaries" ).Items.Select( item => item!.ToString()! ).SequenceEqual( cyrillic[ 1 ].Dictionaries.Available.Select( dictionary => DictionaryLookupText.Row( dictionary.Info ) ) )
            && DictionaryLookupText.Row( cyrillic[ 1 ].Dictionaries.Available[ 0 ].Info ).Contains( "Test Lexicographer", StringComparison.Ordinal ),
            "The imported dictionaries are not listed with their attribution" );
        SaveCapture( dialog, "dictionary-lookup-dialog.png" );
        Ask( "meander", "en" );
        Check( Rows().Length == 0 && status.Text == UiText.Format( DictionaryUiText.DictionaryLookupNotFound, "meander" ), "A word the dictionary lacks is not stated: " + status.Text );
        Ask( "bank", "fr" );
        Check( Rows().Length == 0 && status.Text == UiText.Format( DictionaryUiText.DictionaryLookupNoDictionary, "fr" ), "A language without a dictionary is not stated: " + status.Text );
        Ask( " ", null );
        Check( status.Text == DictionaryUiText.DictionaryLookupNoWord, "An empty word is not stated: " + status.Text );
        Ask( "реч", "sr-Cyrl" );
        Check( Rows() is [ var row ] && row == UiText.Format( DictionaryUiText.DictionaryLookupMatchRow, "reč", "srpski", DictionaryUiText.DictionaryLookupMatchScript, "jedinica jezika" ), "The dialog does not show the article found in the other script" );
        // #440 and #653: a dictionary that loses its article file after opening the native dialog has a localized failure.
        var articles = Path.ChangeExtension( english, ".dict" );
        var moved = articles + ".moved";
        File.Move( articles, moved );
        try
        {
            Ask( "bank", "en" );
            Check( Rows().Length == 0 && status.Text?.StartsWith( DictionaryUiText.DictionaryLookupIncomplete, StringComparison.Ordinal ) == true &&
                   status.Text.Contains( english, StringComparison.Ordinal ), "The missing article file was not reported in the dialog" );
        }
        finally
        {
            File.Move( moved, articles );
        }
        Find<ListBox>( dialog, "DictionaryLookupDictionaries" ).SelectedIndex = 0;
        Check( remove.IsEnabled, "A chosen dictionary cannot be removed" );

        // #440 "Optional explicit online lookup with no automatic text transmission": the online page is offered only for
        // a word, and looking words up above opened nothing.
        var online = Find<Button>( dialog, "DictionaryLookupOnline" );
        Check( online.IsEnabled && Equals( ToolTip.GetTip( online ), DictionaryUiText.DictionaryLookupOnlineHelp ), "The online page is not offered for a word with its privacy note" );
        word.Text = " ";
        Check( !online.IsEnabled, "The online page is offered without a word" );
        Check( studio.Links.Opened.Count == 0, "Looking words up opened an address: " + string.Join( ", ", studio.Links.Opened ) );

        // Issues #440 and #653: a null record in stored preferences must not block lookup in the remaining dictionaries.
        var savedSources = File.ReadAllText( preferenceFile.SettingsPath );
        var damagedSources = savedSources.Insert( savedSources.IndexOf( '[' ) + 1, "null," );
        File.WriteAllText( preferenceFile.SettingsPath, damagedSources );
        var restarted = Restarted();
        Check( restarted is { Available.Length: 2, Unavailable.IsEmpty: true }, "The remembered dictionaries are not read again from their files" );
        Check( File.ReadAllText( preferenceFile.SettingsPath ) == damagedSources, "Loading the valid dictionaries rewrote the preferences" );
        File.WriteAllText( preferenceFile.SettingsPath, savedSources );
        File.Delete( serbian );
        var missing = Restarted();
        Check( missing is { Available: [ { Info.Name: "english" } ], Unavailable: [ { Source.Path: var lost, Reason.Length: > 0 } ] } && lost == serbian,
            "A dictionary whose file is gone is not listed with a reason" );
        var removed = LookUp( "bank", null, request => new( DictionaryLookupAction.RemoveDictionary, request.Word, request.Language, english ) );
        Check( removed is [ _, { Dictionaries.Available: [ { Info.Name: "srpski" } ] } ] && library.Sources is [ { Path: var kept } ] && kept == serbian && File.Exists( english )
            && studio.GlobalStatus.Text == UiText.Format( DictionaryUiText.DictionaryLookupRemoved, english ),
            "Removing a dictionary did not forget exactly that one and keep its files: " + studio.GlobalStatus.Text );

        var sent = LookUp( "реч", null, Online );
        Check( sent is [ { Word: "реч" }, { Word: "реч", Language: "sr" } ] && studio.Links.Opened is [ { AbsoluteUri: "https://sr.wiktionary.org/wiki/%D1%80%D0%B5%D1%87" } ]
            && studio.GlobalStatus.Text == UiText.Format( DictionaryUiText.DictionaryLookupOnlineOpened, "sr.wiktionary.org" ),
            "The explicit online look-up did not open the word's page once: " + studio.GlobalStatus.Text );
        studio.Links.Opens = false;
        LookUp( "bank", null, Online );
        Check( studio.Links.Opened.Count == 2 && studio.GlobalStatus.Text == UiText.Format( DictionaryUiText.DictionaryLookupOnlineFailed, "en.wiktionary.org" ), "A browser that cannot be opened is not stated: " + studio.GlobalStatus.Text );

        Check( studio.Session.ChangeVersion == version, "The look-up changed the session" );
        CloseKeepingDraft( studio, dialog, buffer, draft, baseline, "The look-up changed the book or the draft" );
        return;

        DictionaryLookupRequest[] LookUp( string at, string? pick, params Func<DictionaryLookupRequest, DictionaryLookupChoice?>[] choose )
        {
            offered.Clear();
            picked = pick;
            foreach ( var answer in choose )
            {
                answers.Enqueue( answer );
            }

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", at, 2 );
            Execute( studio, "dictionary-lookup" );
            return [ .. offered ];
        }

        static DictionaryLookupChoice Add( DictionaryLookupRequest request ) => new( DictionaryLookupAction.AddDictionary, request.Word, request.Language );

        string[] Rows() => [ .. results.Items.Select( item => item!.ToString()! ) ];

        void Ask( string text, string? inLanguage )
        {
            ( word.Text, language.Text ) = ( text, inLanguage );
            Find<Button>( dialog, "DictionaryLookupFind" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        }

        // A dictionary whose file is gone is listed as unreadable when the application starts again; removing forgets it and deletes nothing.
        LexicalDictionaries Restarted()
        {
            var loading = new LexicalDictionaryLibrary( new DictionaryPreferenceFile( studio.Appearance ), LanguageTag.Normalize ).LoadAsync( CancellationToken.None );
            Pump( loading );
            return loading.Result;
        }

        // Only the explicit request opens the word's page, in the edition of its language; the look-up then comes back.
        static DictionaryLookupChoice Online( DictionaryLookupRequest request ) => new( DictionaryLookupAction.OpenOnline, request.Word, request.Language );
    } );
}
