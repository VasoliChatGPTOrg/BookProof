using System.Globalization;

internal sealed partial class GuiSuite
{
    private void InterfaceLanguageChecks()
    {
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
            Check( setting.SettingsPath == Path.Combine( temp, "interface-language.json" ) && setting.Saved == InterfaceLanguage.System );
            var saveLabel = studio.SaveLabel.Text;
            Execute( studio, "interface-language-serbian" );
            Check( setting.Saved == InterfaceLanguage.Serbian && Equals( CultureInfo.CurrentUICulture, interfaceCulture ) && studio.SaveLabel.Text == saveLabel,
                "Choosing a language changed the open workspace instead of the next start" );
            Check( studio.GlobalStatus.Text?.Contains( UiText.SerbianLanguageName, StringComparison.Ordinal ) == true, studio.GlobalStatus.Text ?? "" );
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
