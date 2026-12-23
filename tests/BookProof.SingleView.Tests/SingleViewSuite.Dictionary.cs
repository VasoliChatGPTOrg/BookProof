#if !BOOKPROOF_WITHOUT_LEXICON
using Avalonia.Input;
using Vipl.BookProof.App;
using Vipl.BookProof.Core;
using Vipl.BookProof.Lexicon;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.View.TestFixtures;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;

namespace Vipl.BookProof.SingleView.Tests;

// Issue #440 ("click/tap word"; "anchored popup keyboard/touch") at the form factors of #573: a finger looks a word of the text up and types another one, and the
// popup keeps to the part of the view that the reader sees.
internal sealed partial class SingleViewSuite
{
    internal void WordByTouch( string name, int width, int height, int keyboard )
    {
        TouchTest( width,
            height,
            true,
            ( view, host, studio ) =>
    {
        AddReadersDictionary( studio );
        Await( studio.ExecuteAsync( "workspace-reading" ) );
        Await( studio.WhenIdleAsync() );
        Settle( view );
        var design = studio.Views[ BookSide.Revision ].DesignScroll!;
        var paragraph = Paragraph( design, "A small editorial test" );
        Tap( view, PointIn( view, paragraph.Display, "editorial" ) );
        Await( studio.WhenIdleAsync() );
        Settle( view );
        var popup = Popup();
        var word = Part<TextBox>( "Word" );
        Assert.True( word.Text == "editorial" && !paragraph.Editor.IsVisible && !AsksForKeyboard( ( InputElement ) Focused( view )! ), "A tap did not only look its word up" );
        CheckPopup( height );
        report?.Add( view, "single-view-" + name + "-dictionary", "single-view", "light" );

        Tap( view, word.TranslatePoint( new( word.Bounds.Width / 2, word.Bounds.Height / 2 ), view )!.Value );
        Assert.True( ReferenceEquals( Focused( view ), word ) && AsksForKeyboard( word ), "A tap on the word does not open the keyboard" );
        ShowKeyboard( view, host, keyboard );
        Assert.Same( popup, Popup() );
        CheckPopup( height - keyboard );
        report?.Add( view, "single-view-" + name + "-dictionary-typing", "single-view", "light" );
        word.SelectAll();
        view.KeyTextInput( "test" );
        view.KeyPress( Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        Settle( view );
        Assert.Contains( Part<StackPanel>( "Articles" ).GetVisualDescendants().OfType<SelectableTextBlock>(), article => article.Text == "a check of something" );
        CheckPopup( height - keyboard );
        ShowKeyboard( view, host, 0 );
        CheckPopup( height );

        // The page under the popup scrolls as always, which takes the word away from it.
        Slide( view, design.TranslatePoint( new( design.Bounds.Width / 2, design.Bounds.Height - 20 ), view )!.Value, new( 0, - 60 ), FastMoves );
        Assert.True( studio.BesideText.View is null && design.Offset.Y > 0, "Scrolling the text left the popup without its word" );
        return;

        DictionaryPopupView Popup() => ( DictionaryPopupView ) studio.BesideText.View!;

        T Part<T>( string part ) where T : Control => Popup().Names.Find<T>( "DictionaryPopup" + part )!;

        void CheckPopup( double bottom )
        {
            var shown = OnScreen( Popup() );
            Assert.True( new Rect( 0, 0, width, bottom ).Contains( shown ), "The popup stands at " + shown + " in a view of " + width + " to " + bottom );
            CheckReport( view );
            CheckTargets( Popup() );
        }
    } );
    }

    private static void AddReadersDictionary( StudioWindow studio )
    {
        var folder = Directory.CreateDirectory( Path.Combine( Environment.GetEnvironmentVariable( "XDG_DATA_HOME" )!, "dictionaries" ) ).FullName;
        var file = DictionaryFiles.Write( folder, "english", ( "editorial", "an article that gives the opinion of a newspaper" ), ( "editorial", "of the work of an editor" ), ( "test", "a check of something" ) );
        Await( studio.ContentCommands.OfType<DictionaryLookupCommand>().Single().Library.AddAsync( file, "en", CancellationToken.None ) );
    }

    private static void Await( Task? pending )
    {
        Wait( () => pending );
        pending?.GetAwaiter().GetResult();
    }
}
#endif
