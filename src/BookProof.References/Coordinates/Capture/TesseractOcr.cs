using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Vipl.BookProof.References;

/// <summary>
/// Runs the Tesseract command-line program (Apache-2.0) as the OCR engine (#686): the page image on its standard input, hOCR on its
/// standard output, a fixed argument list and no shell. Only an installation in a system location is used, so a user-controlled PATH never
/// selects the program; without one the engine is unavailable and capture says so.
/// </summary>
public sealed class TesseractOcr : IScanOcr
{
    internal const string ToolName = "tesseract";

    private const string ListLanguages = "--list-langs", LanguageOption = "-l", StandardInput = "stdin", StandardOutput = "stdout", HocrOutput = "hocr";

    /// <summary>How long one run of the program may take; a page that takes longer is reported as unreadable.</summary>
    private static readonly TimeSpan RunTimeout = TimeSpan.FromMinutes( 2 );

    private readonly string? _tool;

    /// <param name="tool">The Tesseract executable, or null when none is installed.</param>
    public TesseractOcr( string? tool ) => _tool = tool;

    /// <summary>The engine installed in a system location, or an unavailable one.</summary>
    public static TesseractOcr Installed() => new( FindTool( File.Exists ) );

    public bool IsAvailable => _tool is not null;

    /// <summary>The system locations where Tesseract is looked for, in order.</summary>
    public static string? FindTool( Func<string, bool> exists )
    {
        string[] candidates = OperatingSystem.IsWindows()
            ? [ Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.ProgramFiles ), "Tesseract-OCR", ToolName + ".exe" ) ]
            : [ "/usr/bin/" + ToolName, "/usr/local/bin/" + ToolName, "/opt/homebrew/bin/" + ToolName ];
        return candidates.FirstOrDefault( exists );
    }

    public async Task<OcrPage?> RecognizeAsync( ImmutableArray<byte> image, string languages, CancellationToken ct = default )
    {
        if ( image.IsDefaultOrEmpty || !ScanOcrFallback.IsLanguageList( languages ) )
            return null;

        return await RunAsync( [ StandardInput, StandardOutput, LanguageOption, languages, HocrOutput ], image, ct ).ConfigureAwait( false ) is { } hocr
            ? HocrReader.Read( hocr )
            : null;
    }

    public async Task<ImmutableArray<string>?> InstalledLanguagesAsync( CancellationToken ct = default )
        => await RunAsync( [ ListLanguages ], [], ct ).ConfigureAwait( false ) is { } listing ? ListedLanguages( listing ) : null;

    /// <summary>
    /// The language codes in what <c>tesseract --list-langs</c> prints: one name a line after a heading. Only names that can be asked for
    /// as languages are kept, so the heading and trained data in subfolders such as <c>script/Latin</c> are left out.
    /// </summary>
    public static ImmutableArray<string> ListedLanguages( string listing ) =>
    [
        .. listing.Split( '\n' )
            .Select( line => line.Trim() )
            .Where( ScanOcrFallback.IsLanguage )
    ];

    /// <summary>
    /// What the program writes to its standard output for <paramref name="arguments"/> with <paramref name="input"/> on its standard
    /// input, or null when there is no program, it cannot start, it fails or it takes longer than <see cref="RunTimeout"/>.
    /// </summary>
    private async Task<string?> RunAsync( string[] arguments, ImmutableArray<byte> input, CancellationToken ct )
    {
        if ( _tool is null )
            return null;

        var start = new ProcessStartInfo( _tool )
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        foreach ( var argument in arguments )
        {
            start.ArgumentList.Add( argument );
        }

        Process process;
        try
        {
            process = Process.Start( start ) ?? throw new Win32Exception();
        }
        catch ( Win32Exception )
        {
            return null;
        }

        using ( process )
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource( ct );
            limit.CancelAfter( RunTimeout );
            try
            {
                var output = process.StandardOutput.ReadToEndAsync( limit.Token );
                var errors = process.StandardError.ReadToEndAsync( limit.Token );
                await process.StandardInput.BaseStream.WriteAsync( input.AsMemory(), limit.Token ).ConfigureAwait( false );
                process.StandardInput.Close();
                await process.WaitForExitAsync( limit.Token ).ConfigureAwait( false );
                await errors.ConfigureAwait( false );
                return process.ExitCode == 0 ? await output.ConfigureAwait( false ) : null;
            }
            catch ( OperationCanceledException ) when ( !ct.IsCancellationRequested )
            {
                Stop( process );
                return null;
            }
            catch ( OperationCanceledException )
            {
                Stop( process );
                throw;
            }
            catch ( IOException )
            {
                Stop( process );
                return null;
            }
        }
    }

    private static void Stop( Process process )
    {
        try
        {
            process.Kill( entireProcessTree: true );
        }
        catch ( InvalidOperationException )
        {
            // The program has already exited.
        }
    }
}
