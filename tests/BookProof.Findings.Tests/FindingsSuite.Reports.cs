using System.Globalization;
using System.Net;
using System.Text.Json;
using Vipl.BookProof.Core;
using Vipl.BookProof.Findings.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;
using Xunit;

namespace Vipl.BookProof.Findings.Tests;

// #681: the original ReviewEngineSuite report assertions follow the exported formats.
public sealed partial class FindingsSuite
{
    // #650, #667. Preserve the report snapshots, JSON compatibility and protected output cases from CoreSuite.ReportsAndPdf.
    // #646 and #681. Move the report-html binding check from ShellSuite and cover every export format.
    [ Fact( DisplayName = "Report formats share the same refusal and dispatch only their exact IDs" ) ]
    public async Task DispatchesReportFormats()
    {
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        List<string> calls = [];
        TaskCompletionSource ready = new();
        ValidationReportCommands commands = new( () => ready.Task.IsCompleted ? null : "OpenARevisionAndRunValidationBeforeExportingIts" );
        commands.Register( router, id =>
        {
            calls.Add( id );
            return Task.CompletedTask;
        } );
        Assert.False( router.HasHandler( "report-html-more" ) );
        foreach ( var id in new[] { "report", "report-html", "report-text" }

        )
        {
            Assert.Equal( "OpenARevisionAndRunValidationBeforeExportingIts", await router.ExecuteAsync( id ) );
        }

        Assert.Empty( calls );
        ready.SetResult();
        foreach ( var ( id, title ) in ValidationReportCommands.Formats() )
        {
            Assert.True( !string.IsNullOrWhiteSpace( title ) && await router.ExecuteAsync( id ) is null );
        }

        Assert.True( calls is [ "report", "report-html", "report-text" ] );
    }

    // #681: the native picker may return after another book has replaced the report's revision.
    [ Fact( DisplayName = "A report destination cannot be reused for another session" ) ]
    public async Task ProtectsDestination()
    {
        using var analysis = new ReviewAnalysis( _ => [] );
        var session = await PreparedReportSessionAsync( analysis );
        var reports = new ValidationReports( analysis, () => session );
        string? status = null;
        await reports.ChooseAsync( "report-html",
            async extension =>
        {
            Assert.Equal( ValidationReportExport.HtmlExtension, extension );
            session = await RegistrySession();
            return "report" + extension;
        },
            file => throw new CheckFailedException( file ),
            message => status = message );
        Assert.True( status == FindingsText.ValidationReportSourceChanged );
    }

    // #681. A native picker can outlive a write permission, and an asynchronous write can outlive its window.
    [ Theory ]
    [ InlineData( "report", ".json" ) ]
    [ InlineData( "report-html", ".html" ) ]
    [ InlineData( "report-text", ".txt" ) ]
    public async Task ExportsOnlyForCurrentWindow( string command, string extension )
    {
        using var analysis = new ReviewAnalysis( _ => [] );
        var session = await PreparedReportSessionAsync( analysis );
        var current = session;
        var reports = new ValidationReports( analysis, () => current );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        var input = Path.GetFullPath( "protected" + extension );
        var path = "output" + extension;
        List<string> calls = [];
        List<( string ApplicationVersion, long ProjectVersion )> written = [];
        List<string> confirmations = [];
        var close = false;
        ValidationReportOutput output = new( "test-version",
            () => null,
            requested =>
            {
                calls.Add( requested );
                return Task.FromResult<string?>( path );
            },
            () => [ input ],
            async write =>
            {
                calls.Add( "begin" );
                await write();
                calls.Add( "end" );
            },
            ( report, destination, inputs ) =>
            {
                written.Add( ( report.ApplicationVersion, report.CapturedProjectVersion ) );
                Assert.Equal( Path.GetFullPath( path ), destination );
                Assert.Equal( input, Assert.Single( inputs ) );
                calls.Add( "write" );
                if ( close )
                {
                    current = null;
                }
                return Task.CompletedTask;
            },
            message =>
            {
                confirmations.Add( message );
                calls.Add( "confirmed" );
            } );
        reports.Register( router, output );
        Assert.Null( await router.ExecuteAsync( command ) );
        Assert.Equal( [ extension, "begin", "write", "confirmed", "end" ], calls );
        calls.Clear();
        close = true;
        Assert.Null( await router.ExecuteAsync( command ) );
        Assert.Equal( [ extension, "begin", "write", "end" ], calls );
        Assert.False( string.IsNullOrWhiteSpace( Assert.Single( confirmations ) ) );
        var expected = ( "test-version", session.ChangeVersion );
        Assert.Equal( [ expected, expected ], written );
    }

