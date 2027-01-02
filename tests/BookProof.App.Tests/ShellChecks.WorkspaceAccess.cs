using Avalonia.Automation.Peers;
using Avalonia.Platform;
using SourceTextArea = AvaloniaEdit.Editing.TextArea;

namespace Vipl.BookProof.App.Tests;

// Issue #763 ("Exercise all 12 workspaces with keyboard and Narrator. Test 900 px and wide windows at 100%, 125%, 150% and 200% Windows scaling. Include
// Serbian Latin and Cyrillic, long strings, RTL and high contrast"). EveryWorkspaceFitsAtEveryWidth looks at the same workspaces for controls that are cut off.
public sealed partial class ShellChecks
{
    // Narrator, NVDA and VoiceOver say what the automation peer of the focused control tells them. TabReachesRibbonWithWindowChrome walks the Edit workspace
    // in English; a pane that only another workspace opens was never asked for its name.
    [ AvaloniaTheory( DisplayName = "Tab goes around every one of the twelve workspaces at 900 and 1680 pixels, and each stop is on the screen and has a name for the screen reader" ) ]
    [ InlineData( null, AppearancePreference.Light, true ) ]
    [ InlineData( "interface-language-serbian", AppearancePreference.Light, false ) ]
    [ InlineData( "interface-language-serbian-cyrillic", AppearancePreference.Dark, false ) ]
    [ InlineData( "Tamil", AppearancePreference.WarmLight, false ) ]
    [ InlineData( "Modern Hebrew", AppearancePreference.Dark, true ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void EveryWorkspaceSpeaksFromTheKeyboard( string? language, AppearancePreference theme, bool contrast ) => WithInterfaceLanguageRestored( () =>
    {
        var studio = OpenDemoDesign();
        if ( language is not null )
        {
            studio = language.StartsWith( "interface-", StringComparison.Ordinal ) ? HandOver( studio, language ) : ChooseLanguage( studio, language );
        }
        StudioAppearance.Show( theme, contrast ? HighContrastPlatform( theme is AppearancePreference.Dark ? PlatformThemeVariant.Dark : PlatformThemeVariant.Light ) : null );
        Assert.Equal( contrast, StudioThemes.IsHighContrast( studio.ActualThemeVariant ) );
        var ( original, revision ) = SnapshotBooks( studio );
        var history = studio.Session.HistoryCount;
        List<string> faults = [];
        foreach ( var ( index, kind ) in Enum.GetValues<WorkspaceKind>().Index() )
        {
            studio.SetRenderScaling( WorkspaceScales[ index % WorkspaceScales.Length ] );
            Execute( studio, WorkspaceCommand( kind ) );
            foreach ( var width in new[] { CompactRibbon, WideRibbon } )
            {
                ResizeStudio( studio, width );
                Settle( studio );
                faults.AddRange( Walk( studio ).Select( fault => $"{kind} at {width}: {fault}" ) );
            }
        }
        Assert.True( faults.Count == 0, $"{faults.Count} faults: " + string.Join( '\n', faults.Take( 60 ) ) );
        Assert.True( Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ) && studio.Session.HistoryCount == history,
            "Walking through the workspaces changed a book or the history" );
        studio.CloseTestSession();
        StudioAppearance.Show( AppearancePreference.Light );
    } );

    // A comparison, a check or the structure is read again after a typing pause, while the reader may have gone on to a list. The walk above lost the
    // focus when that fell between two strokes. DockedPaneTests.KeepsTheKeyboard checks the rules; this check looks at the lists that the workspaces show.
    [ AvaloniaFact( DisplayName = "A list that a workspace fills again after an edit keeps the keyboard" ) ]
    public void ListsKeepTheKeyboardAfterAnEdit()
    {
        var studio = OpenDemoDesign();
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        List<string> faults = [];
        HashSet<string> filled = [];
        foreach ( var kind in Enum.GetValues<WorkspaceKind>() )
        {
            Execute( studio, WorkspaceCommand( kind ) );
            Settle( studio );
            var lists = studio.GetVisualDescendants().OfType<ListBox>().Where( list => list is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, Name: not null } );
            foreach ( var list in lists.DistinctBy( list => list.Name ).ToArray() )
            {
                if ( list.ContainerFromIndex( 0 ) is not { } row || !row.Focus( NavigationMethod.Tab ) )
                    continue;
                studio.Session.UpdateDraft( buffer, buffer.Modified ? source : source.Replace( "1790", "1791", StringComparison.Ordinal ) );
                Settle( studio );
                if ( !ReferenceEquals( list.ContainerFromIndex( 0 ), row ) )
                {
                    filled.Add( list.Name! );
                }
                if ( !list.IsKeyboardFocusWithin )
                {
                    faults.Add( $"{kind}: {list.Name} lost the focus to {studio.FocusManager.GetFocusedElement()?.GetType().Name ?? "nothing"}" );
                }
            }
        }
        Assert.True( faults.Count == 0, string.Join( '\n', faults ) );
        Assert.Superset( new HashSet<string> { "StudioChanges", "StudioProblems", "StudioStructureBlocks" }, filled );
        studio.CloseTestSession();
    }

    /// <summary>Goes once around the window with Tab and says which stops a person cannot see or hear.</summary>
    private static IEnumerable<string> Walk( StudioWindow studio )
    {
        HashSet<string> faults = [];
        HashSet<Control> visited = [];
        Find<Button>( studio, "StudioApplicationMenu" ).Focus( NavigationMethod.Tab );
        var first = studio.FocusManager.GetFocusedElement();
        var last = "";
        for ( var stop = 0; stop < MaximumTabStops; stop ++ )
        {
            if ( studio.FocusManager.GetFocusedElement() is not Control control )
                return [ .. faults, "the focus is lost after " + last ];
            var name = last = $"{control.GetType().Name} {control.Name ?? control.Tag}".TrimEnd();
            if ( visited.Add( control ) )
            {
                var speaker = ControlAutomationPeer.CreatePeerForElement( control );
                if ( !speaker.IsControlElement() || string.IsNullOrWhiteSpace( speaker.GetName() ) )
                {
                    faults.Add( "says nothing: " + name );
                }
                var shown = ShownBounds( studio, control ).Intersect( new( studio.Bounds.Size ) );
                if ( shown.Width < 1 || shown.Height < 1 )
                {
                    faults.Add( "is not on the screen: " + name );
                }
            }
            var editing = control is TextBox { AcceptsTab: true } || control.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any();
            KeyStroke( studio, Key.Tab, editing ? RawInputModifiers.Control : RawInputModifiers.None, PhysicalKey.Tab, null );
            if ( ReferenceEquals( studio.FocusManager.GetFocusedElement(), first ) )
                return faults;
        }
        return [ .. faults, $"Tab did not come back within {MaximumTabStops} stops" ];
    }
}
