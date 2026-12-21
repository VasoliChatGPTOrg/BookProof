using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>Runs a check that changes the interface language, then restores the thread cultures and removes the saved choice.</summary>
    private void WithInterfaceLanguageRestored( Action check )
    {
        var interfaceCulture = CultureInfo.CurrentUICulture;
        var defaultInterfaceCulture = CultureInfo.DefaultThreadCurrentUICulture;
        try
        {
            check();
        }
        finally
        {
            CultureInfo.CurrentUICulture = interfaceCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultInterfaceCulture;
            File.Delete( Path.Combine( TempDirectory, "interface-language.json" ) );
        }
    }

    /// <summary>
    /// Runs a themed check once in English and once in Serbian Latin, then restores the interface culture and the light theme.
    /// A step shared by the localized review checks (#675 test duplication); each check states its own provenance.
    /// </summary>
    private static void InEnglishAndSerbian( Action check )
    {
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            foreach ( var language in new[] { "en", "sr-Latn" } )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                check();
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
            StudioAppearance.Show( AppearancePreference.Light );
        }
    }

    /// <summary>A workspace with the Revision open and an unsaved draft of book.xhtml, whose language handoff the checks follow.</summary>
    private ( StudioWindow Studio, SourceBuffer Buffer ) StudioWithRevisionDraft()
    {
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "Numbers matter", "Numbers still matter", StringComparison.Ordinal ) );
        return ( studio, buffer );
    }

    /// <summary>Runs a language command and returns the window that took over the workspace once it has adopted it.</summary>
    private static StudioWindow HandOver( StudioWindow studio, string command )
    {
        Execute( studio, command );
        Check( studio.Successor is not null, "Choosing a language did not hand the workspace to a window in that language" );
        Pump( studio.Successor!.AdoptionTask );
        return studio.Successor;
    }

    private sealed class WindowSessionProbe : ISessionParticipant<EditingSession>
    {
        internal EditingSession? Session { get; private set; }
        internal Action? Changed { get; set; }
        internal int Changes { get; private set; }
        internal int Disposals { get; private set; }

        public void Activate( EditingSession session ) => Session = session;

        public void OnChanged()
        {
            Dispatcher.UIThread.VerifyAccess();
            Changes ++;
            Changed?.Invoke();
        }

        public void Dispose() => Disposals ++;
    }

    private ( StudioWindow Studio, WindowSessionProbe Probe ) OpenObservedStudio()
    {
        var probe = new WindowSessionProbe();
        var studio = OpenComposedStudio( services => services.AddScoped<ISessionParticipant<EditingSession>>( _ => probe ) );
        return ( studio, probe );
    }

    private void InterfaceLanguageChecks()
    {
        // #648 (80ec78a1, c30f79b4). A participant can save inline without changing the version.
        // The interrupted edit must not cancel and restart the position lookup queued by that save.
        Test( "A save inside a participant keeps the latest position lookup",
            () =>
            {
                var ( studio, probe ) = OpenObservedStudio();
                var session = studio.Session;
                var before = probe.Changes;
                var previous = studio.PositionStatusTask;
                Task? saved = null;
                probe.Changed = () =>
                {
                    if ( !session.Dirty )
                        return;
                    session.MarkSaved();
                    saved = studio.PositionStatusTask;
                };
                session.Touch();
                Check( !session.Dirty && probe.Changes == before + 2 );
                Check( saved is not null && !ReferenceEquals( saved, previous ) );
                Check( ReferenceEquals( saved, studio.PositionStatusTask ) );
                studio.CloseTestSession();
                Check( probe.Disposals == 1 );
            } );

        // #648 (80ec78a1). The dispatcher can receive a worker notification after a save of that same version.
        // Hold off pumping until the save is delivered inline so the ordering is deterministic.
        Test( "A delayed dirty notification does not restart document work after a newer save",
            () =>
            {
                var ( studio, probe ) = OpenObservedStudio();
                var session = studio.Session;
                var before = probe.Changes;
                Task.Run( session.Touch ).WaitAsync( UiWaitTimeout ).GetAwaiter().GetResult();
                Check( session.Dirty && probe.Changes == before );
                var version = session.ChangeVersion;
                session.MarkSaved();
                Check( !session.Dirty && probe.Changes == before + 1 );
                Dispatcher.UIThread.RunJobs();
                Check( session.ChangeVersion == version && !session.Dirty && probe.Changes == before + 1 );
                studio.CloseTestSession();
                Check( probe.Disposals == 1 );
            } );

        // #648: old, temporary and adopted views can all share the workspace service provider.
        // Only the adopted scope may handle the next notification, including a save from a worker.
        Test( "A language handoff retires module participants and dispatches saves only to the adopted view",
            () => WithInterfaceLanguageRestored( () =>
            {
                List<WindowSessionProbe> scopes = [];
                var studio = OpenComposedStudio( services => services.AddScoped<ISessionParticipant<EditingSession>>( _ =>
                {
                    var participant = new WindowSessionProbe();
                    scopes.Add( participant );
                    return participant;
                } ) );
                var first = scopes.Single();
                var session = studio.Session;
                Check( ReferenceEquals( first.Session, session ) && first.Changes > 0 );
                var successor = HandOver( studio, "interface-language-serbian" );
                var active = scopes.Single( item => item.Disposals == 0 );
                Check( first.Disposals == 1 && ReferenceEquals( active.Session, session ) );
                var before = active.Changes;
                var retired = first.Changes;
                Pump( Task.Run( session.MarkSaved ) );
                Check( active.Changes == before + 1 && first.Changes == retired );
                successor.CloseTestSession();
                Check( scopes.All( item => item.Disposals == 1 ) );
                var closed = active.Changes;
                session.MarkSaved();
                Check( active.Changes == closed );
            } ) );

        Test( "Choosing the interface language shows the open workspace in it at once, keeping its session, drafts and state, and saves the choice for the next start",
            () =>
        {
            var serbian = CultureInfo.GetCultureInfo( InterfaceLanguageSetting.SerbianLatinTag );
            WithInterfaceLanguageRestored( () =>
            {
                var ( studio, buffer ) = StudioWithRevisionDraft();
                var setting = studio.UiLanguage;
                var ( session, state, draft ) = ( studio.Session, studio.State, buffer.Draft );
                var translated = HandOver( studio, "interface-language-serbian" );
                Check( setting.Saved == InterfaceLanguage.Serbian && CultureInfo.DefaultThreadCurrentUICulture?.Name == InterfaceLanguageSetting.SerbianLatinTag
                    && Home( translated ) == UiText.Resources.GetString( nameof( UiText.Home ), serbian ),
                    "The open workspace did not switch to Serbian: " + Home( translated ) );
                Check( ReferenceEquals( translated.Session, session ) && ReferenceEquals( translated.State, state ) && buffer.Draft == draft && buffer.Modified,
                    "The workspace or its draft did not survive the language change" );
                Check( translated.GlobalStatus.Text?.Contains( ShellText.SerbianLanguageName, StringComparison.Ordinal ) == true, translated.GlobalStatus.Text ?? "" );
                // #486 (0669ab42): a preset palette caption follows the language handoff. #649 and #677 (323b19c9) moved the
                // caption to the Formatting catalog, so the expected text is read from the catalog that owns it.
                var serbianOcean = FormattingText.Resources.GetString( nameof( FormattingText.BookPaletteOcean ), serbian );
                var englishOcean = FormattingText.Resources.GetString( nameof( FormattingText.BookPaletteOcean ), CultureInfo.InvariantCulture );
                Check( serbianOcean != englishOcean && OceanPalette( translated ) == serbianOcean,
                    $"The preset palette caption did not follow the language handoff: {OceanPalette( translated )}" );

                Execute( translated, "interface-language-english" );
                var english = translated.Successor;
                Check( english is not null, "Choosing English did not hand the workspace back" );
                Pump( english!.AdoptionTask );
                Check( setting.Saved == InterfaceLanguage.English && Home( english ) == UiText.Resources.GetString( nameof( UiText.Home ), CultureInfo.InvariantCulture )
                    && ReferenceEquals( english.Session, session ) && buffer.Draft == draft,
                    "The workspace did not return to English with its draft" );
                Check( OceanPalette( english ) == englishOcean, $"The preset palette caption stayed in Serbian: {OceanPalette( english )}" );

                // Issue #604 (commands no test named): System saves the choice to follow the operating system and keeps the
                // workspace, whichever language that resolves to on the test machine.
                Execute( english, "interface-language-system" );
                var system = english.Successor ?? english;
                Pump( system.AdoptionTask );
                Check( setting.Saved == InterfaceLanguage.System && ReferenceEquals( system.Session, session ) && buffer.Draft == draft,
                    "Choosing System did not save it or lost the workspace" );
                system.CloseTestSession();
            } );
            return;
            string Home( StudioWindow window ) => ( string ) window.Ribbon.Items.OfType<TabItem>().Single( item => item.Tag is StudioRibbonTab.Home ).Header!;
            string OceanPalette( StudioWindow window ) => OfferedPalettes( window ).Single( choice => choice.Value == nameof( FormattingText.BookPaletteOcean ) ).Caption;
        } );

        // Issue #521 (Serbian Cyrillic is a separately selectable locale; persist the selected language and switch all open UI
        // surfaces immediately, without restarting or changing book language, drafts or workspace state, as #212 requires): the
        // Cyrillic choice hands the open workspace to a Cyrillic window with its session and draft, and is saved for the next start.
        Test( "Choosing Serbian Cyrillic shows the open workspace in Cyrillic at once, keeping its session and draft, and saves the choice",
            () =>
        {
            var cyrillic = CultureInfo.GetCultureInfo( InterfaceLanguageSetting.SerbianCyrillicTag );
            WithInterfaceLanguageRestored( () =>
            {
                var ( studio, buffer ) = StudioWithRevisionDraft();
                var setting = studio.UiLanguage;
                var ( session, draft ) = ( studio.Session, buffer.Draft );
                var translated = HandOver( studio, "interface-language-serbian-cyrillic" );
                var home = ( string ) translated.Ribbon.Items.OfType<TabItem>().Single( item => item.Tag is StudioRibbonTab.Home ).Header!;
                Check( setting.Saved == InterfaceLanguage.SerbianCyrillic && CultureInfo.DefaultThreadCurrentUICulture?.Name == InterfaceLanguageSetting.SerbianCyrillicTag
                    && home == UiText.Resources.GetString( nameof( UiText.Home ), cyrillic ) && home.Any( letter => letter is >= '\u0400' and <= '\u04FF' ),
                    "The open workspace did not switch to Serbian Cyrillic: " + home );
                Check( ReferenceEquals( translated.Session, session ) && buffer.Draft == draft && buffer.Modified, "The workspace or its draft did not survive the change to Cyrillic" );
                Check( translated.GlobalStatus.Text?.Contains( ShellText.SerbianCyrillicLanguageName, StringComparison.Ordinal ) == true, translated.GlobalStatus.Text ?? "" );
                Check( new InterfaceLanguageSetting( setting.SettingsPath ).Saved == InterfaceLanguage.SerbianCyrillic, "The Cyrillic choice was not saved for the next start" );
                translated.CloseTestSession();
            } );
        } );

        // Issue #521 (exact key parity across locales; preserve placeholders and format specifiers; no silent English fallback for
        // supported UI text), as the "UI resources translate Serbian" check does for Latin: every English entry of the interface and
        // error catalogs has its own Serbian Cyrillic text, which is a valid composite format with the English placeholders.
        // The #653 Dictionary Lookup catalog runs this contract in its own binary package host (#667).
        Test( "Serbian Cyrillic catalogs translate every interface and error entry into a valid format with the English placeholders",
            () =>
        {
            // The catalog culture itself without parents, so a missing satellite assembly cannot pass by falling back to English.
            var cyrillic = CultureInfo.GetCultureInfo( "sr-Cyrl" );
            foreach ( var resources in new[] { UiText.Resources, BookModelErrors.Resources } )
            {
                var english = resources.GetResourceSet( CultureInfo.InvariantCulture, true, false )!;
                var translated = resources.GetResourceSet( cyrillic, true, false );
                Check( translated is not null, $"{resources.BaseName}: the Serbian Cyrillic catalog is missing" );
                var entries = 0;
                foreach ( DictionaryEntry entry in english )
                {
                    var key = ( string ) entry.Key;
                    var text = translated!.GetString( key );
                    Check( text is not null, $"{resources.BaseName}: {key} has no Serbian Cyrillic text" );
                    _ = CompositeFormat.Parse( text! );
                    Check( FormatItems( text! ).SequenceEqual( FormatItems( ( string ) entry.Value! ) ), $"{resources.BaseName}: {key} changed its placeholders: {text}" );
                    entries ++;
                }
                Check( entries > 0, $"{resources.BaseName}: the English catalog is empty" );
            }
            return;
            IEnumerable<string> FormatItems( string text ) => Regex.Matches( text, @"(?<!\{)\{(\d+)(?:[,:][^{}]*)?\}" ).Select( item => item.Groups[ 1 ].Value ).Order( StringComparer.Ordinal );
        } );

        Test( "The interface language is saved per user and applies English or Serbian text at the next start without changing the book language or bytes",
            () =>
        {
            var english = CultureInfo.GetCultureInfo( "en-US" );
            Check( InterfaceLanguageSetting.Culture( InterfaceLanguage.Serbian, english ).Name == InterfaceLanguageSetting.SerbianLatinTag );
            Check( InterfaceLanguageSetting.Culture( InterfaceLanguage.English, CultureInfo.GetCultureInfo( "sr-Latn-RS" ) ).Name == InterfaceLanguageSetting.EnglishTag );
            // Issue #521 (Serbian has two separately selectable script variants) supersedes the Latin-only mapping of #60: a system
            // in Serbian Cyrillic now selects the Cyrillic catalog instead of the Latin one, and Serbian Latin stays Latin.
            Check( InterfaceLanguageSetting.Culture( InterfaceLanguage.System, CultureInfo.GetCultureInfo( "sr-Cyrl-RS" ) ).Name == InterfaceLanguageSetting.SerbianCyrillicTag );
            Check( InterfaceLanguageSetting.Culture( InterfaceLanguage.System, CultureInfo.GetCultureInfo( "sr-Latn-RS" ) ).Name == InterfaceLanguageSetting.SerbianLatinTag );
            Check( InterfaceLanguageSetting.Culture( InterfaceLanguage.SerbianCyrillic, english ).Name == InterfaceLanguageSetting.SerbianCyrillicTag );
            Check( InterfaceLanguageSetting.Culture( InterfaceLanguage.System, CultureInfo.GetCultureInfo( "de-DE" ) ).Name == "de-DE" );

            var interfaceCulture = CultureInfo.CurrentUICulture;
            var defaultInterfaceCulture = CultureInfo.DefaultThreadCurrentUICulture;
            var studio = OpenStudio();
            var setting = studio.UiLanguage;
            Check( setting.SettingsPath == Path.Combine( TempDirectory, "interface-language.json" ) && setting.Saved == InterfaceLanguage.System );
            studio.CloseTestSession();
            File.WriteAllText( setting.SettingsPath, "{ damaged" );
            Check( setting.Saved == InterfaceLanguage.System, "A damaged language setting did not fall back to System" );
            setting.Choose( InterfaceLanguage.Serbian );

            try
            {
                setting.Apply();
                var serbian = CultureInfo.GetCultureInfo( InterfaceLanguageSetting.SerbianLatinTag );
                // #651 and #521: the save state comes from the shell and Home still checks the host satellite.
                var englishSaved = ShellText.Resources.GetString( nameof( ShellText.Saved ), CultureInfo.InvariantCulture );
                Check( CultureInfo.CurrentUICulture.Name == InterfaceLanguageSetting.SerbianLatinTag && ShellText.Saved != englishSaved
                    && ShellText.Saved == ShellText.Resources.GetString( nameof( ShellText.Saved ), serbian ) );
                var translated = OpenStudio();
                var homeTab = translated.Ribbon.Items.OfType<TabItem>().Single( item => item.Tag is StudioRibbonTab.Home );
                Check( UiText.Home != UiText.Resources.GetString( nameof( UiText.Home ), CultureInfo.InvariantCulture ) && Equals( homeTab.Header, UiText.Home ),
                    "The next workspace did not open in Serbian" );
                Pump( translated.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
                Pump( translated.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
                var revision = translated.Session.Project.After!;
                var bytes = Snapshot( revision );
                Execute( translated, "validation", "mode-compare", "next" );
                var package = revision.Resources.Single( resource => resource.Key.EndsWith( ".opf", StringComparison.Ordinal ) );
                Check( Preserved( revision, bytes ) && Encoding.UTF8.GetString( package.Value.AsSpan() ).Contains( "<dc:language>en</dc:language>", StringComparison.Ordinal ),
                    "The Serbian interface changed the book's language or bytes" );
                translated.CloseTestSession();
            }
            finally
            {
                CultureInfo.CurrentUICulture = interfaceCulture;
                CultureInfo.DefaultThreadCurrentUICulture = defaultInterfaceCulture;
            }
        } );
    }
}
