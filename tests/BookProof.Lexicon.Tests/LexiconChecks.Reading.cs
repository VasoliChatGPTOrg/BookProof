using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Themes;
using Vipl.BookProof.View.TestFixtures;
using Vipl.BookProof.WorkspaceModel;
using Xunit;

namespace Vipl.BookProof.Lexicon.Tests;

// Issue #440 ("Mockup location: Reading · Dictionary, click/tap word, language dropdown, anchored popup"): a word of the text in the imported
// dictionaries, beside the word. The command, the choices and the popup of the module run here without the application; the GUI suite shows them in the text.
public sealed partial class LexiconChecks
{
    private const string River = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p lang='en'>The river bank was high. <span lang='sr'>Нова реч</span> - stays.</p></body></html>";

    /// <summary>
    /// The window of a reader with the module as the hosts compose it, over a folder that keeps its settings. The log keeps what the popup starts and
    /// opens, in order.
    /// </summary>
    private sealed class ReadingWindow : IAnchoredContentCommandHost, IDisposable
    {
        private readonly ServiceProvider _services;
        private DialogView? _view;

        internal ReadingWindow( string folder, params LexicalDictionarySource[] sources )
        {
            var services = new ServiceCollection();
            services.AddSingleton<IWorkspacePreferences>( new SavedPreferences( Path.Combine( folder, "appearance.json" ) ) );
            new DictionaryModule().Register( services );
            _services = services.BuildServiceProvider();
            if ( sources.Length > 0 )
            {
                Assert.True( Get<ILexicalDictionarySourceStore>().TryWrite( sources ) );
            }
        }

        private readonly List<string> _log = [];

        /// <summary>The annotations of the Reading module, which an edition can leave out.</summary>
        internal string[] Annotations { get; set; } = [ "annotate-highlight", "annotate-note" ];

        internal TaskCompletionSource<bool> Browser { get; } = new();

        internal PaneWindow? Popup { get; private set; }

        internal DialogView View => _view!;

        /// <summary>The text of the book the popup stands at.</summary>
        internal string? Anchor { get; private set; }

        internal IStudioChoiceCommand Click => _services.GetServices<IStudioChoiceCommand>().OfType<DictionaryClickChoice>().Single();

        internal DictionaryPopupCommand Command => _services.GetServices<IStudioContentCommand>().OfType<DictionaryPopupCommand>().Single();

        internal T Get<T>() where T : notnull => _services.GetRequiredService<T>();

        internal string[] TakeLog()
        {
            string[] log = [ .. _log ];
            _log.Clear();
            return log;
        }

        internal bool Shows( string control ) => Popup is not null && _view!.Names.Find( "DictionaryPopup" + control ) is Control { IsEffectivelyVisible: true };

        /// <summary>Asks after the first character of a text, or on the whole text when it is selected, here from its end to its start.</summary>
        internal Task AskAsync( string at, bool selected = false, bool click = false, Func<bool>? current = null, bool cancelled = false )
        {
            var start = River.IndexOf( at, StringComparison.Ordinal );
            var ( anchor, active ) = selected ? ( start + at.Length, start ) : ( start + 1, start + 1 );
            ContentCommandInvocation invocation = new( this, River, anchor, active, current ?? ( () => true ), status => _log.Add( "status " + status ),
                cancelled ? new( true ) : TestContext.Current.CancellationToken );
            return click ? Command.AnswerClickAsync( invocation ) : Command.ExecuteAsync( invocation );
        }

        internal async Task<PaneWindow> OpenAsync( string at, bool selected = false )
        {
            await AskAsync( at, selected );
            return Popup ?? throw new InvalidOperationException( "Nothing was shown at " + at );
        }

        public void ShowBeside( DialogView view, ( int Start, int End ) range )
        {
            Close();
            ( _view, Anchor ) = ( view, River[ range.Start .. range.End ] );
            view.CloseRequested += _ =>
            {
                _log.Add( "close" );
                Close();
            };
            Popup = new( view, view.Names, "DictionaryPopup", () => Task.CompletedTask );
            view.ReportOpened();
        }

        internal void Close()
        {
            Popup?.Dispose();
            _view?.Dispose();
            Popup = null;
        }

        public bool Offers( string command ) => Annotations.Contains( command );

        public void Start( string command, ( int Start, int End )? range )
        {
            _log.Add( command + " " + ( range is { } place ? River[ place.Start .. place.End ] : "" ) );
        }

        public Task<bool> OpenAsync( Uri address )
        {
            _log.Add( "open " + address.AbsoluteUri );
            return Browser.Task;
        }

