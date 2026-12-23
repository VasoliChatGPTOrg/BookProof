using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Reading.Localization;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.UI.Themes;
using Vipl.BookProof.View.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Reading.Tests;

public sealed partial class ReadingSuite
{
    // #439 ("brush presets/custom color/width"; "restart"). The choices belong to the reader, so they are kept beside the reading settings and not in the project.
    [ Fact( DisplayName = "A color or a width belongs to the drawing tool in use and is there after a restart" ) ]
    public async Task SavedInkBrushes()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-ink" );
        try
        {
            var path = Path.Combine( directory.FullName, "ink.json" );
            InkBrushStore store = new( path );
            var tool = InkTool.Pen;
            var changes = 0;
            List<string> reports = [];
            InkBrushCommands commands = new( store, () => tool, () => changes ++, reports.Add );
            var router = ReadingRouter();
            List<( InkBrushes Brushes, InkTool Tool )> asked = [];
            InkBrushes? answer = null;
            commands.Register( router,
                ( brushes, asking ) =>
                {
                    asked.Add( ( brushes, asking ) );
                    return Task.FromResult( answer );
                },
                () => null );
            Assert.True( await router.ExecuteAsync( "ink-color:green" ) is null && commands.Current == new InkBrush( "#8DCBAA", 2 ) );
            tool = InkTool.Marker;
            commands.Choose( commands.Current with
            {
                Width = 20
            } );
            InkBrushes expected = new()
            {
                Pen = new( "#8DCBAA", 2 ),
                Marker = new( "#FFD54F", 20 )
            };
            Assert.True( store.Current == expected && changes == 2 );
            Assert.True( await router.ExecuteAsync( InkBrushCommands.Settings ) is null && store.Current == expected && changes == 2, "Cancel changed a brush" );
            answer = expected.With( InkTool.Pencil, new( "#123456", 3 ) );
            Assert.True( await router.ExecuteAsync( InkBrushCommands.Settings ) is null && store.Current == answer && changes == 3 );
            Assert.Equal( [ ( expected, InkTool.Marker ), ( expected, InkTool.Marker ) ], asked );
            Assert.Equal( answer, new InkBrushStore( path ).Current );

            // A damaged or impossible file gives the first brushes, and a place that cannot be written says so and changes nothing.
            await File.WriteAllTextAsync( path, "{\"Pen\":{\"Color\":\"red\",\"Width\":2}}", TestContext.Current.CancellationToken );
            Assert.Equal( new(), new InkBrushStore( path ).Current );
            InkBrushStore blocked = new( Path.Combine( path, "ink.json" ) );
            new InkBrushCommands( blocked, () => tool, () => changes ++, reports.Add ).Choose( new( "#123456", 3 ) );
            Assert.True( blocked.Current == new InkBrushes() && changes == 4 && reports is [ var report ] && report == ReadingText.InkBrushNotSaved, "The fields do not go back to the brush that stays" );
        }
        finally
        {
            directory.Delete( true );
        }
    }

    // #439. The approved V17 dialog "Pen and marker" (docs/design/workspaces-v17/BookProof-v17.html) sets the instrument, its color and its thickness.
    [ AvaloniaFact( DisplayName = "The ink settings change every tool on its own, refuse an unusable color and return nothing until they are saved" ) ]
    public void InkBrushSettings()
    {
        object? result = null;
        using InkBrushDialog dialog = new( new(), InkTool.Pencil );
        dialog.CloseRequested += answer => result = answer;
        var window = ViewTestHost.Show( dialog, dialog.Names );
        var ( instrument, color, width, save ) = ( Find<ComboBox>( "InkInstrument" ), Find<TextBox>( "InkColor" ), Find<NumericUpDown>( "InkWidth" ), Find<Button>( "InkSave" ) );
        Assert.True( instrument.SelectedIndex == 1 && color.Text == "#777777" && width.Value == 1.5m );
        Assert.Equal( [ ReadingText.InkInstrument, ReadingText.InkColorCode, ReadingText.InkWidth ],
            dialog.GetLogicalDescendants().OfType<TextBlock>().Where( caption => caption.Classes.Contains( StudioClasses.Muted ) ).Select( caption => caption.Text ) );
        Type( "#12345" );
        Assert.False( save.IsEnabled );
        Type( " #123456 " );
        width.Value = 4;
        Assert.True( save.IsEnabled );
        instrument.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.True( color.Text == "#FFD54F" && width.Value == 14 );
        Press( Find<Button>( "ink-color:blue" ) );
        Assert.Equal( "#83B4FF", color.Text );
        instrument.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.True( color.Text == "#123456" && width.Value == 4 && result is null );
        Press( save );
        Assert.Equal( new InkBrushes
        {
            Pencil = new( "#123456", 4 ),
            Marker = new( "#83B4FF", 14 )
        }, result );
        window.Close();
        return;

        T Find<T>( string name ) where T : Control => dialog.Names.Find<T>( name ) ?? throw new InvalidOperationException( name );

        void Type( string text )
        {
            color.Text = text;
            Dispatcher.UIThread.RunJobs();
        }

        static void Press( Button button )
        {
            button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
        }
    }

    // #439 ("orphaned strokes explicitly"; "A list of orphaned strokes with a way to remove them"; "undo/erase by stroke").
    [ AvaloniaFact( DisplayName = "The list of marks has a row for the ink of every block, says at once when its text is lost, and removes it as one Undo step" ) ]
    public async Task ListsInkByBlock()
    {
        var session = await Open();
        using SessionScope<EditingSession> scope = new( Factory, session );
        var buffer = session.Open( Revision, End );
        var first = session.Open( Revision, Start );
        Draw( first, "<p>Opening words</p>" );
        Draw( buffer, $"<p>{Passage}</p>" );
        Draw( buffer, $"<p>{Passage}</p>" );
        ListHost host = new( session, scope, buffer );
        ReadingTools tools = new( host );
        var router = ReadingRouter();
        tools.RegisterCommands( router, key => key );
        var panel = Services.GetServices<PanelDefinition>().OfType<PanelDefinition<ReadingTools, Control>>().Single( definition => definition.Id == "annotations" ).Create( tools );
        var window = ViewTestHost.Show( panel.Content, host.Names );
        var list = host.Names.Find<ListBox>( "StudioAnnotations" )!;
        Assert.Equal( [ $"Ink (1) · Opening words · {Start}", $"Ink (2) · {Passage} · {End}" ], Rows() );
        list.SelectedIndex = 1;
        Assert.True( router.Unavailable( AnnotationCommands.Go ) is null && router.Unavailable( AnnotationCommands.Remove ) is null && router.Unavailable( AnnotationCommands.Edit ) is not null );
        Assert.True( await router.ExecuteAsync( AnnotationCommands.Go ) is null );
        Assert.Equal( OffsetOf( buffer.Draft, $"<p>{Passage}</p>" ), Assert.Single( host.Opened ).SourceOffset );

        // Typing before the text only moves it, and typing in it loses the ink. The list says so without being opened anew, and only when a row changes.
        var shown = list.ItemsSource;
        session.UpdateDraft( first, first.Draft.Replace( "words</p>", "words</p><p>More</p>", StringComparison.Ordinal ) );
        panel.Refresh( session.Workspace );
        Assert.Same( shown, list.ItemsSource );
        var draft = buffer.Draft;
        session.UpdateDraft( buffer, draft.Replace( Passage, "Something else", StringComparison.Ordinal ) );
        panel.Refresh( session.Workspace );
        Assert.True( Rows() is [ _, var lost ] && lost == $"Ink (2) · {Passage} · {End} · {ReadingText.BookmarkMissing}" && list.SelectedIndex == 1,
            string.Join( "; ", Rows() ) );
        Assert.True( await router.ExecuteAsync( AnnotationCommands.Go ) is null && host.Opened.Count == 1 && host.Reports[ ^ 1 ].Contains( Passage, StringComparison.Ordinal ) );
        var history = session.HistoryCount;
        Assert.True( await router.ExecuteAsync( AnnotationCommands.Remove ) is null );
        Assert.True( session.Workspace.Ink.Length == 1 && session.HistoryCount == history + 1 && Rows().Length == 1 );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        panel.Refresh( session.Workspace );
        Assert.True( session.Workspace.Ink.Length == 3 && Rows().Length == 2, "Undo did not bring all the ink of the block back" );

        host.Names.Find<TextBox>( "StudioAnnotationFilter" )!.Text = "OPENING";
        Dispatcher.UIThread.RunJobs();
        Assert.True( Rows() is [ var found ] && found.Contains( "Opening words", StringComparison.Ordinal ) );
        window.Close();
        return;

        string[] Rows() => [ .. list.Items.Select( row => row!.ToString()! ) ];

        void Draw( SourceBuffer source, string block )
        {
            var start = OffsetOf( source.Draft, block );
            var stroke = ReadingInk.Create( InkTool.Pen,
                "#1A73E8",
                2,
                Revision,
                source.Path,
                source.Draft,
                start,
                start + block.Length,
                [ new( .1, .9 ), new( .9, .9 ) ],
                null );
            session.ChangeInk( session.Workspace.Ink, session.Workspace.Ink.Add( stroke ) );
        }
    }

    /// <summary>A reader with the list of marks beside the text.</summary>
    private sealed class ListHost( EditingSession session, SessionScope<EditingSession> scope, SourceBuffer buffer ) : ReaderHost( session, scope, new( buffer, buffer.Draft, 0, 0 ) )
    {
        public override NameScope Names { get; } = new();

        public List<DocumentLocation> Opened { get; } = [];

        public List<string> Reports { get; } = [];

        public override Button Command( string id, string caption, string icon ) => new()
        {
            Content = caption
        };

        public override Control InkTools() => new Panel();

        public override void ShowStatus( string message )
        {
            base.ShowStatus( message );
            Reports.Add( message );
        }

        public override Task<bool> RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool> current )
        {
            Opened.Add( location );
            return Task.FromResult( current() );
        }
    }
}
