using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    /// <summary>
    /// Budgets a large book must meet before acceptance, measured on the CI runner: loading, comparing, inspecting and exporting
    /// a book of <see cref="LargeChapters"/> chapters with <see cref="LargeParagraphs"/> paragraphs each, and the managed memory
    /// both books and their comparison hold.
    /// </summary>
    private static class LargeBookBudgets
    {
        internal static readonly TimeSpan Load = TimeSpan.FromSeconds( 20 );
        internal static readonly TimeSpan Comparison = TimeSpan.FromSeconds( 30 );
        internal static readonly TimeSpan Inspect = TimeSpan.FromSeconds( 20 );
        internal static readonly TimeSpan Export = TimeSpan.FromSeconds( 20 );
        internal const long ManagedBytes = 800L * 1024 * 1024;
    }

    private const int LargeChapters = 40;
    private const int LargeParagraphs = 200;
    /// <summary>Every this many paragraphs the revised book changes one word, so the comparison has work across the book.</summary>
    private const int LargeRevisionInterval = 50;

    private static ( string Path, string Body )[] LargeChapterBodies( bool revised ) => [ .. Enumerable.Range( 1, LargeChapters ).Select( chapter => (
        $"chapter-{chapter:D2}.xhtml",
        $"<h1>Chapter {chapter}</h1>\n" + string.Join( "\n",
            Enumerable.Range( 1, LargeParagraphs ).Select( paragraph =>
            ( paragraph % 25 == 1 ? $"<span role='doc-pagebreak' aria-label='{chapter}-{paragraph}' id='page-{chapter}-{paragraph}'></span>" : "" ) +
            $"<p id='p-{chapter}-{paragraph}'>Paragraph {paragraph} of chapter {chapter} keeps the reader's {( revised && paragraph % LargeRevisionInterval == 0 ? "revised" : "original" )} argument about judgement, taste and the limits of knowledge in view.</p>" ) ) ) ) ];

    private async Task LargeBookChecks()
    {
        await Test( "A large book loads, compares, validates and exports within its measured budgets and memory",
            async () =>
            {
                var managed = GC.GetTotalMemory( true );
                var bytes = await ( await ChapterBook( LargeChapterBodies( false ) ).ConfigureAwait(false) ).ExportBytesAsync().ConfigureAwait(false);
                var revisedBytes = await ( await ChapterBook( LargeChapterBodies( true ) ).ConfigureAwait(false) ).ExportBytesAsync().ConfigureAwait(false);

                var watch = System.Diagnostics.Stopwatch.StartNew();
                var original = await Book.LoadBytesAsync( "large-original.epub", bytes ).ConfigureAwait(false);
                var revision = await Book.LoadBytesAsync( "large-revision.epub", revisedBytes ).ConfigureAwait(false);
                var load = watch.Elapsed;

                watch.Restart();
                var comparison = ComparisonEngine.Compare( original, revision, new CompareOptions() );
                var compare = watch.Elapsed;

                watch.Restart();
                var findings = Inspector.Inspect( revision, new ValidationProfile() );
                var inspect = watch.Elapsed;

                watch.Restart();
                var exported = await revision.ExportBytesAsync().ConfigureAwait(false);
                var export = watch.Elapsed;
                var held = GC.GetTotalMemory( true ) - managed;

                Console.WriteLine( $"  Large book: {LargeChapters * LargeParagraphs:N0} paragraphs, {bytes.Length / 1024:N0} KiB; load {load.TotalMilliseconds:N0} ms, compare {compare.TotalMilliseconds:N0} ms, " +
                                   $"inspect {inspect.TotalMilliseconds:N0} ms, export {export.TotalMilliseconds:N0} ms, {held / 1024 / 1024:N0} MiB held." );
                Check( comparison.Changes.Count == LargeChapters * ( LargeParagraphs / LargeRevisionInterval ), $"The large comparison found {comparison.Changes.Count} changes" );
                Check( original.Documents.Count == LargeChapters && exported.Length > 0, "The large book did not load or export completely" );
                Check( load <= LargeBookBudgets.Load && compare <= LargeBookBudgets.Comparison && inspect <= LargeBookBudgets.Inspect && export <= LargeBookBudgets.Export,
                    "A large book operation exceeded its budget" );
                Check( held <= LargeBookBudgets.ManagedBytes, $"The large books held {held / 1024 / 1024:N0} MiB of managed memory" );
                GC.KeepAlive( comparison );
                GC.KeepAlive( findings );
            } ).ConfigureAwait(false);

        await Test( "A book-length comparison with many differences splits at common unique words and reports exactly the edited words",
            async () =>
            {
                const int wordCount = 9000;
                var edits = Enumerable.Range( 1, 120 ).Select( edit => edit * 70 ).ToHashSet();
                var original = await ChapterBook( ( "long.xhtml", ChapterText( false ) ) ).ConfigureAwait(false);
                var revision = await ChapterBook( ( "long.xhtml", ChapterText( true ) ) ).ConfigureAwait(false);
                var comparison = ComparisonEngine.Compare( original, revision, new CompareOptions() );
                var edited = comparison.Changes.Where( change => change.BeforeText.StartsWith( 'w' ) ).ToArray();
                Check( edited.Length == edits.Count && edited.All( change => change.AfterText == "x" + change.BeforeText && edits.Contains( int.Parse( change.BeforeText[ 1 .. ], CultureInfo.InvariantCulture ) ) ),
                    $"The anchored comparison reported {edited.Length} word changes instead of the {edits.Count} edited words" );
                // Myers aligns a repeated passage in one of several minimal ways; any of them adds 50 "changed" and removes 50 "same".
                var repeated = comparison.Changes.Where( change => !change.BeforeText.StartsWith( 'w' ) ).ToArray();
                Check( Count( repeated.Select( change => change.AfterText ), "changed" ) == 50
                       && Count( repeated.Select( change => change.BeforeText ), "same" ) - Count( repeated.Select( change => change.AfterText ), "same" ) == 50,
                    $"The repeated passage was not compared exactly: {comparison.Changes.Count} changes" );
                return;

                // Every word occurs once, so the words around each edit anchor it; a repeated passage still compares exactly.
                string Word( int index ) => $"w{index:D5}";

                string ChapterText( bool revised ) => string.Join( "\n",
                                                          Enumerable.Range( 0, wordCount / 30 ).Select( paragraph =>
                                                              "<p>" + string.Join( " ", Enumerable.Range( paragraph * 30, 30 ).Select( index => revised && edits.Contains( index ) ? "x" + Word( index ) : Word( index ) ) ) + "</p>" ) )
                                                      + "\n<p>" + string.Join( " ", Enumerable.Repeat( revised ? "same same changed same" : "same same same same", 50 ) ) + "</p>";

                int Count( IEnumerable<string> texts, string word ) => texts.Sum( text => text.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Count( token => token == word ) );
            } ).ConfigureAwait(false);
    }
}
