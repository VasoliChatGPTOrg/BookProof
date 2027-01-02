using System.Collections.Immutable;
using AngleSharp.Dom;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.Projection;
using Vipl.BookProof.TextComparison;
using Xunit;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

// #739 ("Insert, split and delete paragraphs while scrolling. Update matches, counts and linked positions after a typing pause without manual refresh.
// Preserve caret and anchor."): between two pauses the page shows drafts that the comparison does not have yet.
public sealed partial class DocumentSurfacesSuite
{
    private const string ComparedBefore = "<p>First old words.</p><p>Second passage.</p><p>Third old words.</p>";

    private static async Task<Comparison> CompareChapters( string before, string after )
    {
        var original = await ChapterBook( ( InkPage.Path, before ) );
        var revision = await ChapterBook( ( InkPage.Path, after ) );
        return ComparisonEngine.Compare( original, revision, new(), TestContext.Current.CancellationToken );
    }

    /// <summary>The compared texts of a revision whose draft replaces one passage that the comparison knows.</summary>
    private static async Task<( Comparison Comparison, ComparedText Compared, DesignDocument Draft )> DraftOfRevision( string from = "", string to = "" )
    {
        var comparison = await CompareChapters( ComparedBefore, ComparedBefore.Replace( "old", "new", StringComparison.Ordinal ) );
        var source = comparison.After.Book.GetDocumentSource( InkPage.Path );
        return ( comparison, new( comparison, BookSide.Revision, true ), new( from.Length == 0 ? source : source.Replace( from, to, StringComparison.Ordinal ), null, InkPage.Path ) );
    }

    [ Theory( DisplayName = "Paragraphs around one that was inserted, split, removed or rewritten keep their places in the compared text" ) ]
    [ InlineData( "<p>Second passage.</p>", "<p>Second passage.</p><p>Inserted.</p>", new[] { "First new words.", "Second passage.", "Third new words." } ) ]
    [ InlineData( "<p>Second passage.</p>", "<p>Second </p><p>passage.</p>", new[] { "First new words.", "Third new words." } ) ]
    [ InlineData( "<p>Second passage.</p>", "", new[] { "First new words.", "Third new words." } ) ]
    [ InlineData( "First new words.", "First newer words.", new[] { "Second passage.", "Third new words." } ) ]
    public async Task DraftKeepsComparedPlaces( string from, string to, string[] placed )
    {
        var ( comparison, compared, draft ) = await DraftOfRevision( from, to );
        using var model = draft;
        var places = compared.PlacesIn( InkPage.Path, model )!;
        Assert.Equal( placed, model.Blocks.SelectMany( block => block.Descendants<IText>() ).Where( places.ContainsKey ).Select( text => text.Data ) );
        Assert.All( placed,
            text => Assert.Equal( comparison.After.Text.IndexOf( text, StringComparison.Ordinal ), ComparedText.StartOf( places.Keys.Single( node => node.Data == text ), places ) ) );

        Assert.Equal( placed.Where( text => text.Contains( "new", StringComparison.Ordinal ) ).Select( _ => "new" ),
            model.Blocks.SelectMany( block => Marked( compared, block, places ) ) );
    }

    [ Fact( DisplayName = "A text that the reader edits loses its marks until the next comparison, and hidden differences have none" ) ]
    public async Task EditedTextLosesItsPlace()
    {
        var ( comparison, compared, model ) = await DraftOfRevision();
        using var shown = model;
        var places = compared.PlacesIn( InkPage.Path, model )!;
        var block = model.Blocks[ 0 ];
        Assert.Equal( [ "new" ], Marked( compared, block, places ) );
        model.ReplaceEditingText( block, "A First new words." );
        Assert.Empty( Marked( compared, block, places ) );

        var hidden = new ComparedText( comparison, BookSide.Revision, false );
        Assert.True( !hidden.HasDifferences && hidden.Gaps.IsEmpty );
        Assert.Empty( Marked( hidden, model.Blocks[ 2 ], places ) );
    }

    private static IEnumerable<string> Marked( ComparedText compared, IElement block, IReadOnlyDictionary<IText, TextSegment> places ) =>
        block.Descendants<IText>().SelectMany( text => compared.PartsOf( text, places ) ).Where( part => part.Changed ).Select( part => part.Text );

    [ AvaloniaFact( DisplayName = "Another comparison changes the marks and gaps of a page without replacing a paragraph or its selection" ) ]
    public async Task PageShowsAnotherComparison()
    {
        var first = await CompareChapters( ComparedBefore, ComparedBefore.Replace( "First old", "First new", StringComparison.Ordinal ) );
        var second = await CompareChapters( ComparedBefore + "<p>A passage that the revision lacks.</p>", ComparedBefore.Replace( "Third old", "Third new", StringComparison.Ordinal ) );
        using InkPage page = new( $"\n{ComparedBefore.Replace( "First old", "First new", StringComparison.Ordinal )}\n", comparison: first );
        var ( flow, model ) = ( page.Flow, page.Document.Model );
        var displays = Displays();
        Assert.Equal( [ "new", "", "" ], displays.Select( Marked ) );
        Assert.Empty( flow.ComparisonGaps );
        ( displays[ 1 ].SelectionStart, displays[ 1 ].SelectionEnd, displays[ 2 ].SelectionStart, displays[ 2 ].SelectionEnd ) = ( 1, 4, 2, 7 );
        var untouched = displays[ 1 ].Inlines!.ToImmutableArray();

        // The draft of the page got the words of the second comparison meanwhile.
        model.ReplaceEditingText( model.Blocks[ 0 ], "First old words." );
        model.ReplaceEditingText( model.Blocks[ 2 ], "Third new words." );
        page.Pages.Compare( second );
        Assert.Equal( [ "", "", "new" ], displays.Select( Marked ) );
        Assert.Equal( displays, Displays() );
        Assert.Equal( 1, Assert.Single( flow.ComparisonGaps ).Gap.Passages );
        Assert.Equal( ( 1, 4, 2, 7 ), ( displays[ 1 ].SelectionStart, displays[ 1 ].SelectionEnd, displays[ 2 ].SelectionStart, displays[ 2 ].SelectionEnd ) );
        Assert.True( untouched.SequenceEqual( displays[ 1 ].Inlines! ), "A paragraph with the same marks was filled again" );

        page.Pages.Compare( null );
        Assert.True( flow.ComparisonGaps.Count == 0 && displays.All( display => Marked( display ).Length == 0 ) );
        return;

        SelectableTextBlock[] Displays() => [ .. Enumerable.Range( 0, 3 ).Select( page.Block ) ];

        static string Marked( SelectableTextBlock display ) => string.Concat( display.Inlines!.OfType<Run>().Where( run => run.Background is not null ).Select( run => run.Text ) );
    }
}