    // #681. A protected path or a busy output must be rejected before acquiring the shared write gate.
    [ Fact ]
    public async Task RejectsReportBeforeWrite()
    {
        using var analysis = new ReviewAnalysis( _ => [] );
        var session = await PreparedReportSessionAsync( analysis );
        var reports = new ValidationReports( analysis, () => session );
        const string input = "protected.json";
        string? busy = null;
        ValidationReportOutput output = new( "test-version",
            () => busy,
            extension =>
            {
                busy = "write pending";
                return Task.FromResult<string?>( "output" + extension );
            },
            () => [ input ],
            _ => throw new CheckFailedException( "Unexpected write gate" ),
            ( _, _, _ ) => throw new CheckFailedException( "Unexpected write" ),
            _ => throw new CheckFailedException( "Unexpected confirmation" ) );
        await Assert.ThrowsAsync<BookOperationRefusedException>( () => reports.ExportAsync( input, output ) );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        reports.Register( router, output );
        var refused = await Assert.ThrowsAsync<BookOperationRefusedException>( () => router.ExecuteAsync( ValidationReportCommands.Report ) );
        Assert.Equal( "write pending", refused.Message );
    }

    private static async Task<EditingSession> PreparedReportSessionAsync( ReviewAnalysis analysis )
    {
        var session = await RegistrySession();
        Assert.True( await analysis.PrepareAsync( session.Project, session.ChangeVersion, true, ct: TestContext.Current.CancellationToken ) );
        return session;
    }

