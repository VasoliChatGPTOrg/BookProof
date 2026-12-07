using System.Globalization;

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

    private void InterfaceLanguageChecks()
    {
        Test( "Choosing the interface language shows the open workspace in it at once, keeping its session, drafts and state, and saves the choice for the next start",
            () =>
        {
            var serbian = CultureInfo.GetCultureInfo( InterfaceLanguageSetting.SerbianLatinTag );
            WithInterfaceLanguageRestored( () =>
            {
                var studio = OpenStudio();
                var setting = studio.UiLanguage;
                Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
                var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
                studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "Numbers matter", "Numbers still matter", StringComparison.Ordinal ) );
                var ( session, state, draft ) = ( studio.Session, studio.State, buffer.Draft );
                Execute( studio, "interface-language-serbian" );
                var translated = studio.Successor;
                Check( translated is not null, "Choosing a language did not hand the workspace to a window in that language" );
                Pump( translated!.AdoptionTask );
                Check( setting.Saved == InterfaceLanguage.Serbian && CultureInfo.DefaultThreadCurrentUICulture?.Name == InterfaceLanguageSetting.SerbianLatinTag
                    && Home( translated ) == UiText.Resources.GetString( nameof( UiText.Home ), serbian ),
                    "The open workspace did not switch to Serbian: " + Home( translated ) );
                Check( ReferenceEquals( translated.Session, session ) && ReferenceEquals( translated.State, state ) && buffer.Draft == draft && buffer.Modified,
                    "The workspace or its draft did not survive the language change" );
                Check( translated.GlobalStatus.Text?.Contains( UiText.SerbianLanguageName, StringComparison.Ordinal ) == true, translated.GlobalStatus.Text ?? "" );
                var serbianOcean = UiText.Resources.GetString( nameof( UiText.BookPaletteOcean ), serbian );
                var englishOcean = UiText.Resources.GetString( nameof( UiText.BookPaletteOcean ), CultureInfo.InvariantCulture );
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
            string OceanPalette( StudioWindow window ) => OfferedPalettes( window ).Single( choice => choice.Value == nameof( UiText.BookPaletteOcean ) ).Caption;
        } );

        Test( "The interface language is saved per user and applies English or Serbian text at the next start without changing the book language or bytes",
            () =>
        {
            var english = CultureInfo.GetCultureInfo( "en-US" );
            Check( InterfaceLanguageSetting.Culture( InterfaceLanguage.Serbian, english ).Name == InterfaceLanguageSetting.SerbianLatinTag );
            Check( InterfaceLanguageSetting.Culture( InterfaceLanguage.English, CultureInfo.GetCultureInfo( "sr-Latn-RS" ) ).Name == InterfaceLanguageSetting.EnglishTag );
            Check( InterfaceLanguageSetting.Culture( InterfaceLanguage.System, CultureInfo.GetCultureInfo( "sr-Cyrl-RS" ) ).Name == InterfaceLanguageSetting.SerbianLatinTag );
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
                var englishSaved = UiText.Resources.GetString( nameof( UiText.Saved ), CultureInfo.InvariantCulture );
                Check( CultureInfo.CurrentUICulture.Name == InterfaceLanguageSetting.SerbianLatinTag && UiText.Saved != englishSaved
                    && UiText.Saved == UiText.Resources.GetString( nameof( UiText.Saved ), serbian ) );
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
                Check( Preserved( revision, bytes ) && System.Text.Encoding.UTF8.GetString( package.Value.AsSpan() ).Contains( "<dc:language>en</dc:language>", StringComparison.Ordinal ),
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