        /// <summary>The text stays in sight while a reader looks a word up, so nothing opens a dialog.</summary>
        public Task<T> ShowAsync<T>( DialogView view ) => throw new InvalidOperationException( "A look-up opened the dialog " + view );

        public Task<string?> PickAsync( string title, string[] patterns ) => throw new InvalidOperationException( "A look-up asked for a file: " + title );

        public void Dispose()
        {
            Close();
            _services.Dispose();
        }
    }

    /// <summary>An English dictionary with homographs and forms, a second one for the same language, and a Serbian one in the Latin script.</summary>
    private static LexicalDictionarySource[] WriteReadersDictionaries( string folder ) =>
    [
        new( WriteStarDict( folder,
            "english",
            [ ( "Bank", Text( "a proper name" ) ), ( "bank", Text( "an institution that keeps money" ) ), ( "bank", Text( "the land beside a river" ) ) ],
            forms: [ ( "banks", 2 ) ] ),
            "en-GB" ),
        new( WriteStarDict( folder, "science", [ ( "bank", Text( "a row of similar devices" ) ) ] ), "en" ),
        new( WriteStarDict( folder, "srpski", [ ( "reč", Text( "jedinica jezika" ) ) ] ), "sr-Latn" )
    ];

    /// <summary>The headword, origin and text of every answer the popup shows.</summary>
    private static string[] Answers( PaneWindow popup ) =>
    [
        .. popup.Find<StackPanel>( "Articles" ).Children
            .OfType<StackPanel>()
            .Select( article => string.Join( " | ", article.Children.OfType<TextBlock>().Select( line => line.Text ) ) )
    ];

    private static string Answer( string headword, string dictionary, string kind, string text ) =>
        $"{headword} | {Phrase( DictionaryUiText.DictionaryPopupOrigin, dictionary + " dictionary", kind )} | {text}";

    private static string Phrase( string template, params object[] values ) => string.Format( CultureInfo.CurrentCulture, template, values );

    private static void UseModuleStyles()
    {
        var styles = Application.Current!.Styles;
        styles.Add( new FluentTheme() );
        styles.Add( new StudioMetrics() );
        styles.Add( new DictionaryModule().CreateStyles() );
    }

    // #440 ("language dropdown") with #653 and #646: the group of the approved Reading page belongs to the module, so an edition without dictionaries has no
    // part of it. The look-up dialog, where dictionaries are added and removed, keeps its place on this page as the settings of the dictionary.
    [ Fact( DisplayName = "The module brings the Dictionary group of the Reading page with the popup, the click choice, the settings and the language" ) ]
    public async Task ReadingGroup() => await InLexiconFolder( folder =>
    {
        using ReadingWindow reader = new( folder, WriteReadersDictionaries( folder ) );
        var section = reader.Get<RibbonSection>();
        Assert.True( section is { Tab: StudioRibbonTab.Reading, Id: "dictionaries", Order: 60 } );
        var group = section.Create();
        Assert.True( group is { Priority: 3, Items: [ RibbonColumn { Items: [ RibbonRow, RibbonRow ] } ] } );
        var rows = ( ( RibbonColumn ) group.Items[ 0 ] ).Items.Cast<RibbonRow>().ToArray();
        Assert.True( rows[ 0 ].Items is [ RibbonButton { Id: "dictionary-popup", Size: RibbonCommandSize.Small }, RibbonCheckBox { Id: "dictionary-on-click" } ] );
        Assert.True( rows[ 1 ].Items is [ RibbonButton { Id: "dictionary-lookup", Size: RibbonCommandSize.Icon }, RibbonValueList ] );
        var languages = ( RibbonValueList ) rows[ 1 ].Items[ 1 ];
        Assert.Equal( [ "dictionary-language:auto", "dictionary-language:en", "dictionary-language:sr" ], languages.ReadValues().Select( value => value.Id ) );
        return Task.CompletedTask;
    } );

