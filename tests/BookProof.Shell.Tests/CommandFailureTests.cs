using System.Globalization;
using Vipl.BookProof.Shell.Diagnostics;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed class CommandFailureTests
{
    private sealed class NoReports : ICrashReports
    {
        public string? Record( Exception exception, string origin ) => throw new InvalidOperationException( "An expected failure needs no report.", exception );
    }

    // AGENTS.md: "user-facing errors belong in the owning localization catalog", and #521: "status/progress/error messages".
    // The Serbian sentence of a failed command ended with the English reason of .NET.
    [ Theory ]
    [ InlineData( "en", "The process cannot access the file '{0}' because it is being used by another process." ) ]
    [ InlineData( "sr-Latn", "Datoteka „{0}” je otvorena u drugom programu." ) ]
    [ InlineData( "sr-Cyrl", "Датотека „{0}” је отворена у другом програму." ) ]
    public async Task FailedCommandGivesItsReasonInTheInterfaceLanguage( string language, string reason )
    {
        var path = Path.GetTempFileName();
        try
        {
            await using FileStream held = new( path, FileMode.Open, FileAccess.ReadWrite, FileShare.None );
            var error = Assert.Throws<IOException>( () => File.ReadAllText( path ) );
            var shown = await Task.Run( () =>
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                return new CommandFailurePolicy( new NoReports() ).Describe( error, "Otvori" );
            }, TestContext.Current.CancellationToken );
            Assert.Contains( string.Format( CultureInfo.InvariantCulture, reason, path ), shown );
        }
        finally
        {
            File.Delete( path );
        }
    }
}
