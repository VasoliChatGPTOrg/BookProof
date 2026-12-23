using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// The printers of a Linux or macOS computer, through the command-line programs of CUPS (#418). The queue takes the PDF as it is, so text and
/// drawings stay vectors up to the printer. The programs are run from their system location with a fixed list of arguments and without a shell, and
/// the PDF goes to their standard input, so no copy of the book is left on the disk.
/// </summary>
/// <param name="folder">The folder with the programs <c>lp</c>, <c>lpstat</c> and <c>lpoptions</c>; null where CUPS is not installed.</param>
public sealed class CupsPrinters( string? folder ) : IPrinters
{
    private const string PrintTool = "lp", StatusTool = "lpstat", OptionsTool = "lpoptions";

    private const string SystemFolder = "/usr/bin";

    /// <summary>How long the queue may take to answer or to accept a job; a print server that is not there does not answer at all.</summary>
    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds( 60 );

    /// <summary>CUPS where the system has it, otherwise no printers.</summary>
    public static CupsPrinters Installed() => new( File.Exists( Path.Combine( SystemFolder, PrintTool ) ) ? SystemFolder : null );

    public PrinterAccess Access => folder is null ? PrinterAccess.None : PrinterAccess.Listed;

    public async Task<ImmutableArray<Printer>> ListAsync( CancellationToken cancellationToken )
    {
        // lpstat fails where there is no printer yet, which is an answer too.
        var names = await RunAsync( StatusTool, [ "-e" ], [], cancellationToken ).ConfigureAwait( false );
        if ( !names.Succeeded )
            return [];

        var standard = await RunAsync( StatusTool, [ "-d" ], [], cancellationToken ).ConfigureAwait( false );
        return CupsAnswers.Printers( names.Output, standard.Output );
    }

    public async Task<PrinterCapabilities> CapabilitiesAsync( Printer printer, CancellationToken cancellationToken )
    {
        var options = await RunAsync( OptionsTool, [ "-p", printer.Id, "-l" ], [], cancellationToken ).ConfigureAwait( false );
        return options.Succeeded ? CupsAnswers.Capabilities( options.Output ) : PrinterCapabilities.Unknown;
    }

    public async Task PrintAsync( PrintJob job, ImmutableArray<byte> pdf, CancellationToken cancellationToken )
    {
        var sent = await RunAsync( PrintTool, CupsAnswers.Arguments( job ), pdf, cancellationToken ).ConfigureAwait( false );
        if ( !sent.Succeeded )
        {
            throw new BookOperationRefusedException( ErrorText.Format( PrintModelText.PrinterRefusedJob, sent.Error.Trim() ) );
        }
    }

    private async Task<( bool Succeeded, string Output, string Error )> RunAsync( string tool, ImmutableArray<string> arguments, ImmutableArray<byte> input, CancellationToken cancellationToken )
    {
        if ( folder is null )
            return ( false, "", PrintModelText.NoPrinterService );

        using var process = new Process();
        process.StartInfo = new( Path.Combine( folder, tool ), arguments )
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var limit = CancellationTokenSource.CreateLinkedTokenSource( cancellationToken );
        limit.CancelAfter( AnswerTimeout );
        try
        {
            process.Start();
            var answer = Task.WhenAll( process.StandardOutput.ReadToEndAsync( limit.Token ), process.StandardError.ReadToEndAsync( limit.Token ) );
            await SendAsync( process, input, limit.Token ).ConfigureAwait( false );
            var texts = await answer.ConfigureAwait( false );
            await process.WaitForExitAsync( limit.Token ).ConfigureAwait( false );
            return ( process.ExitCode == 0, texts[ 0 ], texts[ 1 ] );
        }
        catch ( Win32Exception missing )
        {
            return ( false, "", missing.Message );
        }
        catch ( OperationCanceledException )
        {
            process.Kill( entireProcessTree: true );
            cancellationToken.ThrowIfCancellationRequested();
            return ( false, "", PrintModelText.PrinterDoesNotAnswer );
        }
    }

    /// <summary>Writes the job to the program. One that refuses it stops reading, and says why on its standard error.</summary>
    private static async Task SendAsync( Process process, ImmutableArray<byte> input, CancellationToken cancellationToken )
    {
        try
        {
            await process.StandardInput.BaseStream.WriteAsync( input.AsMemory(), cancellationToken ).ConfigureAwait( false );
            process.StandardInput.Close();
        }
        catch ( IOException )
        {
            // The answer explains it.
        }
    }
}
