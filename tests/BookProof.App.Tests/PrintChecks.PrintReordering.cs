using PeachDrawing.PDF;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #758 ("Preview generated headers and contents after reordering chapters. Cancel without mutation. Apply to print output only. Reject invalid ranges and verify page order in the
    // generated file"): the print follows the order of the chapters, and nothing that is done to it reaches the book.
    [ AvaloniaFact( DisplayName = "The print follows reordered chapters in its contents, headers and pages, and a cancelled or refused export leaves the book and the file" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void PrintFollowsReorderedChapters()
    {
        var studio = OpenRevision( TwoChapterBook( Chapter( "Opening" ), Chapter( "Closing" ) ) );
        ResizeStudio( studio, 1440 );
        StatePrint( studio,
            ( "header", PrintSettingValue.Of( "chapter-title" ) ),
            ( "tocPlacement", PrintSettingValue.Of( "beginning" ) ),
            ( "tocMode", PrintSettingValue.Of( "generate-from-headings" ) ) );
        var draft = DraftBefore( studio, "Opening 1:", "Drafted " );
        Execute( studio, "workspace-print" );
        CheckOrder( "Opening", "Closing" );

        Execute( studio, "workspace-edit" );
        SelectRevisionFile( Find<TreeView>( studio, "StudioBookTree" ), "second.xhtml" );
        Execute( studio, "file-move-up" );
        Assert.Equal( [ "second.xhtml", "book.xhtml" ], studio.Session.Project.After!.Documents.Select( document => document.Path ) );
        var reordered = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-print" );
        CheckOrder( "Closing", "Opening" );
        studio.UpdateLayout();
        Pump( studio.PrintPreview.ImagesTask );
        SaveCapture( studio, "win19-758-reordered-chapters.png" );

        var print = studio.PrintPreview.Artifacts!;
        var pdf = Path.Combine( TempDirectory, "print-reordered.pdf" );
        string? chosen = null;
        studio.Files.SavePath = ( _, _ ) => Task.FromResult( chosen );
        Execute( studio, "print-export-pdf" );
        Assert.False( File.Exists( pdf ) );
        chosen = pdf;
        string[] unusable = [ "3-1", "one", "400-" ];
        foreach ( var refused in unusable )
        {
            StateRange( refused );
            Execute( studio, "print-export-pdf" );
            Pump( studio.WhenIdleAsync() );
            Assert.False( File.Exists( pdf ), $"The pages \"{refused}\" were written" );
            Assert.Contains( refused, studio.GlobalStatus.Text, StringComparison.Ordinal );
        }

        StateRange( "3, 1-2" );
        Execute( studio, "print-export-pdf" );
        Pump( studio.WhenIdleAsync() );
        Assert.Equal( TextsOf( print.PagesPdf.AsSpan() ).Take( 3 ), TextsOf( File.ReadAllBytes( pdf ) ) );
        Assert.True( DraftAndBookKept( studio, draft, reordered ), "The print changed the draft or the book" );

        // Undo takes back the order and not the draft, and the print follows once more.
        Execute( studio, "undo" );
        CheckOrder( "Opening", "Closing" );
        studio.CloseTestSession();
        return;

        string Chapter( string name ) => $"<h1>{name}</h1>" + string.Concat( Enumerable.Range( 1, 40 ).Select( index => $"<p>{name} {index}: the quick brown fox jumps over the lazy dog.</p>" ) );

        void StateRange( string pages ) => StatePrint( studio, ( PrintOutputRange.PagesKey, PrintSettingValue.Of( "selection" ) ), ( PrintOutputRange.SelectionKey, PrintSettingValue.Of( pages ) ) );

        void CheckOrder( string first, string second )
        {
            Pump( studio.WhenIdleAsync() );
            var texts = TextsOf( studio.PrintPreview.Artifacts!.PagesPdf.AsSpan() );
            var opening = Array.FindIndex( texts, text => text.Contains( $"{first} 1:", StringComparison.Ordinal ) );
            var following = Array.FindIndex( texts, text => text.Contains( $"{second} 1:", StringComparison.Ordinal ) );
            Assert.True( opening == 1 && following > opening, $"{first} begins on page {opening + 1} and {second} on page {following + 1}" );
            // The contents name the chapters in their order with the pages on which they begin.
            Assert.Matches( $@"^Contents\s+{first}\.+ ?{opening + 1}\s+{second}\.+ ?{following + 1}\s", texts[ 0 ] );
            // Below the text of every page stand its header and its number.
            Assert.All( texts.Index().Skip( 1 ),
                page => Assert.EndsWith( $"{( page.Index < following ? first : second )}\n{page.Index + 1}", page.Item.Trim().ReplaceLineEndings( "\n" ), StringComparison.Ordinal ) );
        }

        static string[] TextsOf( ReadOnlySpan<byte> pdf )
        {
            var pages = PdfPageSource.Open( [ .. pdf ] );
            return [ .. Enumerable.Range( 0, pages.PageCount ).Select( page => pages.GetText( page ).Text ) ];
        }
    }
}