    [ Fact( DisplayName = "Validation reports freeze semantic findings profile scope versions and unvalidated draft metadata" ) ]
    public async Task FreezesReportInputs()
    {
        var book = await Html( "<p id='p'>Text</p>" );
        var profile = new ValidationProfile();
        var rows = new List<InspectionRow>
        {
            new( "Issues", "Broken internal link", "missing", "book.xhtml#ref", "Error", "Real <s>content</s>" ),
            new( "Changes", "Page marker removed", "12", "original.html#p12", "Error" ),
            new( "Issues", "Unapproved class", "custom", "book.xhtml · p", "Warning" ),
            new( "Structure", "p", "view-only detail", "book.xhtml", "Info", "decorated UI must not be serialized" )
        };
        var snapshot = ValidationReportSnapshot.Capture( book, book, profile, 42, rows, validatedAt: DateTimeOffset.Parse( "2026-11-16T00:00:00+01:00", CultureInfo.InvariantCulture ) );
        rows.Clear();
        var buffer = new SourceBuffer( BookSide.Revision, "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body/></html>", false );
        buffer.Update( "<html>UNSAVED_SECRET" );
        var exported = snapshot.Export( "0.3.0.104", 43, true, true, [ buffer ], DateTimeOffset.Parse( "2026-11-16T01:00:00+01:00", CultureInfo.InvariantCulture ) );
        buffer.Update( "<html>NEWER_SECRET" );
        using var json = JsonDocument.Parse( ValidationReportExport.ToJson( exported ) );
        var root = json.RootElement;
        Assert.True( root.GetProperty( "schemaVersion" ).GetInt32() == 1
            && root.GetProperty( "applicationVersion" ).GetString() == "0.3.0.104"
            && root.GetProperty( "capturedProjectVersion" ).GetInt64() == 42 );
        Assert.True( root.GetProperty( "scope" ).GetString() == "Committed revision + original semantic audit"
            && root.GetProperty( "validationCompleted" ).GetBoolean()
            && !root.GetProperty( "epubCheckRun" ).GetBoolean()
            && root.GetProperty( "errors" ).GetInt32() == 2
            && root.GetProperty( "warnings" ).GetInt32() == 1 );
        Assert.True( root.GetProperty( "profile" ).GetProperty( "AllowedClasses" ).GetArrayLength() > 0
            && root.GetProperty( "findings" ).GetArrayLength() == 3
            && root.GetProperty( "findings" )[ 0 ].GetProperty( "location" ).GetString() == "book.xhtml#ref"
            && root.GetProperty( "findings" )[ 0 ].GetProperty( "detail" ).GetString() == "Real <s>content</s>" );
        var state = root.GetProperty( "atExport" );
        Assert.True( state.GetProperty( "committedResultsStale" ).GetBoolean()
            && state.GetProperty( "hasUnvalidatedDrafts" ).GetBoolean()
            && state.GetProperty( "unvalidatedDrafts" )[ 0 ].GetProperty( "revision" ).GetInt32() == 1
            && state.GetProperty( "unvalidatedDrafts" )[ 0 ].GetProperty( "hasSyntaxError" ).GetBoolean() );
        var text = ValidationReportExport.ToJson( exported );
        Assert.True( !text.Contains( "UNSAVED_SECRET" )
            && !text.Contains( "NEWER_SECRET" )
            && !text.Contains( "decorated UI" )
            && exported.ValidatedAtUtc.Offset == TimeSpan.Zero
            && exported.GeneratedAtUtc.Offset == TimeSpan.Zero );
        var failed = ValidationReportSnapshot.Capture( book, null, profile, 44, [], "Profile failed" ).Export( "test", 44, false, false, [] );
        Assert.True( failed is { ValidationCompleted: false, Failure: "Profile failed", Scope: "Committed revision", Findings.Count: 0 } );
        var html = ValidationReportExport.ToHtml( exported );
        Assert.True( html.Contains( "Real &lt;s&gt;content&lt;/s&gt;", StringComparison.Ordinal ) && !html.Contains( "<s>", StringComparison.Ordinal ) );
        Assert.True( html.Contains( WebUtility.HtmlEncode( FindingsText.ValidationReportStale ), StringComparison.Ordinal )
            && html.Contains( "book.xhtml#ref", StringComparison.Ordinal ) );
        Assert.Contains( "<tbody></tbody>", ValidationReportExport.ToHtml( failed ), StringComparison.Ordinal );
        var findings = exported.Findings.Select( finding => finding with
        {
            Location = "čitanje.xhtml#ref"
        } ).ToArray();
        var plain = ValidationReportExport.ToText( exported with
        {
            Findings = findings
        } );
        Assert.True( plain.Contains( "čitanje.xhtml#ref", StringComparison.Ordinal ) && plain.Contains( "Real <s>content</s>", StringComparison.Ordinal ) );
        var empty = failed with
        {
            ValidationCompleted = true,
            Failure = null
        };
        Assert.Contains( FindingsText.ValidationReportNoFindings, ValidationReportExport.ToText( empty ), StringComparison.Ordinal );
        Assert.False( ValidationReportExport.ToText( failed ).Contains( FindingsText.ValidationReportNoFindings, StringComparison.Ordinal ) );
    }

