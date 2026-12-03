using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.App;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.App.Tests;

/// <summary>Render reproducible documentation from the production workspace and bundled sample data.</summary>
internal static class WorkspaceCapture
{
    internal static void Run( string destination, bool dark )
    {
        var appearance = dark ? "dark" : "light";
        var theme = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var directory = Path.GetFullPath( destination );
        Directory.CreateDirectory( directory );
        var studio = ( StudioWindow ) App.CreateMainWindow( [ "--demo" ], services => ScriptedServices.Register( services, directory ) );
        studio.Show();
        Dispatcher.UIThread.RunJobs();
        Pump( studio.StartupTask );
        try
        {
            var original = studio.Session.Project.Before!.OriginalContent.ToArray();
            var pdf = studio.Session.Project.PdfContent;
            var resources = studio.Session.Project.After!.Resources.ToDictionary( item => item.Key, item => item.Value.ToArray() );
            Command( "theme-" + appearance );
            Command( "sync-manual" );
            studio.State.FollowPdf = false;
            Command( "mode-edit" );
            Command( "view-design" );
            if ( studio.State.DarkPaper != dark )
            {
                Command( "paper-theme" );
            }

            Settle();
            if ( studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Skip( 1 ).FirstOrDefault() is { } paragraph )
            {
                var point = paragraph.TranslatePoint( new Point( 8, 8 ), studio )!.Value;
                studio.MouseDown( point, MouseButton.Left );
                studio.MouseUp( point, MouseButton.Left );
            }
            Capture( appearance + "-edit-design.png" );
            Command( "view-split" );
            studio.DialogAnswers.SourceView = choice => Task.FromResult<SourceViewChoice?>( choice with
            {
                Overview = true
            } );
            Command( "source-view-preferences" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.CaretOffset = Math.Max( 0, editor.Text.IndexOf( "judgement", StringComparison.Ordinal ) );
            editor.TextArea.Focus();
            Capture( appearance + "-edit-split.png" );
            Command( "mode-compare" );
            Command( "two-way" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Command( "view-design" );
            Capture( appearance + "-compare-design.png" );
            Command( "three-way" );
            Capture( appearance + "-three-way.png" );
            Command( "pdf-night-colors" );
            Capture( appearance + "-three-way-night.png" );
            if ( studio.Session.HasDrafts || !studio.Session.Project.Before.OriginalContent.SequenceEqual( original ) || !studio.Session.Project.PdfContent.SequenceEqual( pdf ) ||
                resources.Count != studio.Session.Project.After.Resources.Count || resources.Any( item => !studio.Session.Project.After.Resources[ item.Key ].SequenceEqual( item.Value ) ) )
            {
                throw new InvalidOperationException( "Capturing workspace views changed the sample content." );
            }

            Console.WriteLine( $"Rendered five {appearance} production workspace captures; sample book/PDF bytes unchanged." );
        }
        finally
        {
            studio.CloseTestSession();
        }

        void Command( string id )
        {
            Pump( studio.ExecuteAsync( id ) );
            Settle();
        }
        void Capture( string name )
        {
            Settle();
            if ( studio.Mockup || studio.ActualThemeVariant != theme )
            {
                throw new InvalidOperationException( "Capture must use the requested production theme." );
            }

            using var frame = studio.CaptureRenderedFrame() ?? throw new InvalidOperationException( "The workspace did not produce a frame." );
            frame.Save( Path.Combine( directory, name ), PngBitmapEncoderOptions.Default );
            Console.WriteLine( name );
        }
        void Settle()
        {
            for ( var attempt = 0; attempt < 20; attempt ++ )
            {
                var change = studio.SelectedChangeTask;
                var position = studio.PositionStatusTask;
                var render = studio.PdfRenderTask;
                var sync = studio.SynchronizationTask;
                Pump( change );
                Pump( position );
                Pump( render );
                Pump( sync );
                studio.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                if ( ReferenceEquals( change, studio.SelectedChangeTask ) && ReferenceEquals( position, studio.PositionStatusTask ) && ReferenceEquals( render, studio.PdfRenderTask ) && ReferenceEquals( sync, studio.SynchronizationTask ) )
                    return;
            }
            throw new TimeoutException( "The workspace did not settle before capture." );
        }
    }

    private static void Pump( Task task )
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while ( !task.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds( 30 ) )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
        if ( !task.IsCompleted )
        {
            throw new TimeoutException( "Workspace capture operation did not finish." );
        }

        task.GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
    }
}
