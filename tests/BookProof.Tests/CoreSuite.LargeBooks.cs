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
        internal static readonly TimeSpan Compare = TimeSpan.FromSeconds( 30 );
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
            var bytes = await ( await ChapterBook( LargeChapterBodies( false ) ) ).ExportBytesAsync();
            var revisedBytes = await ( await ChapterBook( LargeChapterBodies( true ) ) ).ExportBytesAsync();

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var original = await Book.LoadBytesAsync( "large-original.epub", bytes );
            var revision = await Book.LoadBytesAsync( "large-revision.epub", revisedBytes );
            var load = watch.Elapsed;

            watch.Restart();
            var comparison = ComparisonEngine.Compare( original, revision, new CompareOptions() );
            var compare = watch.Elapsed;

            watch.Restart();
            var findings = Inspector.Inspect( revision, new ValidationProfile() );
            var inspect = watch.Elapsed;

            watch.Restart();
            var exported = await revision.ExportBytesAsync();
            var export = watch.Elapsed;
            var held = GC.GetTotalMemory( true ) - managed;

            Console.WriteLine( $"  Large book: {LargeChapters * LargeParagraphs:N0} paragraphs, {bytes.Length / 1024:N0} KiB; load {load.TotalMilliseconds:N0} ms, compare {compare.TotalMilliseconds:N0} ms, " +
                $"inspect {inspect.TotalMilliseconds:N0} ms, export {export.TotalMilliseconds:N0} ms, {held / 1024 / 1024:N0} MiB held." );
            Check( comparison.Changes.Count == LargeChapters * ( LargeParagraphs / LargeRevisionInterval ), $"The large comparison found {comparison.Changes.Count} changes" );
            Check( original.Documents.Count == LargeChapters && exported.Length > 0 && findings is not null, "The large book did not load or export completely" );
            Check( load <= LargeBookBudgets.Load && compare <= LargeBookBudgets.Compare && inspect <= LargeBookBudgets.Inspect && export <= LargeBookBudgets.Export,
                "A large book operation exceeded its budget" );
            Check( held <= LargeBookBudgets.ManagedBytes, $"The large books held {held / 1024 / 1024:N0} MiB of managed memory" );
            GC.KeepAlive( comparison );
        } );
    }
}