    // #440 ("nearest lang/xml:lang"; "language dropdown"; "provider selection"): words are looked up in the language of the text until the reader chooses one.
    // The choices are kept for the next start, and a chosen language stays on offer after its dictionary has gone.
    [ Fact( DisplayName = "The dictionary language follows the text until one is chosen, and the choices are kept for the next start" ) ]
    public async Task ReadingChoices() => await InLexiconFolder( folder =>
    {
        var sources = WriteReadersDictionaries( folder );
        using ( ReadingWindow reader = new( folder, [ .. sources, new( Path.Combine( folder, "klingon.ifo" ), "tlh" ), new( Path.Combine( folder, "any.ifo" ), null ) ] ) )
        {
            var ( languages, click ) = ( reader.Get<DictionaryLanguageChoice>(), reader.Click );
            Assert.Equal( [ ( "Auto", "dictionary-language:auto" ), ( "English", "dictionary-language:en" ), ( "Serbian", "dictionary-language:sr" ), ( "tlh", "dictionary-language:tlh" ) ], languages.Choices );
            Assert.True( languages is IStudioChoiceCommand { HasValues: true } values && values.Owns( "dictionary-language:sr" ) && !values.Owns( "dictionary-lookup" ) );
            Assert.True( click is { HasValues: false } && click.Owns( "dictionary-on-click" ) );
            Assert.Equal( [ "dictionary-language:auto" ], Chosen( languages ) );
            Assert.True( click.IsChosen( click.Id ) && reader.Command.AnswersClicks );
            languages.Choose( "dictionary-language:sr" );
            click.Choose( click.Id );
            Assert.Equal( [ "dictionary-language:sr" ], Chosen( languages ) );
            Assert.False( click.IsChosen( click.Id ) || reader.Command.AnswersClicks );
        }

        using ReadingWindow next = new( folder, sources[ 0 ] );
        var kept = next.Get<DictionaryLanguageChoice>();
        Assert.Equal( [ "dictionary-language:auto", "dictionary-language:en", "dictionary-language:sr" ], kept.Choices.Select( choice => choice.Id ) );
        Assert.Equal( [ "dictionary-language:sr" ], Chosen( kept ) );
        Assert.False( next.Click.IsChosen( next.Click.Id ) );
        kept.Choose( "dictionary-language:auto" );
        next.Click.Choose( next.Click.Id );
        Assert.Equal( [ "dictionary-language:auto", "dictionary-language:en" ], kept.Choices.Select( choice => choice.Id ) );
        Assert.True( next.Command.AnswersClicks );
        // Without a dictionary a click has nothing to show and keeps its ordinary meaning.
        Assert.True( next.Get<LexicalDictionaryLibrary>().Remove( sources[ 0 ].Path ) && !next.Command.AnswersClicks );
        return Task.CompletedTask;

        static IEnumerable<string> Chosen( DictionaryLanguageChoice languages ) => languages.Choices.Select( choice => choice.Id ).Where( languages.IsChosen );
    } );

    // #440 ("click/tap word"; "anchored popup … mark or note selection"): the popup stands at the word and marks it, so the word needs the
    // whole range that writes it in the source.
    [ Fact( DisplayName = "A word has its whole range in the source, through inline markup and character references" ) ]
    public void WordRanges()
    {
        const string source = "<p>A na&#239;ve <em>wo</em>rd, &quot;k&amp;k&quot; caf&#xE9; \U00010414\U0001042F</p>";
        Check( "na&", "naïve", "na&#239;ve" );
        Check( "wo<", "word", "wo</em>rd" );
        Check( "rd,", "word", "wo</em>rd" );
        Check( "caf", "café", "caf&#xE9;" );
        Check( "\U0001042F", "\U00010414\U0001042F", "\U00010414\U0001042F" );
        return;

        static void Check( string at, string word, string written )
        {
            var place = source.IndexOf( at, StringComparison.Ordinal );
            var found = LexicalLookup.LocateWord( source, place, place, TestContext.Current.CancellationToken );
            Assert.True( found is { } range && range.Word == word && source[ range.Start .. range.End ] == written, $"{at}: {found}" );
        }
    }

