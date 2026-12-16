using System.Globalization;
using System.Net;
using System.Text.Json;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Findings.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings.Tests;

// #681: the original ReviewEngineSuite report assertions follow the exported formats.
internal sealed partial class FindingsSuite
{
    // #650, #667. Preserve the report snapshots, JSON compatibility and protected output cases from CoreSuite.ReportsAndPdf.
    private async Task ReportChecks()
    {
        // #646 and #681. Move the report-html binding check from ShellSuite and cover every export format.
        await Test( "Report formats share the same refusal and dispatch only their exact IDs",
            async () =>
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
            Check( !router.HasHandler( "report-html-more" ) );
            foreach ( var id in new[] { "report", "report-html", "report-text" } )
            {
                Check( await router.ExecuteAsync( id ) == "OpenARevisionAndRunValidationBeforeExportingIts" );
            }
            Check( calls.Count == 0 );
            ready.SetResult();
            foreach ( var ( id, title ) in ValidationReportCommands.Formats() )
            {
                Check( !string.IsNullOrWhiteSpace( title ) && await router.ExecuteAsync( id ) is null );
            }
            Check( calls is [ "report", "report-html", "report-text" ] );
        } );

        // #681: the native picker may return after another book has replaced the report's revision.
        await Test( "A report destination cannot be reused for another session",
            async () =>
        {
            var session = await RegistrySession();
            using var analysis = new ReviewAnalysis( _ => [] );
            Check( await analysis.PrepareAsync( session.Project, session.ChangeVersion, true ) );
            var reports = new ValidationReports( analysis, () => session );
            string? status = null;
            await reports.ChooseAsync( "report-html",
                async extension =>
                {
                    Check( extension == ValidationReportExport.HtmlExtension );
                    session = await RegistrySession();
                    return "report.html";
                },
                file => throw new CheckFailedException( file ),
                message => status = message );
            Check( status == FindingsText.ValidationReportSourceChanged );
        } );

