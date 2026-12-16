using Avalonia.Automation;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Shows each document's draft before and after a planned replacement; closing with true applies the plan.</summary>
public sealed class ReplacementPreviewDialog : DialogView
{
    public ReplacementPreviewDialog( DraftReplacementPlan plan )
    {
        CanResize = true;
        Name = "StudioReplacementPreview";
        Title = SourceEditingText.PreviewReplacement;
        Classes.Add( StudioClasses.ReplacePreviewDialog );
        var pages = new TabControl();
        foreach ( var edit in plan.Edits )
        {
            pages.Items.Add( new TabItem
            {
                Header = edit.Path + $" · {edit.Matches}",
                Content = EditPage( edit )
            } );
        }

        var apply = Choice( "StudioConfirmReplacement", ControlsText.ApplyToDrafts, true );
        apply.IsDefault = true;
        apply.Classes.Add( StudioClasses.Primary );
        var cancel = Choice( "StudioCancelReplacement", ControlsText.Cancel, false );
        cancel.IsCancel = true;
        var summary = new TextBlock
        {
            Text = ControlsText.Format( SourceEditingText.MatchesFilesBeforeAfterLiteralReplacementTextNoRegex, plan.Matches, plan.Edits.Count ),
            TextWrapping = TextWrapping.Wrap
        };
        Content = ChoiceForm( [ summary ], pages, cancel, apply );
    }

    private Button Choice( string name, string caption, bool result )
    {
        var button = Forms.Register( name, new Button
        {
            Content = caption
        } );
        button.Click += ( _, _ ) => Close( result );
        return button;
    }

    /// <summary>Read-only before and after drafts with both carets at the first difference.</summary>
    private static Grid EditPage( DraftReplacementEdit edit )
    {
        var first = 0;
        while ( first < edit.Before.Length && first < edit.After.Length && edit.Before[ first ] == edit.After[ first ] )
        {
            first ++;
        }

        var grid = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { StudioClasses.ReplacePreviewPage }
        };
        Place( grid, Draft( edit.Before, SourceEditingText.Before, ControlsText.Format( SourceEditingText.Before2, edit.Path ), StudioClasses.ReplacePreviewBefore, first ), 0 );
        Place( grid, Draft( edit.After, SourceEditingText.After, ControlsText.Format( SourceEditingText.After2, edit.Path ), StudioClasses.ReplacePreviewAfter, first ), 0, 1 );
        return grid;
    }

    private static TextBox Draft( string text, string placeholder, string name, string style, int caret )
    {
        var box = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            PlaceholderText = placeholder,
            Classes = { style }
        };
        AutomationProperties.SetName( box, name );
        box.CaretIndex = Math.Min( caret, text.Length );
        return box;
    }
}
