using System.Globalization;
using Avalonia.Automation;
using Avalonia.Media;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    /// <summary>Runs a check that may leave the application in another language or direction, then returns it to English from left to right.</summary>
    private void WithInterfaceRestored( Action check )
    {
        var ( formatting, defaultFormatting ) = ( CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture );
        try
        {
            WithInterfaceLanguageRestored( check );
        }
        finally
        {
            ( CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture ) = ( formatting, defaultFormatting );
            InterfacePresentation.Apply( Application.Current!, InterfaceLocales.English );
        }
    }

    /// <summary>Opens the language selector of a workspace as its command does.</summary>
    private static ( Window Dialog, ListBox Languages, TextBox Search, Task Command ) OpenLanguageSelector( StudioWindow studio )
    {
        var ( dialog, command ) = OpenViewDialog<InterfaceLanguageDialog>( studio, "interface-language" );
        return ( dialog, Find<ListBox>( dialog, "InterfaceLanguages" ), Find<TextBox>( dialog, "InterfaceLanguageSearch" ), command );
    }

    private static string[] ListedLanguages( ListBox list ) =>
        [ .. list.Items.OfType<ListBoxItem>().Select( item => AutomationProperties.GetName( item )! ) ];

    /// <summary>Finds a language in the selector by what a reader types, applies the first match and returns the window that took over.</summary>
    private static StudioWindow ChooseLanguage( StudioWindow studio, string search )
    {
        var ( dialog, languages, field, command ) = OpenLanguageSelector( studio );
        field.Text = search;
        Dispatcher.UIThread.RunJobs();
        Assert.Single( languages.Items );
        Find<Button>( dialog, "InterfaceLanguageApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( command );
        Assert.True( studio.Successor is not null, "The chosen language did not take over the workspace: " + studio.GlobalStatus.Text );
        Pump( studio.Successor!.AdoptionTask );
        return studio.Successor;
    }

    // #521: "Include searchable autonyms and script labels in the selector"; only complete languages are offered, and an
    // alias says that it is not a translation and appears only with its target.
    [ AvaloniaFact( DisplayName = "The language selector offers only languages with text, finds them by their own and English names and marks the Italian alias" ) ]
    public void LanguageSelectorOffersLanguagesWithText()
    {
        var studio = OpenStudio();
        var ( dialog, languages, search, command ) = OpenLanguageSelector( studio );
        var all = ListedLanguages( languages );
        Assert.Equal( [ "English, English", "Italiano, " + ControlsText.Format( ShellText.InterfaceLanguageAliasNote, "Italian", "Latina vulgaris" ), "Latina vulgaris, Vulgar Latin",
            "Srpski (latinica), Serbian (Latin)", "Српски (ћирилица), Serbian (Cyrillic)", "עברית, Modern Hebrew" ], all.Skip( 1 ) );
        Assert.StartsWith( "System (", all[ 0 ], StringComparison.Ordinal );
        foreach ( var ( text, expected ) in new[] { ( "ćirilica", 0 ), ( "ЋИРИЛИЦА", 1 ), ( "serbian", 2 ), ( "עבר", 1 ), ( "hebrew", 1 ), ( "vulg", 1 ), ( "it", 1 ), ( "deutsch", 0 ), ( " ", 7 ) } )
        {
            search.Text = text;
            Dispatcher.UIThread.RunJobs();
            Assert.True( languages.ItemCount == expected, $"{text}: {string.Join( " | ", ListedLanguages( languages ) )}" );
            Assert.Equal( expected > 0, Find<Button>( dialog, "InterfaceLanguageApply" ).IsEnabled );
        }
        dialog.Close();
        Pump( command );
        Assert.Null( studio.Successor );
        studio.CloseTestSession();
    }

    // #521: "Mirror layout where semantically appropriate; do not blindly mirror document content ... or editing panes", and
    // #212: the change is immediate and keeps the session, the draft and the selection.
    [ AvaloniaFact( DisplayName = "A right-to-left interface mirrors the workspace at once and leaves the book, its source and the draft as they were" ) ]
    public void RightToLeftInterfaceMirrorsWorkspace() => WithInterfaceRestored( () =>
    {
        var ( studio, buffer ) = StudioWithRevisionDraft();
        var ( session, state, draft ) = ( studio.Session, studio.State, buffer.Draft );
        var translated = ChooseLanguage( studio, "hebrew" );
        Assert.True( translated.FlowDirection == FlowDirection.RightToLeft && ReferenceEquals( translated.Session, session ) && ReferenceEquals( translated.State, state )
            && buffer.Draft == draft && buffer.Modified );
        Pump( translated.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
        foreach ( var mode in new[] { "edit", "compare" } )
        {
            Execute( translated, "mode-" + mode, "view-split" );
            Dispatcher.UIThread.RunJobs();
            var surfaces = translated.GetVisualDescendants().OfType<Control>().Where( control => control is AvaloniaEdit.TextEditor or DocumentFlowPanel or SourceOverview ).ToArray();
            Assert.NotEmpty( surfaces );
            Assert.All( surfaces, surface => Assert.Equal( FlowDirection.LeftToRight, surface.FlowDirection ) );
            Assert.Equal( FlowDirection.RightToLeft, translated.Ribbon.FlowDirection );
            LanguageCaptures.Add( translated, "rtl-" + mode );
        }
        foreach ( var ( icon, direction ) in new[] { ( "undo", FlowDirection.RightToLeft ), ( "bold", FlowDirection.LeftToRight ), ( "align-left", FlowDirection.LeftToRight ) } )
        {
            var glyph = StudioControls.Glyph( icon );
            var host = new Decorator
            {
                FlowDirection = FlowDirection.RightToLeft,
                Child = glyph
            };
            Assert.True( glyph.FlowDirection == direction && host.Child == glyph, icon );
        }
        var ( dialog, languages, _, command ) = OpenLanguageSelector( translated );
        Assert.True( dialog.FlowDirection == FlowDirection.RightToLeft && ListedLanguages( languages )[ languages.SelectedIndex ].StartsWith( "עברית", StringComparison.Ordinal ) );
        LanguageCaptures.Add( dialog, "rtl-languages" );
        dialog.Close();
        Pump( command );
        translated.CloseTestSession();
    } );

    // #521: Italian "immediately switch[es] the complete UI to Vulgar Latin and resolve[s]/persist[s] the effective locale as
    // Vulgar Latin", "including after restart", "never Classical, Ecclesiastical, Neo-Latin or English, and does not change
    // the book's language".
    [ AvaloniaFact( DisplayName = "Choosing Italian shows and saves Vulgar Latin, also after a restart, and leaves the book's language and bytes" ) ]
    public void ItalianIsVulgarLatin() => WithInterfaceRestored( () =>
    {
        var ( studio, _ ) = StudioWithRevisionDraft();
        var ( path, bytes ) = ( studio.UiLanguage.SettingsPath, Snapshot( studio.Session.Project.After! ) );
        var translated = ChooseLanguage( studio, "Italiano" );
        var home = ( string ) translated.Ribbon.Items.OfType<TabItem>().Single( item => item.Tag is StudioRibbonTab.Home ).Header!;
        var english = EditWorkspaceText.Resources.GetString( nameof( EditWorkspaceText.Home ), CultureInfo.InvariantCulture )!;
        Assert.Equal( PseudoLanguage.Translate( english, "la-VULGAR" ), home );
        Assert.Equal( "\"la-x-vulgar\"", File.ReadAllText( path ) );
        Assert.True( Preserved( translated.Session.Project.After!, bytes ), "The interface language changed the book" );
        Execute( translated, "mode-edit" );
        LanguageCaptures.Add( translated, "long-edit" );

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "en" );
        InterfaceLanguageSetting restarted = new( path );
        restarted.Apply();
        Assert.True( restarted.ShownLocale.Tag == PseudoLanguage.AliasTarget && CultureInfo.CurrentUICulture.Name == "la-VULGAR" );
        translated.CloseTestSession();
    } );
}

/// <summary>Pictures of the interface in a pseudo-language, for a person to look at, when a capture folder is given.</summary>
internal static class LanguageCaptures
{
    internal static void Add( TopLevel surface, string name )
    {
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } output )
        {
            GuiCaptureReport report = new( Path.Combine( output, "languages", name ) );
            report.Add( surface, name, "language", "light" );
            report.Save();
        }
    }
}