    // #440 ("click/tap word"; "anchored popup keyboard/touch, mark or note selection"; "cancellation"): the key opens the popup for typing also beside no word,
    // and a click shows nothing there. An answer that comes after the text changed or the command was cancelled is not shown.
    [ AvaloniaFact( DisplayName = "The popup stands at the word of the text and marks what the reader selected, and a click beside every word shows nothing" ) ]
    public async Task PopupPlaces() => await InLexiconFolder( async folder =>
    {
        UseModuleStyles();
        using ReadingWindow reader = new( folder, WriteReadersDictionaries( folder ) );
        var popup = await reader.OpenAsync( "bank" );
        Assert.Equal( "bank", reader.Anchor );
        Assert.True( popup.Find<TextBox>( "Word" ) is { Text: "bank", IsFocused: true, SelectedText: "bank" } );
        await popup.PressAsync( "Highlight" );
        Assert.Equal( [ "close", "annotate-highlight bank" ], reader.TakeLog() );

        // The first word of a selection is looked up. A note is for all the text the reader selected.
        popup = await reader.OpenAsync( "river bank", selected: true );
        Assert.True( reader.Anchor == "river" && popup.Find<TextBox>( "Word" ).Text == "river" );
        await popup.PressAsync( "Note" );
        Assert.Equal( [ "close", "annotate-note river bank" ], reader.TakeLog() );

        await reader.AskAsync( "- ", click: true );
        Assert.Null( reader.Popup );
        popup = await reader.OpenAsync( "- " );
        Assert.True( reader.Anchor == "" && popup.Find<TextBox>( "Word" ) is { Text: "", IsFocused: true } && !reader.Shows( "Highlight" ) && !reader.Shows( "Note" ) );
        Assert.Equal( DictionaryUiText.DictionaryLookupNoWord, popup.Text( "Status" ) );

        // The text keeps the focus after a click.
        await reader.AskAsync( "bank", click: true );
        Assert.True( reader.Popup!.Find<TextBox>( "Word" ) is { Text: "bank", IsFocused: false } && reader.Shows( "Highlight" ) );
        await reader.AskAsync( "river", current: () => false );
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => reader.AskAsync( "river", cancelled: true ) );
        Assert.Equal( "bank", reader.Popup!.Find<TextBox>( "Word" ).Text );
        Assert.Empty( reader.TakeLog() );
    } );

    // #440 ("definitions/POS/translation and attribution, missing/error states"; "Test real dictionary files, missing/ambiguous word, language"). The first
    // dictionary lists "banks" as a form of its second "bank"; in the other one it is a regular form of the headword.
    [ AvaloniaFact( DisplayName = "The popup lists every answer with its dictionary, says what is missing or cannot be read, and marks only the word of the text" ) ]
    public async Task PopupAnswers() => await InLexiconFolder( async folder =>
    {
        UseModuleStyles();
        var missing = Path.Combine( folder, "missing.ifo" );
        using ReadingWindow reader = new( folder, [ .. WriteReadersDictionaries( folder ), new( missing, "en" ) ] );
        var popup = await reader.OpenAsync( "bank" );
        Assert.Equal( [
            Answer( "bank", "english", DictionaryUiText.DictionaryLookupMatchExact, "an institution that keeps money" ),
            Answer( "bank", "english", DictionaryUiText.DictionaryLookupMatchExact, "the land beside a river" ),
            Answer( "bank", "science", DictionaryUiText.DictionaryLookupMatchExact, "a row of similar devices" ),
            Answer( "Bank", "english", DictionaryUiText.DictionaryLookupMatchCase, "a proper name" )
        ],
            Answers( popup ) );
        Assert.StartsWith( Phrase( DictionaryUiText.DictionaryLookupFound, 4, "bank" ) + Environment.NewLine + missing, popup.Text( "Status" ), StringComparison.Ordinal );
        Assert.True( reader.Shows( "Manage" ) );

        LookUp( "banks" );
        Assert.Equal( [
            Answer( "bank", "english", DictionaryUiText.DictionaryLookupMatchForm, "the land beside a river" ),
            Answer( "bank", "science", DictionaryUiText.DictionaryLookupMatchForm, "a row of similar devices" )
        ], Answers( popup ) );
        Assert.False( reader.Shows( "Highlight" ) || reader.Shows( "Note" ) );
        LookUp( "meander" );
        Assert.StartsWith( Phrase( DictionaryUiText.DictionaryLookupNotFound, "meander" ), popup.Text( "Status" ), StringComparison.Ordinal );
        Assert.Empty( Answers( popup ) );
        LookUp( " bank " );
        Assert.True( Answers( popup ).Length == 4 && reader.Shows( "Highlight" ) && reader.Shows( "Note" ) );

        // The Serbian word is found in the other script. The unreadable English dictionary has nothing to do with it.
        popup = await reader.OpenAsync( "реч" );
        Assert.Equal( [ Answer( "reč", "srpski", DictionaryUiText.DictionaryLookupMatchScript, "jedinica jezika" ) ], Answers( popup ) );
        Assert.Equal( Phrase( DictionaryUiText.DictionaryLookupFound, 1, "реч" ), popup.Text( "Status" ) );
        Assert.False( reader.Shows( "Manage" ) );

        reader.Get<DictionaryLanguageChoice>().Choose( "dictionary-language:fr" );
        popup = await reader.OpenAsync( "реч" );
        Assert.True( popup.Text( "Status" ) == Phrase( DictionaryUiText.DictionaryLookupNoDictionary, "fr" ) && reader.Shows( "Manage" ) );
        await popup.PressAsync( "Manage" );
        Assert.Equal( [ "close", "dictionary-lookup реч" ], reader.TakeLog() );
        return;

        void LookUp( string word )
        {
            var field = popup.Find<TextBox>( "Word" );
            field.Text = word;
            field.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter
            } );
        }
    } );

    // #440 ("anchored popup keyboard/touch, mark or note selection"): a long article leaves the actions in sight. A phone on its side has less room than the actions
    // take, so there all of it scrolls, from the query on.
    [ AvaloniaFact( DisplayName = "The popup keeps its actions in sight under a long article, and in a low room it scrolls as a whole and shows the answer" ) ]
    public async Task PopupRooms() => await InLexiconFolder( async folder =>
    {
        UseModuleStyles();
        var lines = string.Join( "\n", Enumerable.Range( 1, 300 ).Select( line => "line " + line ) );
        using ReadingWindow reader = new( folder, new LexicalDictionarySource( WriteStarDict( folder, "english", [ ( "bank", Text( lines ) ) ] ), "en" ) );
        var popup = await reader.OpenAsync( "bank" );
        var ( page, articles, online ) = ( popup.Find<ScrollViewer>( "Page" ), popup.Find<StackPanel>( "Articles" ), popup.Find<Button>( "Online" ) );
        Assert.True( articles.Bounds.Height > page.Bounds.Height && InSight( online ) && InSight( popup.Find<Button>( "Close" ) ),
            $"{articles.Bounds} in {page.Bounds}" );

        reader.View.MaxHeight = 150;
        reader.View.UpdateLayout();
        Assert.True( InSight( popup.Find<TextBox>( "Word" ) ) && InSight( Headword() ) && !InSight( online ),
            $"{page.Offset} of {page.Extent} in {page.Viewport}" );
        online.BringIntoView();
        reader.View.UpdateLayout();
        Assert.True( InSight( online ) && !InSight( Headword() ) );
        await popup.PressAsync( "Find" );
        reader.View.UpdateLayout();
        Assert.True( InSight( Headword() ) );
        return;

        TextBlock Headword() => articles.GetLogicalDescendants().OfType<TextBlock>().First();

        // Scrolling a control to the edge of the page leaves a rounding error there.
        bool InSight( Control control ) => new Rect( page.Bounds.Size ).Inflate( 0.5 ).Contains( new Rect( control.Bounds.Size ).TransformToAABB( control.TransformToVisual( page )!.Value ) );
    } );

    // #440 ("Optional explicit online lookup with no automatic text transmission"; "Test … privacy").
    [ AvaloniaFact( DisplayName = "The popup sends a word only when the reader opens its online page, and says what became of it" ) ]
    public async Task PopupPrivacy() => await InLexiconFolder( async folder =>
    {
        UseModuleStyles();
        using ReadingWindow reader = new( folder, WriteReadersDictionaries( folder ) );
        reader.Annotations = [];
        var popup = await reader.OpenAsync( "bank" );
        Assert.False( reader.Shows( "Highlight" ) || reader.Shows( "Note" ) );
        Assert.Equal( DictionaryUiText.DictionaryLookupOnlineHelp, ToolTip.GetTip( popup.Find<Button>( "Online" ) ) );
        popup.Find<TextBox>( "Word" ).Text = " ";
        Assert.False( popup.Enabled( "Online" ) );
        popup.Find<TextBox>( "Word" ).Text = "meander";
        await popup.PressAsync( "Find" );
        Assert.True( popup.Enabled( "Online" ) );
        Assert.Empty( reader.TakeLog() );

        await popup.PressAsync( "Online" );
        Assert.Equal( [ "open https://en.wiktionary.org/wiki/meander" ], reader.TakeLog() );
        // The browser can answer after the reader has gone on.
        reader.Close();
        reader.Browser.SetResult( false );
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( [ "status " + Phrase( DictionaryUiText.DictionaryLookupOnlineFailed, "en.wiktionary.org" ) ], reader.TakeLog() );

        popup = await reader.OpenAsync( "bank" );
        await popup.PressAsync( "Online" );
        Assert.Equal( Phrase( DictionaryUiText.DictionaryLookupOnlineFailed, "en.wiktionary.org" ), popup.Text( "Status" ) );
        await popup.PressAsync( "Close" );
        Assert.Null( reader.Popup );
    } );
}
