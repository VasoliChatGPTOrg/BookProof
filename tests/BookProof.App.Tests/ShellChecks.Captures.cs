using Avalonia.Automation;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #709. The normal ribbon walk has no selected object. Capture actual Code contexts at
    // the review width and the narrow width, keeping the source unchanged across tab switches.
    internal void CaptureContextRibbons( GuiCaptureReport report )
    {
        var studio = OpenContextRibbonBook();
        Execute( studio, "theme-light" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Cell", 1 );
        var source = code.Text;
        Capture( StudioRibbonTab.Table );
        Capture( StudioRibbonTab.Image, "Picture" );
        Capture( StudioRibbonTab.Link, "Local link" );
        Capture( StudioRibbonTab.Footnote, "Note content" );
        Capture( StudioRibbonTab.Source, "Plain paragraph" );
        Assert.Equal( source, code.Text );
        studio.CloseTestSession();
        return;

        void Capture( StudioRibbonTab kind, string? marker = null )
        {
            if ( marker is not null )
            {
                Assert.Contains( marker, source, StringComparison.Ordinal );
                code.CaretOffset = source.IndexOf( marker, StringComparison.Ordinal ) + 1;
                Dispatcher.UIThread.RunJobs();
            }
            SelectRibbonPage( studio, kind );
            foreach ( var ( size, width ) in CaptureWidths.Where( item => item.Name is "normal" or "narrow" ) )
            {
                ResizeStudio( studio, width );
                Assert.Same( RibbonTab( studio, kind ), studio.Ribbon.SelectedItem );
                report.Add( studio, "context-" + kind.ToString().ToLowerInvariant() + "-light-" + size, "ribbon-tab", "light" );
            }
        }
    }

    // Issue #470 (shared contextual validation ribbon; real screenshots per #399): the ribbon captures, which render the
    // Compare tab in the comparison workspace since 9745d4b7 (#354, #359), also render the Validation ribbon of Structure,
    // so a person can review it at every width.
    internal void CaptureRibbonTabs( GuiCaptureReport report )
    {
        var studio = OpenDemoDesign();
        var initial = Snapshot( studio.Session.Project.After! );

        foreach ( var ( theme, preference ) in ShowEachCaptureTheme( studio ) )
        {
            foreach ( var ( size, width ) in CaptureWidths.Where( item => preference == AppearancePreference.Light || item.Name == "normal" ) )
            {
                foreach ( var kind in ShowEachRibbonTab( studio, width ) )
                {
                    // #675, run 2931. A theme change cleared the position until the navigation map arrived.
                    if ( kind == StudioRibbonTab.Home )
                    {
                        Settle( studio );
                        studio.UpdateLayout();
                        Assert.NotEmpty( studio.PositionStatus.Text! );
                    }
                    report.Add( studio, "ribbon-" + kind.ToString().ToLowerInvariant() + "-" + theme + "-" + size, "ribbon-tab", theme );
                }
            }
        }

        // The contextual Compare tab exists only in the comparison workspace.
        Execute( studio, "theme-light", "two-way" );
        CaptureLightTab( StudioRibbonTab.Compare );
        Execute( studio, "mode-edit" );
        // Issue #470 (shared contextual validation ribbon): the checking workspaces show the Validation ribbon that Edit does not.
        Execute( studio, "workspace-structure" );
        CaptureLightTab( StudioRibbonTab.Structure );
        CaptureLightTab( StudioRibbonTab.Validation );
        Execute( studio, "workspace-designer" );
        CaptureLightTab( StudioRibbonTab.Workspace );
        // Issue #442 (test width 480-1440 DIP, all themes, actual native screenshots): the Print workspace's five ribbons with
        // their compact fields and disabled engine commands, at each width in the light theme and in every theme at the normal width.
        Execute( studio, "workspace-print" );
        foreach ( var tab in PrintRibbonTabs )
        {
            CaptureLightTab( tab );
        }

        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ).Where( shown => shown.Name != "light" ) )
        {
            foreach ( var tab in PrintRibbonTabs )
            {
                CaptureTab( tab, theme, CaptureWidths.Single( item => item.Name == "normal" ) );
            }
        }

        // #709. Workspace snapshots already cover the three entry tabs at 1040 and 1440 DIP.
        // Annotations previously had only an ink sample, so exercise the same page at all three widths.
        var wide = CaptureWidths.Single( item => item.Name == "wide" );
        Execute( studio, "theme-light", "workspace-reading" );
        CaptureTab( StudioRibbonTab.Reading, "light", wide );
        CaptureLightTab( StudioRibbonTab.Annotations );
        Execute( studio, "workspace-automation" );
        CaptureTab( StudioRibbonTab.Automation, "light", wide );
        Execute( studio, "workspace-publishing" );
        CaptureTab( StudioRibbonTab.Publishing, "light", wide );
        Execute( studio, "workspace-edit" );

        Assert.True( Preserved( studio.Session.Project.After!, initial ) );
        studio.CloseTestSession();
        return;

        void CaptureTab( StudioRibbonTab tab, string theme, ( string Name, double Width ) size )
        {
            ResizeStudio( studio, size.Width );
            SelectRibbonPage( studio, tab );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            // #675, run 3059. Resizing Compare publishes a reading that can still move the original pane by a pixel.
            if ( tab == StudioRibbonTab.Compare )
            {
                SettleSynchronization( studio );
                studio.UpdateLayout();
            }
            SettlePrintPreview( studio );
            report.Add( studio, "ribbon-" + tab.ToString().ToLowerInvariant() + "-" + theme + "-" + size.Name, "ribbon-tab", theme );
        }

        void CaptureLightTab( StudioRibbonTab tab )
        {
            foreach ( var size in CaptureWidths )
            {
                CaptureTab( tab, "light", size );
            }
        }
    }

    [ AvaloniaFact( DisplayName = "The live StudioWindow renders the ribbon, galleries, appearance and definition editors" ) ]
    public void RibbonSurfaces() => CaptureRibbonSurfaces( null );

    internal void CaptureRibbonSurfaces( GuiCaptureReport? report )
    {
        // #742. The empty session must expose samples and recent items even with Save disabled.
        if ( report is not null )
        {
            var empty = Track( new StudioWindow( ScriptedRuntime() ) );
            empty.Show();
            ResizeStudio( empty, 1440 );
            var menu = OpenBookMenu( empty ).Recent;
            var surface = TopLevel.GetTopLevel( menu )!;
            Frame( surface, "book-menu-empty" );
            KeyStroke( surface, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
            empty.CloseTestSession();
        }

        var studio = OpenDemoDesign();
        ResizeStudio( studio, 1440 );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.SelectParagraph( buffer, 1 );
        var initial = Snapshot( studio.Session.Project.After! );

        foreach ( var ( id, scheme ) in StudioThemes.Choices.Where( choice => choice.Preference != AppearancePreference.System ) )
        {
            Execute( studio, id );
            SelectRibbonPage( studio, StudioRibbonTab.Home );
            Frame( studio, "home-" + scheme.ToString().ToLowerInvariant() );
        }
        Execute( studio, "theme-light" );
        var save = OpenBookMenu( studio ).Save;
        FlyoutFrame( save, "application-menu" );
        KeyStroke( TopLevel.GetTopLevel( save )!, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) );
        var layouts = ( Flyout ) picker.Flyout!;
        layouts.ShowAt( picker );
        Dispatcher.UIThread.RunJobs();
        // #726. Record both destinations, not two copies of the initial task selection.
        var panel = ( Control ) layouts.Content!;
        FlyoutFrame( panel, "workspace-tasks" );
        ShowPickerLayouts( panel );
        FlyoutFrame( panel, "workspace-layouts" );
        layouts.Hide();
        OpenGallery( StudioRibbonTab.Styles, EditWorkspaceText.RibbonStyleGallery, FormattingText.RibbonMoreStyles, "styles-expanded" );
        OpenGallery( StudioRibbonTab.Design, EditWorkspaceText.RibbonBookThemeGallery, FormattingText.RibbonMoreThemes, "design-expanded" );
        OpenGallery( StudioRibbonTab.Design, FormattingText.RibbonColors, FormattingText.RibbonColors, "book-colors" );
        OpenGallery( StudioRibbonTab.View, ShellText.Appearance, UiText.ApplicationTheme, "appearance" );
        DialogFrame( new DialogViewWindow( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) ), "style-editor" );
        DialogFrame( new DialogViewWindow( new DesignDefinitionDialog( BookThemes.Presets[ 0 ], false ) ), "design-editor" );
        var reading = Track( new DialogViewWindow( new ReadingSettingsDialog( new() ) ) );
        reading.Show( studio );
        var choices = reading.GetVisualDescendants().OfType<ComboBox>().Single( box => AutomationProperties.GetName( box ) == DocumentSurfacesText.RibbonReadingStyle );
        choices.SelectedItem = choices.Items.OfType<ViewChoice<ReadingScheme>>().Single( choice => choice.Value == ReadingScheme.Sepia );
        Frame( reading, "reading-settings" );
        var sample = reading.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( "studio-design-paper" ) );
        Assert.True( Equals( sample.Background, reading.FindResource( "Studio.Document.SepiaPaper" ) ) );
        reading.Close();
        SelectRibbonPage( studio, StudioRibbonTab.Proofing );
        Frame( studio, "review" );
        Execute( studio, "two-way" );
        SelectRibbonPage( studio, StudioRibbonTab.Compare );
        Frame( studio, "compare-two-way" );
        Execute( studio, "three-way" );
        // #239 and #647. The capture from 4bbc4b5e must show the position for this layout.
        // A dispatcher pass alone can still show the previous two-way status while the map loads.
        Settle( studio );
        var pdf = UiText.Format( NavigationText.PhysicalPdfIndex, studio.Session.Project.PdfPage, studio.PdfPages.Scan.PageCount );
        Assert.Contains( pdf, studio.PositionStatus.Text, StringComparison.Ordinal );
        Frame( studio, "compare-three-way" );
        Assert.True( Preserved( studio.Session.Project.After!, initial ) );
        return;

        void Frame( TopLevel surface, string name )
        {
            Dispatcher.UIThread.RunJobs();
            surface.UpdateLayout();
            report?.Add( surface, name, surface is StudioWindow ? "workspace" : "popup-or-dialog", StudioAppearance.Current.ToString().ToLowerInvariant() );
        }

        void FlyoutFrame( Control content, string name )
        {
            var top = TopLevel.GetTopLevel( content ) ?? throw new InvalidOperationException( "Detached popup " + name );
            Frame( studio, name );
            if ( top != studio )
            {
                Frame( top, name + "-popup" );
            }
        }

        void OpenGallery( StudioRibbonTab tab, string groupName, string title, string name )
        {
            var group = OpenRibbonGroup( SelectRibbonPage( studio, tab ), groupName );
            var trigger = group.GetVisualDescendants().OfType<Button>()
                .First( button => AutomationProperties.GetName( button ) == title && ( button.Flyout ?? button.Tag ) is Flyout );
            // A card gallery opens over its strip from its own button; the other galleries are button flyouts.
            var menu = ( Flyout ) ( trigger.Flyout ?? trigger.Tag )!;
            if ( trigger.Flyout is null )
            {
                trigger.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            }
            else
            {
                menu.ShowAt( trigger );
            }
            Dispatcher.UIThread.RunJobs();
            FlyoutFrame( ( Control ) menu.Content!, name );
            menu.Hide();
        }

        void DialogFrame( Window dialog, string name )
        {
            Track( dialog ).Show( studio );
            Frame( dialog, name );
            dialog.Close();
        }
    }
}
