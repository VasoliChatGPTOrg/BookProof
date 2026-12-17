using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;
using Xunit;

namespace Vipl.BookProof.Reading.Tests;

public sealed partial class ReadingSuite
{
    private sealed record Preferences( string SettingsPath ) : IWorkspacePreferences;
    // #655 and #671: GuiSuite.RibbonMigration's persistence and reflow assertions now run without the application.
    [ Fact( DisplayName = "Reading settings survive reopening independently of the document presentation" ) ]
    public async Task SavedReadingSettings()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-reading" );
        try
        {
            var path = Path.Combine( directory.FullName, "reading.json" );
            var services = new ServiceCollection();
            services.AddSingleton<IWorkspacePreferences>( new Preferences( Path.Combine( directory.FullName, "settings.json" ) ) );
            await using var host = ModuleComposition.Build( services, [ new ReadingModule() ] );
            var settings = host.GetRequiredService<ReadingPreferenceStore>();
            var preferences = new ReadingPreferences( ReadingScheme.Sepia, ReadingFont.Serif, 1.5, 1.8, 760, 42 );
            settings.Choose( preferences );
            Assert.True( new ReadingPreferenceStore( path ).Current == preferences );
            var original = new DocumentPresentation
            {
                Width = 980,
                Font = ReadingFont.Book
            };
            var display = preferences.ApplyTo( original );
            Assert.True( display is { Width: 760, Font: ReadingFont.Serif, Left: 42 } );
            Assert.True( original is { Width: 980, Font: ReadingFont.Book } );
            // #655 and #671. The reader gallery and settings dialog share a store even without Studio.
            var reflows = 0;
            var router = ReadingRouter();
            List<( ReadingPreferences Expected, ReadingPreferences Actual, DocumentPresentation Paper )> prompts = [];
            ReadingPreferences? choice = null;
            var commands = host.GetServices<IPresentationCommands>().Single();
            var presentation = new PresentationHost( () => original,
                () => null,
                () =>
            {
                reflows ++;
                return Task.CompletedTask;
            },
                ( current, paper ) =>
            {
                prompts.Add( ( settings.Current, current, paper ) );
                return Task.FromResult( choice );
            } );
            commands.Register( router, presentation );
            Assert.False( router.HasHandler( "reading-fit-width" ) );
            Assert.True( await router.ExecuteAsync( "reading-dark" ) is null );
            Assert.True( settings.Current == preferences with
            {
                Scheme = ReadingScheme.Dark
            } );
            Assert.True( await router.ExecuteAsync( "reading-settings" ) is null && reflows == 1 );
            choice = preferences;
            Assert.True( await router.ExecuteAsync( "reading-settings" ) is null && reflows == 2 );
            Assert.Equal( 2, prompts.Count );
            foreach ( var prompt in prompts )
            {
                Assert.Equal( prompt.Expected, prompt.Actual );
                Assert.Same( original, prompt.Paper );
            }
            Assert.True( new ReadingPreferenceStore( path ).Current == preferences );
            settings.Choose( new() );
            Assert.True( settings.Current == new ReadingPreferences() );
        }
        finally
        {
            directory.Delete( true );
        }
    }
}