    // Issue #499 (TD-52): validation reports are written through a generated JSON contract instead of reflection. The text
    // and the bytes of a saved report must stay exactly what the reflection serializer wrote, including the embedded
    // profile, the computed export state and an audit without an original, so earlier readers keep working.
    [ Fact( DisplayName = "Generated validation report JSON matches the reflection serializer in text and saved bytes" ) ]
    public async Task MatchesReportJson()
    {
        var reflection = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
        var book = await Html( "<p id='p'>Text</p>" );
        var rows = new List<InspectionRow>
        {
            new( "Issues", "Broken internal link", "missing", "čitanje.xhtml#ref", "Error", "Real <s>content</s> & \"quotes\"" ),
            new( "Changes", "Page marker removed", "12", "original.html#p12", "Warning" )
        };
        var buffer = new SourceBuffer( BookSide.Revision, "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body/></html>", false );
        buffer.Update( "<html>" );
        var validatedAt = DateTimeOffset.Parse( "2026-11-16T00:00:00+01:00", CultureInfo.InvariantCulture );
        ValidationReportDocument[] reports = [ ValidationReportSnapshot.Capture( book, book, new ValidationProfile(), 42, rows, validatedAt: validatedAt ).Export( "0.3.0.104", 43, true, false, [ buffer ], validatedAt ),
            ValidationReportSnapshot.Capture( book, null, new ValidationProfile(), 44, [], "Profile failed", validatedAt ).Export( "test", 44, false, false, [], validatedAt ) ];
        var directory = Directory.CreateTempSubdirectory( "bookproof-report-json" ).FullName;
        try
        {
            foreach ( var report in reports )
            {
                Assert.True( ValidationReportExport.ToJson( report ) == ReflectionReference.Serialize( report, reflection ), "The generated report JSON differs from the reflection output" );
                var path = Path.Combine( directory, "report.json" );
                await ValidationReportExport.WriteAsync( report, path, [], ct: TestContext.Current.CancellationToken );
                Assert.True( ( await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken ) ).AsSpan().SequenceEqual( ReflectionReference.SerializeToUtf8Bytes( report, reflection ) ), "The saved report bytes differ from the reflection output" );
            }
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }

    // Issue #161 (VALID-09): a JSON report is written atomically, so cancellation keeps the previous report, and it never
    // replaces a known input, even through an alias, or accepts a non-JSON destination, so a failed export cannot destroy
    // data (27816614). Issue #512 (TD-65): the pre-cancelled token source covers only the calls that must observe it.
    [ Fact( DisplayName = "Validation JSON writes atomically protects known inputs and retains prior output on cancellation" ) ]
    public async Task WritesReportsAtomically()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-report-" ).FullName;
        try
        {
            var book = await Html( "<p>Source</p>" );
            var report = ValidationReportSnapshot.Capture( book, null, new(), 7, [] ).Export( "0.3.0.105", 7, false, false, [] );
            var path = Path.Combine( directory, "report.json" );
            var input = Path.Combine( directory, "input.json" );
            await File.WriteAllTextAsync( input, "Original input", cancellationToken: TestContext.Current.CancellationToken );
            await File.WriteAllTextAsync( path, "Previous report", cancellationToken: TestContext.Current.CancellationToken );
            using ( var cancellation = new CancellationTokenSource() )
            {
                await cancellation.CancelAsync();
                try
                {
                    await ValidationReportExport.WriteAsync( report, path, [ input ], cancellation.Token );
                    throw new CheckFailedException( "Cancellation ignored" );
                }
                catch ( OperationCanceledException )
                {
                }
            }

            Assert.True( await File.ReadAllTextAsync( path, cancellationToken: TestContext.Current.CancellationToken ) == "Previous report"
                && !Directory.EnumerateFiles( directory, "*.tmp" ).Any() );
            async Task AssertInputProtectedAsync( string destination )
            {
                await Assert.ThrowsAnyAsync<InvalidOperationException>( () => ValidationReportExport.WriteAsync( report, destination, [ input ], ct: TestContext.Current.CancellationToken ) );
                Assert.Equal( "Original input", await File.ReadAllTextAsync( input, cancellationToken: TestContext.Current.CancellationToken ) );
            }

            await AssertInputProtectedAsync( input );
            Assert.ThrowsAny<InvalidDataException>( () => ValidationReportExport.ValidateDestination( Path.Combine( directory, "report.epub" ), [] ) );

            if ( !OperatingSystem.IsWindows() )
            {
                var alias = Path.Combine( directory, "alias.json" );
                File.CreateSymbolicLink( alias, input );
                await AssertInputProtectedAsync( alias );
            }

            await ValidationReportExport.WriteAsync( report, path, [ input ], ct: TestContext.Current.CancellationToken );
            using var json = JsonDocument.Parse( await File.ReadAllTextAsync( path, cancellationToken: TestContext.Current.CancellationToken ) );
            Assert.True( json.RootElement.GetProperty( "capturedProjectVersion" ).GetInt64() == 7 && !Directory.EnumerateFiles( directory, "*.tmp" ).Any() );
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }
}
