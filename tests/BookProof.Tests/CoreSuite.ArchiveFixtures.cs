using System.Text.Json.Nodes;

namespace Vipl.BookProof.Tests;

// The archives that asynchronous scenarios build or damage on purpose: small EPUBs held in memory and saved projects whose
// manifest a test rewrites. Each awaits the asynchronous archive and entry streams, so no scenario blocks on archive I/O (#512).
internal sealed partial class CoreSuite
{
    /// <summary>
    /// The bytes of an EPUB that holds its mimetype, a container that names the package document at <paramref name="package"/>
    /// and then <paramref name="files"/> in their order.
    /// </summary>
    private static async Task<byte[]> EpubBytes( string package, IEnumerable<KeyValuePair<string, byte[]>> files )
    {
        using var memory = new MemoryStream();
        await using ( var zip = new ZipArchive( memory, ZipArchiveMode.Create, true ) )
        {
            await AddEntry( zip, "mimetype", Encoding.ASCII.GetBytes( "application/epub+zip" ) );
            await AddEntry( zip, "META-INF/container.xml", Encoding.UTF8.GetBytes( $"<container><rootfiles><rootfile full-path='{package}'/></rootfiles></container>" ) );
            foreach ( var ( path, content ) in files )
            {
                await AddEntry( zip, path, content );
            }
        }

        return memory.ToArray();
    }

    /// <summary>The bytes of an EPUB whose <paramref name="files"/> hold UTF-8 text, for a scenario that keeps the source bytes it opens (#444).</summary>
    private static Task<byte[]> EpubBytes( string package, IEnumerable<KeyValuePair<string, string>> files ) =>
        EpubBytes( package, files.Select( file => KeyValuePair.Create( file.Key, Encoding.UTF8.GetBytes( file.Value ) ) ) );

    /// <summary>The book <paramref name="name"/> loaded from an EPUB whose <paramref name="files"/> hold UTF-8 text.</summary>
    private static async Task<Book> EpubBook( string name, string package, IEnumerable<KeyValuePair<string, string>> files ) =>
        await Book.LoadBytesAsync( name, await EpubBytes( package, files ) );

    /// <summary>
    /// The book <paramref name="name"/> whose spine lists the <paramref name="spine"/> content documents in their order. Its
    /// manifest also lists the <paramref name="outside"/> documents, which the spine leaves out, each with its manifest
    /// properties, such as <c>nav</c> for the navigation document.
    /// </summary>
    private static Task<Book> SpineBook( string name, IReadOnlyList<( string Path, string Source )> spine,
        params ( string Path, string Source, string? Properties )[] outside )
    {
        static string Properties( string? properties ) => properties is null ? "" : $" properties='{properties}'";

        var items = spine.Select( ( document, index ) => $"<item id='c{index}' href='{document.Path}' media-type='application/xhtml+xml'/>" )
            .Concat( outside.Select( ( document, index ) => $"<item id='o{index}' href='{document.Path}' media-type='application/xhtml+xml'{Properties( document.Properties )}/>" ) );
        var order = spine.Select( ( _, index ) => $"<itemref idref='c{index}'/>" );
        var files = new Dictionary<string, string>
        {
            [ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest>{string.Concat( items )}</manifest><spine>{string.Concat( order )}</spine></package>"
        };
        foreach ( var ( path, source ) in spine.Concat( outside.Select( document => ( document.Path, document.Source ) ) ) )
        {
            files[ path ] = source;
        }

        return EpubBook( name, "package.opf", files );
    }

    /// <summary>
    /// The entries of an archive in their order, each with its name and content. Two exports of an unchanged book hold the same
    /// entries, while their bytes differ when a clock tick falls between them, because every entry carries the time it was written.
    /// </summary>
    private static async Task<( string Name, byte[] Content )[]> ArchiveEntries( byte[] archive )
    {
        await using var zip = await ZipArchive.CreateAsync( new MemoryStream( archive ), ZipArchiveMode.Read, false, null );
        var entries = new List<( string, byte[] )>();
        foreach ( var entry in zip.Entries )
        {
            await using var input = await entry.OpenAsync();
            using var content = new MemoryStream();
            await input.CopyToAsync( content );
            entries.Add( ( entry.FullName, content.ToArray() ) );
        }

        return [ .. entries ];
    }

    /// <summary>Whether two archives hold the same entries in the same order with the same contents.</summary>
    private static async Task<bool> SameArchiveEntries( byte[] first, byte[] second )
    {
        var ( before, after ) = ( await ArchiveEntries( first ), await ArchiveEntries( second ) );
        return before.Length == after.Length && before.Zip( after ).All( pair => pair.First.Name == pair.Second.Name && pair.First.Content.SequenceEqual( pair.Second.Content ) );
    }

    /// <summary>Adds an entry that holds <paramref name="content"/>, beside any entry of the same name that the archive holds.</summary>
    private static async Task AddEntry( ZipArchive zip, string path, byte[] content )
    {
        await using var output = await zip.CreateEntry( path ).OpenAsync();
        await output.WriteAsync( content );
    }

    /// <summary>
    /// Rewrites the manifest of the project saved at <paramref name="path"/> as an older, newer or damaged file holds it and returns
    /// the bytes of the rewritten file: <paramref name="edit"/> changes its JSON, <paramref name="damage"/> then changes its text and
    /// <paramref name="changeEntries"/> then changes the other entries of the project archive.
    /// </summary>
    private static async Task<byte[]> RewriteProjectJson( string path, Action<JsonObject> edit, Func<string, string>? damage = null,
        Func<ZipArchive, Task>? changeEntries = null )
    {
        await using ( var zip = await ZipFile.OpenAsync( path, ZipArchiveMode.Update ) )
        {
            var manifest = zip.GetEntry( "project.json" )!;
            JsonObject node;
            await using ( var input = await manifest.OpenAsync() )
            {
                node = ( await JsonNode.ParseAsync( input ) )!.AsObject();
            }

            edit( node );
            var text = node.ToJsonString();
            manifest.Delete();
            await AddEntry( zip, "project.json", Encoding.UTF8.GetBytes( damage is null ? text : damage( text ) ) );
            if ( changeEntries is not null )
            {
                await changeEntries( zip );
            }
        }

        return await File.ReadAllBytesAsync( path );
    }
}
