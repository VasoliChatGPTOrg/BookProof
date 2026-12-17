using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Reading.Tests;

internal sealed partial class ReadingSuite
{
    private sealed record Preferences( string SettingsPath ) : IWorkspacePreferences;

    private async Task ReadingSettings()
    {
        // #655 and #671: GuiSuite.RibbonMigration's persistence and reflow assertions now run without the application.
        await Test( "Reading settings survive reopening independently of the document presentation",
            async () =>
        {
            var directory = Directory.CreateTempSubdirectory( "bookproof-reading" );
            try
            {
                var path = Path.Combine( directory.FullName, "reading.json" );
                var services = new ServiceCollection();
                services.AddSingleton<IWorkspacePreferences>( new Preferences( Path.Combine( directory.FullName, "settings.json" ) ) );
                using var host = ModuleComposition.Build( services, [ new ReadingModule() ] );
                var settings = host.GetRequiredService<ReadingPreferenceStore>();
                var preferences = new ReadingPreferences( ReadingScheme.Sepia, ReadingFont.Serif, 1.5, 1.8, 760, 42 );
                settings.Choose( preferences );
                Check( new ReadingPreferenceStore( path ).Current == preferences );
                var original = new DocumentPresentation
                {
                    Width = 980,
                    Font = ReadingFont.Book
                };
                var display = preferences.ApplyTo( original );
                Check( display is { Width: 760, Font: ReadingFont.Serif, Left: 42 } );
                Check( original is { Width: 980, Font: ReadingFont.Book } );
                // #655 and #671. The reader gallery and settings dialog share a store even without Studio.
                var reflows = 0;
                var router = ReadingRouter();
                ReadingPreferences? choice = null;
                var commands = host.GetServices<IPresentationCommands>().Single();
                var presentation = new PresentationHost( () => original, () => null, () =>
                {
                    reflows ++;
                    return Task.CompletedTask;
                },
                    ( current, paper ) =>
                {
                    Check( current == settings.Current && ReferenceEquals( paper, original ) );
                    return Task.FromResult( choice );
                } );
                commands.Register( router, presentation );
                Check( !router.HasHandler( "reading-fit-width" ) );
                Check( await router.ExecuteAsync( "reading-dark" ) is null );
                Check( settings.Current == preferences with
                {
                    Scheme = ReadingScheme.Dark
                } );
                Check( await router.ExecuteAsync( "reading-settings" ) is null && reflows == 1 );
                choice = preferences;
                Check( await router.ExecuteAsync( "reading-settings" ) is null && reflows == 2 );
                Check( new ReadingPreferenceStore( path ).Current == preferences );
                settings.Choose( new() );
                Check( settings.Current == new ReadingPreferences() );
            }
            finally
            {
                directory.Delete( true );
            }
        } );
    }
}
