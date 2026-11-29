using Avalonia.Automation;
using BookProof.App.Dialogs.Source;

namespace BookProof.App.Dialogs;

internal sealed class SourceCleanupDialog : StudioDialog
{
    internal SourceCleanupDialog( string source )
    {
        Classes.Add( "studio-source-cleanup-dialog" );
        Title = UiText.PreviewCleanHTML;
        var options = new SourceCleanupOptionsFields();
        var summary = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        var changes = new ListBox
        {
            Classes = { "studio-source-cleanup-edit-list" }
        };
        TextBox Source( string name, string value )
        {
            var box = new TextBox
            {
                Text = value,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                FontFamily = new FontFamily( "monospace" )
            };
            AutomationProperties.SetName( box, name );
            ScrollViewer.SetHorizontalScrollBarVisibility( box, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto );
            return box;
        }
        var before = Source( UiText.CurrentXhtmlSource, source );
        var after = Source( UiText.ProposedXhtmlSource, source );
        var columns = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { "studio-source-cleanup-columns" }
        };
        columns.Children.Add( before );
        Grid.SetColumn( after, 1 );
        columns.Children.Add( after );
        var apply = new Button
        {
            Content = UiText.UsePreviewAsDraft,
            IsDefault = true,
            Classes = { "studio-primary" }
        };
        var cancel = CancelButton();
        SourceCleanupPreview? preview = null;
        void Refresh()
        {
            preview = SourceCleanup.Preview( source, options.Options );
            after.Text = preview.After;
            changes.ItemsSource = preview.Changes.Select( c => UiText.Format( UiText.CleanupChangeRow, c.Start, c.Description, c.Before, c.After ) ).ToArray();
            summary.Text = UiText.Format( UiText.ProposedEditsTextNodesUnchangedNoElementsRemovedOr, preview.Changes.Count );
            apply.IsEnabled = preview.Changes.Count > 0;
        }
        options.Changed += ( _, _ ) => Refresh();
        apply.Click += ( _, _ ) => Close( preview );
        var panel = new Grid
        {
            RowDefinitions = new( "Auto,Auto,Auto,Auto,*,Auto" ),
            Classes = { "studio-source-cleanup-panel" }
        };
        panel.Children.Add( DialogTitle( UiText.CleanHTMLReviewBeforeChangingTheDraft ) );
        void Add( Control control, int row )
        {
            Grid.SetRow( control, row );
            panel.Children.Add( control );
        }
        Add( options, 1 );
        Add( summary, 2 );
        Add( changes, 3 );
        Add( columns, 4 );
        Add( StudioControls.Row( cancel, apply ), 5 );
        Content = panel;
        Refresh();
    }
}
