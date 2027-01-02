using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class ReviewProject
{
    private const long MaximumArchiveBytes = 1536L * 1024 * 1024;
    private const string ManifestEntry = "project.json";
    private const string PdfEntry = "source.pdf";
    private static readonly BookEntries OriginalEntries = new( "before.bin", "before-assets/" );
    private static readonly BookEntries RevisionEntries = new( "after.bin", "after-assets/" );

    private sealed record BookEntries( string Content, string Assets );

    public Task SaveAsync( string path, CancellationToken cancellationToken = default ) => SaveAsync( path, PdfContent, cancellationToken );

    /// <summary>
    /// Saves the project without the bytes of its scan, for a caller that keeps them in a file of their own.
    /// <see cref="LoadAsync(string, string?, CancellationToken)"/> joins the two again.
    /// </summary>
    public Task SaveWithoutScanAsync( string path, CancellationToken cancellationToken = default ) => SaveAsync( path, default, cancellationToken );

    private Task SaveAsync( string path, ImmutableArray<byte> pdf, CancellationToken cancellationToken )
    {
        cancellationToken.ThrowIfCancellationRequested();
        path = ValidateSaveDestination( path );

        var before = Before is { } original ? BookSnapshot.Capture( original, cancellationToken ) : null;
        var after = After is { } revision ? BookSnapshot.Capture( revision, cancellationToken ) : null;
        var workspace = WorkspaceState.Restore( Workspace, Before, After, !PdfContent.IsDefault );
        var manifest = new ProjectManifest( CurrentVersion,
            Before?.Name,
            After?.Name,
            PdfName,
            PdfPage,
            Options,
            Profile,
            PageMapping,
            [ .. Reviewed.Order( StringComparer.Ordinal ) ],
            WorkspaceSettings( workspace ),
            [ .. PdfRegions ],
            [ .. PdfVerifications ] )
        {
            AdditionalSettings = SectionSettings()
        };
        var json = JsonSerializer.SerializeToUtf8Bytes( manifest, ProjectJson.Default.ProjectManifest );
        var sections = Sections.Items;
        var encoded = sections.Where( entry => !entry.Value.InManifest ).Select( entry => ( entry.Key, Bytes: entry.Value.Write() ) ).ToArray();
        var attachments = _additionalEntries.Where( entry => !sections.ContainsKey( entry.Key ) ).ToArray();

        // The content is captured above, so the writer needs nothing of the calling thread and does not hold up its window.
        return Task.Run( () => OutputFile.WriteAsync( path,
            async output =>
        {
            await using var archive = new ZipArchive( output, ZipArchiveMode.Create, leaveOpen: true );
            var writer = new ProjectWriter( archive, cancellationToken );
            await writer.WriteAsync( ManifestEntry, json, CompressionLevel.Optimal ).ConfigureAwait( false );
            await writer.WriteBookAsync( OriginalEntries, before ).ConfigureAwait( false );
            await writer.WriteBookAsync( RevisionEntries, after ).ConfigureAwait( false );
            if ( !pdf.IsDefault )
            {
                await writer.WriteAsync( PdfEntry, pdf.AsMemory() ).ConfigureAwait( false );
            }
            foreach ( var ( name, bytes ) in encoded )
            {
                if ( bytes is not null )
                {
                    await writer.WriteAsync( name, bytes, CompressionLevel.Optimal ).ConfigureAwait( false );
                }
            }

            foreach ( var ( name, data ) in attachments )
            {
                await writer.WriteAsync( name, data.AsMemory() ).ConfigureAwait( false );
            }
        },
            () => ValidateSaveDestination( path ),
            cancellationToken ),
            cancellationToken );
    }

    public static Task<ReviewProject> LoadAsync( string path, CancellationToken cancellationToken = default ) => LoadAsync( path, null, cancellationToken );

    /// <summary>Loads a project whose scan is in the file <paramref name="scan"/> when <see cref="SaveWithoutScanAsync"/> wrote it, or in the project when that is null.</summary>
    public static async Task<ReviewProject> LoadAsync( string path, string? scan, CancellationToken cancellationToken )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var archive = await ZipFile.OpenReadAsync( path, cancellationToken ).ConfigureAwait( false );
        var reader = new ProjectReader( archive, cancellationToken );
        reader.ValidateEntries();
        var json = await reader.ReadAsync( ManifestEntry ).ConfigureAwait( false ) ?? throw new InvalidDataException( ProjectsErrors.NotABookProofProject );
        var manifest = ParseManifest( json );
        var missingOriginal = manifest.AfterName is not null && manifest.BeforeName is not null && archive.GetEntry( OriginalEntries.Content ) is null;
        var project = new ReviewProject
        {
            Options = manifest.Options,
            Profile = manifest.Profile,
            PdfVerifications = manifest.PdfVerifications?.OfType<PdfVerification>().ToArray() ?? [],
            PdfRegions = manifest.PdfRegions?.OfType<PdfReferenceRegion>().ToArray() ?? [],
            PageMapping = manifest.Mapping,
            Reviewed = [ .. manifest.Reviewed ],
            PdfName = manifest.PdfName,
            PdfPage = manifest.PdfPage,
            _additionalSettings = manifest.AdditionalSettings,
            Before = missingOriginal ? null : await reader.ReadBookAsync( manifest.BeforeName, OriginalEntries, manifest.Version ).ConfigureAwait( false ),
            After = await reader.ReadBookAsync( manifest.AfterName, RevisionEntries, manifest.Version ).ConfigureAwait( false ),
            PdfContent = ImmutableCollectionsMarshal.AsImmutableArray( scan is null
                ? await reader.ReadAsync( PdfEntry ).ConfigureAwait( false )
                : await File.ReadAllBytesAsync( scan, cancellationToken ).ConfigureAwait( false ) )
        };
        // #743. Only recover missing references alongside a readable revision. Warnings force Save As.
        // Never use a name supplied by the archive as a local path or silently substitute a different source.
        if ( missingOriginal )
        {
            project.LoadWarnings.Add( ErrorText.Format( ProjectsErrors.MissingBook, manifest.BeforeName! ) );
        }
        if ( project.PdfContent.IsDefault && manifest.PdfName is { } missingScan )
        {
            var warning = ErrorText.Format( ProjectsErrors.MissingBook, missingScan );
            if ( project.After is null )
            {
                throw new InvalidDataException( warning );
            }
            project.LoadWarnings.Add( warning );
            project.ReplacePdf( default, null, 1 );
            project.ResetPdfAlignment();
        }
        RestoreWorkspace( project, path, manifest.Workspace );
        await reader.ReadAttachmentsAsync( project._additionalEntries, missingOriginal ).ConfigureAwait( false );
        cancellationToken.ThrowIfCancellationRequested();
        return project;
    }

    private sealed class ProjectWriter( ZipArchive archive, CancellationToken cancellationToken )
    {
        private readonly HashSet<string> _written = new( StringComparer.Ordinal );

        internal async Task WriteAsync( string name, ReadOnlyMemory<byte> data, CompressionLevel compression = CompressionLevel.NoCompression )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( !_written.Add( name ) )
            {
                throw new InvalidDataException( ErrorText.Format( ProjectsErrors.ARetainedProjectAttachmentConflictsWithACurrentEntry, name ) );
            }

            await using var stream = await archive.CreateEntry( name, compression ).OpenAsync( cancellationToken ).ConfigureAwait( false );
            await stream.WriteAsync( data, cancellationToken ).ConfigureAwait( false );
        }

        internal async Task WriteBookAsync( BookEntries entries, BookSnapshot? book )
        {
            if ( book is null )
                return;

            var content = await book.ExportAsync( cancellationToken ).ConfigureAwait( false );
            await WriteAsync( entries.Content, content ).ConfigureAwait( false );
            foreach ( var ( path, data ) in book.StandaloneAssets )
            {
                await WriteAsync( entries.Assets + path, data.AsMemory() ).ConfigureAwait( false );
            }
        }
    }

    private sealed class ProjectReader( ZipArchive archive, CancellationToken cancellationToken )
    {
        private readonly HashSet<string> _consumed = new( StringComparer.Ordinal );

        internal void ValidateEntries()
        {
            var names = new HashSet<string>( StringComparer.Ordinal );
            var remaining = MaximumArchiveBytes;
            foreach ( var entry in archive.Entries )
            {
                cancellationToken.ThrowIfCancellationRequested();
                remaining -= entry.Length;
                if ( remaining < 0 )
                {
                    throw new InvalidDataException( ProjectsErrors.ProjectExceedsTheDecompressedSizeLimit );
                }

                if ( !names.Add( entry.FullName ) )
                {
                    throw new InvalidDataException( ErrorText.Format( ProjectsErrors.ProjectContainsADuplicateArchiveEntry, entry.FullName ) );
                }

                if ( Book.NormalizePath( entry.FullName ) != entry.FullName.TrimEnd( '/' ) )
                {
                    throw new InvalidDataException( ErrorText.Format( ProjectsErrors.ProjectContainsANoncanonicalArchivePath, entry.FullName ) );
                }
            }
        }

        internal async Task<Book?> ReadBookAsync( string? name, BookEntries entries, int version )
        {
            if ( name is null )
                return null;

            var bytes = await ReadAsync( entries.Content ).ConfigureAwait( false ) ?? throw new InvalidDataException( ErrorText.Format( ProjectsErrors.MissingBook, name ) );
            if ( version == LegacyVersion && !name.EndsWith( EpubFormat.Extension, StringComparison.OrdinalIgnoreCase ) &&
                await ReadAsync( entries.Assets + Book.NormalizePath( name ) ).ConfigureAwait( false ) is { } original )
            {
                bytes = RestoreLegacyEncoding( bytes, original );
            }

            var book = await Book.LoadBytesAsync( name, bytes, ct: cancellationToken ).ConfigureAwait( false );
            if ( book.IsEpub )
                return book;
            foreach ( var entry in archive.Entries.Where( entry => entry.FullName.StartsWith( entries.Assets, StringComparison.Ordinal ) && !entry.FullName.EndsWith( '/' ) ) )
            {
                var resource = Book.NormalizePath( entry.FullName[ entries.Assets.Length .. ] );
                if ( resource != book.Documents[ 0 ].Path )
                {
                    book.Resources[ resource ] = ImmutableCollectionsMarshal.AsImmutableArray( await ReadAsync( entry.FullName ).ConfigureAwait( false ) );
                }
            }
            book.AttachStyles( cancellationToken );
            return book;
        }

        internal async Task<byte[]?> ReadAsync( string name )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( archive.GetEntry( name ) is not { } entry )
                return null;

            _consumed.Add( name );
            await using var stream = await entry.OpenAsync( cancellationToken ).ConfigureAwait( false );
            return await DeclaredContent.ReadAsync( stream, entry.Length, name, cancellationToken ).ConfigureAwait( false );
        }

        internal async Task ReadAttachmentsAsync( Dictionary<string, ImmutableArray<byte>> attachments, bool missingOriginal )
        {
            foreach ( var entry in archive.Entries.Where( entry => !entry.FullName.EndsWith( '/' ) && !_consumed.Contains( entry.FullName ) ) )
            {
                // An orphan resource must never be injected into a newly attached original.
                if ( missingOriginal && entry.FullName.StartsWith( OriginalEntries.Assets, StringComparison.Ordinal ) )
                    continue;
                attachments.Add( entry.FullName, ImmutableCollectionsMarshal.AsImmutableArray( await ReadAsync( entry.FullName ).ConfigureAwait( false ) ) );
            }
        }

        private static byte[] RestoreLegacyEncoding( byte[] content, byte[] original )
        {
            try
            {
                // Version one could re-encode untouched HTML without updating its declaration.
                return new UTF8Encoding( false, true ).GetString( content ) == Book.Decode( original ) ? original : content;
            }
            catch ( ArgumentException )
            {
                return content;
            }
        }
    }
}