        await Test( "Validation reports freeze semantic findings profile scope versions and unvalidated draft metadata",
            async () =>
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
                Check( root.GetProperty( "schemaVersion" ).GetInt32() == 1 && root.GetProperty( "applicationVersion" ).GetString() == "0.3.0.104" && root.GetProperty( "capturedProjectVersion" ).GetInt64() == 42 );
                Check( root.GetProperty( "scope" ).GetString() == "Committed revision + original semantic audit" && root.GetProperty( "validationCompleted" ).GetBoolean() && !root.GetProperty( "epubCheckRun" ).GetBoolean() && root.GetProperty( "errors" ).GetInt32() == 2 && root.GetProperty( "warnings" ).GetInt32() == 1 );
                Check( root.GetProperty( "profile" ).GetProperty( "AllowedClasses" ).GetArrayLength() > 0 && root.GetProperty( "findings" ).GetArrayLength() == 3 && root.GetProperty( "findings" )[ 0 ].GetProperty( "location" ).GetString() == "book.xhtml#ref" && root.GetProperty( "findings" )[ 0 ].GetProperty( "detail" ).GetString() == "Real <s>content</s>" );
                var state = root.GetProperty( "atExport" );
                Check( state.GetProperty( "committedResultsStale" ).GetBoolean() && state.GetProperty( "hasUnvalidatedDrafts" ).GetBoolean() && state.GetProperty( "unvalidatedDrafts" )[ 0 ].GetProperty( "revision" ).GetInt32() == 1 && state.GetProperty( "unvalidatedDrafts" )[ 0 ].GetProperty( "hasSyntaxError" ).GetBoolean() );
                var text = ValidationReportExport.ToJson( exported );
                Check( !text.Contains( "UNSAVED_SECRET" ) && !text.Contains( "NEWER_SECRET" ) && !text.Contains( "decorated UI" ) && exported.ValidatedAtUtc.Offset == TimeSpan.Zero && exported.GeneratedAtUtc.Offset == TimeSpan.Zero );
                var failed = ValidationReportSnapshot.Capture( book, null, profile, 44, [], "Profile failed" ).Export( "test", 44, false, false, [] );
                Check( failed is { ValidationCompleted: false, Failure: "Profile failed", Scope: "Committed revision", Findings.Count: 0 } );
                var html = ValidationReportExport.ToHtml( exported );
                Check( html.Contains( "Real &lt;s&gt;content&lt;/s&gt;", StringComparison.Ordinal ) && !html.Contains( "<s>", StringComparison.Ordinal ) );
                Check( html.Contains( WebUtility.HtmlEncode( ErrorText.ValidationReportStale ), StringComparison.Ordinal ) && html.Contains( "book.xhtml#ref", StringComparison.Ordinal ) );
                Check( ValidationReportExport.ToHtml( failed ).Contains( "<tbody></tbody>", StringComparison.Ordinal ) );
                var findings = exported.Findings.Select( finding => finding with
                {
                    Location = "čitanje.xhtml#ref"
                } ).ToArray();
                var plain = ValidationReportExport.ToText( exported with
                {
                    Findings = findings
                } );
                Check( plain.Contains( "čitanje.xhtml#ref", StringComparison.Ordinal ) && plain.Contains( "Real <s>content</s>", StringComparison.Ordinal ) );
                var empty = failed with
                {
                    ValidationCompleted = true,
                    Failure = null
                };
                Check( ValidationReportExport.ToText( empty ).Contains( ErrorText.ValidationReportNoFindings, StringComparison.Ordinal ) );
                Check( !ValidationReportExport.ToText( failed ).Contains( ErrorText.ValidationReportNoFindings, StringComparison.Ordinal ) );
            } );
        // Issue #499 (TD-52): validation reports are written through a generated JSON contract instead of reflection. The text
        // and the bytes of a saved report must stay exactly what the reflection serializer wrote, including the embedded
        // profile, the computed export state and an audit without an original, so earlier readers keep working.
        await Test( "Generated validation report JSON matches the reflection serializer in text and saved bytes",
            async () =>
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
                ValidationReportDocument[] reports =
                [
                    ValidationReportSnapshot.Capture( book, book, new ValidationProfile(), 42, rows, validatedAt: validatedAt ).Export( "0.3.0.104", 43, true, false, [ buffer ], validatedAt ),
                    ValidationReportSnapshot.Capture( book, null, new ValidationProfile(), 44, [], "Profile failed", validatedAt ).Export( "test", 44, false, false, [], validatedAt )
                ];
                var directory = Directory.CreateTempSubdirectory( "bookproof-report-json" ).FullName;
                try
                {
                    foreach ( var report in reports )
                    {
                        Check( ValidationReportExport.ToJson( report ) == ReflectionReference.Serialize( report, reflection ), "The generated report JSON differs from the reflection output" );
                        var path = Path.Combine( directory, "report.json" );
                        await ValidationReportExport.WriteAsync( report, path, [] );
                        Check( ( await File.ReadAllBytesAsync( path ) ).AsSpan().SequenceEqual( ReflectionReference.SerializeToUtf8Bytes( report, reflection ) ),
                            "The saved report bytes differ from the reflection output" );
                    }
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } );
        // Issue #161 (VALID-09): a JSON report is written atomically, so cancellation keeps the previous report, and it never
        // replaces a known input, even through an alias, or accepts a non-JSON destination, so a failed export cannot destroy
        // data (27816614). Issue #512 (TD-65): the pre-cancelled token source covers only the calls that must observe it.
        await Test( "Validation JSON writes atomically protects known inputs and retains prior output on cancellation",
            async () =>
            {
                var directory = Directory.CreateTempSubdirectory( "bookproof-report-" ).FullName;
                try
                {
                    var book = await Html( "<p>Source</p>" );
                    var report = ValidationReportSnapshot.Capture( book, null, new(), 7, [] ).Export( "0.3.0.105", 7, false, false, [] );
                    var path = Path.Combine( directory, "report.json" );
                    var input = Path.Combine( directory, "input.json" );
                    await File.WriteAllTextAsync( input, "Original input" );
                    await File.WriteAllTextAsync( path, "Previous report" );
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

                    Check( await File.ReadAllTextAsync( path ) == "Previous report" && !Directory.EnumerateFiles( directory, "*.tmp" ).Any() );
                    try
                    {
                        await ValidationReportExport.WriteAsync( report, input, [ input ] );
                        throw new CheckFailedException( "Known input overwritten" );
                    }
                    catch ( InvalidOperationException )
                    {
                    }
                    Check( await File.ReadAllTextAsync( input ) == "Original input" );
                    try
                    {
                        ValidationReportExport.ValidateDestination( Path.Combine( directory, "report.epub" ), [] );
                        throw new CheckFailedException( "Non-JSON output accepted" );
                    }
                    catch ( InvalidDataException )
                    {
                    }
                    if ( !OperatingSystem.IsWindows() )
                    {
                        var alias = Path.Combine( directory, "alias.json" );
                        File.CreateSymbolicLink( alias, input );
                        try
                        {
                            await ValidationReportExport.WriteAsync( report, alias, [ input ] );
                            throw new CheckFailedException( "Input alias overwritten" );
                        }
                        catch ( InvalidOperationException )
                        {
                        }
                        Check( await File.ReadAllTextAsync( input ) == "Original input" );
                    }
                    await ValidationReportExport.WriteAsync( report, path, [ input ] );
                    using var json = JsonDocument.Parse( await File.ReadAllTextAsync( path ) );
                    Check( json.RootElement.GetProperty( "capturedProjectVersion" ).GetInt64() == 7 && !Directory.EnumerateFiles( directory, "*.tmp" ).Any() );
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } );
    }
}
