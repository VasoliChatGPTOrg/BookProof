using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Vipl.BookProof.App.Dialogs.Source;

namespace Vipl.BookProof.App.Dialogs;

internal sealed class SourceCleanupDialog : StudioDialog
{
    internal SourceCleanupDialog( string source )
    {
        Classes.Add( StudioClasses.SourceCleanupDialog );
        Title = UiText.PreviewCleanHTML;
        var options = new SourceCleanupOptionsFields();
        var summary = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        var changes = new ListBox
        {
            Classes = { StudioClasses.SourceCleanupEditList }
        };
        var before = Source( UiText.CurrentXhtmlSource, source );
        var after = Source( UiText.ProposedXhtmlSource, source );
        var columns = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { StudioClasses.SourceCleanupColumns }
        };
        columns.Children.Add( before );
        Grid.SetColumn( after, 1 );
        columns.Children.Add( after );
        var apply = new Button
        {
            Content = UiText.UsePreviewAsDraft,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        SourceCleanupPreview? proposed = null;
        options.Changed += ( _, _ ) => Refresh();
        apply.Click += ( _, _ ) => Close( proposed );
        // The proposed edits keep their own height; the two sources share what a resized dialog leaves.
        var preview = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Classes = { StudioClasses.SourceCleanupPreview },
            Children = { changes }
        };
        Place( preview, columns, 1 );
        Content = PreviewForm( [ DialogTitle( UiText.CleanHTMLReviewBeforeChangingTheDraft ), options, summary ], apply, preview );
        Refresh();
        return;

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
            ScrollViewer.SetHorizontalScrollBarVisibility( box, ScrollBarVisibility.Auto );
            return box;
        }

        void Refresh()
        {
            proposed = SourceCleanup.Preview( source, options.Options );
            after.Text = proposed.After;
            changes.ItemsSource = proposed.Changes.Select( c => UiText.Format( ControlsText.CleanupChangeRow, c.Start, c.Description, c.Before, c.After ) ).ToArray();
            summary.Text = UiText.Format( UiText.ProposedEditsTextNodesUnchangedNoElementsRemovedOr, proposed.Changes.Count );
            apply.IsEnabled = proposed.Changes.Count > 0;
        }
    }
}
