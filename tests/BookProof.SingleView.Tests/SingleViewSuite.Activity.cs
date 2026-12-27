using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using Vipl.BookProof.App;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentSurfaces;
using BookProofApp = Vipl.BookProof.App.App;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    internal void NewActivityWithCode()
    {
        const string draft = "<p>A draft without an end";
        var create = BookProofApp.RetainedSingleView();
        var ( first, host, studio ) = Open( 390, 844, true, create );
        Await( studio.ExecuteAsync( "view-code" ) );
        var saved = Editor().Text;
        var start = saved.IndexOf( "<p", StringComparison.Ordinal );
        Editor().CaretOffset = start;
        Type( Editor().TextArea, draft );
        Await( studio.WhenIdleAsync() );
        Assert.Equal( saved.Insert( start, draft ), Editor().Text );
        var light = Colors( ThemeVariant.Light );
        Assert.NotSame( light, Colors( ThemeVariant.Dark ) );

        var second = Renew( first, studio, create );
        Assert.Same( host, second.Content );
        Assert.Same( studio, host.Workspace );
        Assert.Same( light, Editor().SyntaxHighlighting );
        Assert.True( Editor() is { IsEffectivelyVisible: true, Bounds: { Width: > 0, Height: > 0 } }, "The editor is not shown in the new activity" );
        Assert.Equal( ( saved.Insert( start, draft ), start + draft.Length ), ( Editor().Text, Editor().CaretOffset ) );
        Editor().TextArea.Focus();
        Assert.True( Editor().TextArea.IsFocused, "The editor takes no keyboard in the new activity" );
        Type( Editor().TextArea, "!" );
        Await( studio.WhenIdleAsync() );
        Assert.Equal( saved.Insert( start, draft + "!" ), Editor().Text );
        // The first step takes back what was typed in this activity, the second what was typed in the old one.
        Await( studio.ExecuteAsync( "undo" ) );
        Await( studio.ExecuteAsync( "undo" ) );
        Assert.Equal( saved, Editor().Text );
        report?.Add( second, "single-view-new-activity", "single-view", "light" );

        // A view that is still shown stays where it is.
        Assert.NotSame( host, create() );
        second.Close();
        return;

        TextEditor Editor() => studio.Views[ BookSide.Revision ].Editors.Values.First();

        // The theme of the system can change between the two activities too.
        IHighlightingDefinition Colors( ThemeVariant theme )
        {
            first.RequestedThemeVariant = theme;
            Settle( first );
            return Editor().SyntaxHighlighting;
        }
    }

    internal void NewActivityWithDesign()
    {
        var create = BookProofApp.RetainedSingleView();
        var ( first, _, studio ) = Open( 390, 844, true, create );
        LoadSections( studio );
        Await( studio.ExecuteAsync( "view-design" ) );
        Settle( first );
        Design().Offset = new( 0, Design().Extent.Height / 2 );
        Settle( first );
        Await( studio.WhenSettledAsync() );
        var ( read, screen ) = ( Design().Offset.Y, Design().Viewport.Height );
        Assert.True( read > 3 * screen && Visible( first ) > 0, $"The book stands at {read} of {Design().Extent.Height}" );

        var second = Renew( first, studio, create );
        Assert.InRange( Design().Offset.Y, read - screen / 2, read + screen / 2 );
        Assert.True( Visible( second ) > 0, "The new activity shows no paragraph" );
        Edit( second, "after" );
        report?.Add( second, "single-view-new-activity-design", "single-view", "light" );
        second.Close();
        return;

        ScrollViewer Design() => studio.Views[ BookSide.Revision ].DesignScroll!;

        // A long book lays its paragraphs out only while they are near the screen.
        int Visible( Avalonia.Controls.Window view ) => view.GetVisualDescendants().OfType<EditableDesignParagraph>()
            .Count( paragraph => paragraph.TranslatePoint( default, Design() ) is { Y: >= 0 } point && point.Y < Design().Viewport.Height );

        void Edit( Avalonia.Controls.Window view, string typed )
        {
            var paragraph = view.GetVisualDescendants().OfType<EditableDesignParagraph>().First( item => item.IsEffectivelyVisible );
            paragraph.OpenEditor( 0, 0 );
            Settle( view );
            Type( paragraph.Editor, typed );
            Await( studio.WhenIdleAsync() );
            Assert.Contains( typed, studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft, StringComparison.Ordinal );
        }
    }

    internal void LeavesTheScreen()
    {
        const string draft = "Typed just before the call";
        var ( view, _, studio ) = Open( 390, 844, true );
        Await( studio.ExecuteAsync( "view-code" ) );
        var ( path, editor ) = studio.Views[ BookSide.Revision ].Editors.First();
        editor.CaretOffset = editor.Text.IndexOf( "<p", StringComparison.Ordinal );
        Type( editor.TextArea, "<p>" + draft );
        Await( studio.WhenIdleAsync() );
        Assert.Empty( Versions() );

        List<Task> kept = [];
        var keepRunning = BookProofApp.KeepRunning;
        BookProofApp.KeepRunning = kept.Add;
        try
        {
            BookProofApp.KeepWork( null, new( ActivationKind.File ) );
            Assert.Empty( kept );
            // #518, run 52107945868. The system ends the largest application in the background first, so the unused memory goes back to it.
            var collection = GC.GetGCMemoryInfo( GCKind.FullBlocking ).Index;
            BookProofApp.KeepWork( null, new( ActivationKind.Background ) );
            Await( Assert.Single( kept ) );
            Assert.True( GC.GetGCMemoryInfo( GCKind.FullBlocking ).Index > collection );
        }
        finally
        {
            BookProofApp.KeepRunning = keepRunning;
        }

        var drafts = File.ReadAllText( Assert.Single( Versions() ) );
        Assert.Contains( draft, drafts, StringComparison.Ordinal );
        Assert.Contains( path, drafts, StringComparison.Ordinal );
        view.Close();
        return;

        string[] Versions() => Directory.Exists( studio.RecoveryDirectory ) ? Directory.GetFiles( studio.RecoveryDirectory, "drafts.json", SearchOption.AllDirectories ) : [];
    }

    /// <summary>The order of Android: the application leaves the screen, the old activity gives its view up and ends, and then the new one is created.</summary>
    private static Avalonia.Controls.Window Renew( Avalonia.Controls.Window first, StudioWindow studio, Func<SingleViewHost> create )
    {
        Await( studio.KeepWorkAsync() );
        first.Content = null;
        first.Close();
        var second = new Avalonia.Controls.Window
        {
            Width = first.Width,
            Height = first.Height,
            RequestedThemeVariant = ThemeVariant.Light,
            Content = create()
        };
        second.Show();
        Settle( second );
        Await( studio.WhenSettledAsync() );
        Settle( second );
        return second;
    }

    private static void Type( InputElement target, string text )
    {
        target.Focus();
        target.RaiseEvent( new TextInputEventArgs
        {
            RoutedEvent = InputElement.TextInputEvent,
            Source = target,
            Text = text
        } );
    }
}
