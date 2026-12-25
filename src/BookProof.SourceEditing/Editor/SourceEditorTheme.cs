using Avalonia.Controls.Primitives;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Bind a Code view to its theme owner for the lifetime of this editor.</summary>
public static class SourceEditorTheme
{
    public static void Attach( StyledElement owner, TextEditor editor, SourceGrammar language, Action<Action> releaseWith )
    {
        var bindings = new[]
        {
            editor.Bind( TemplatedControl.BackgroundProperty, owner.GetResourceObservable( "Studio.Editor.Background" ) ),
            editor.Bind( TemplatedControl.ForegroundProperty, owner.GetResourceObservable( "Studio.Editor.Foreground" ) ),
            editor.Bind( TextEditor.LineNumbersForegroundProperty, owner.GetResourceObservable( "Studio.Muted" ) ),
            editor.Bind( TextEditor.SearchResultsBrushProperty, owner.GetResourceObservable( "Studio.Editor.Search" ) ),
            editor.TextArea.TextView.Bind( TextView.LinkTextForegroundBrushProperty, owner.GetResourceObservable( "Studio.Syntax.Keyword" ) ),
            editor.TextArea.TextView.Bind( TextView.NonPrintableCharacterBrushProperty, owner.GetResourceObservable( "Studio.Muted" ) ),
            editor.TextArea.Bind( TemplatedControl.BackgroundProperty, owner.GetResourceObservable( "Studio.Editor.Background" ) ),
            editor.TextArea.Bind( TemplatedControl.ForegroundProperty, owner.GetResourceObservable( "Studio.Editor.Foreground" ) ),
            editor.TextArea.Bind( TextArea.CaretBrushProperty, owner.GetResourceObservable( "Studio.Editor.Caret" ) ),
            editor.TextArea.Bind( TextArea.SelectionBrushProperty, owner.GetResourceObservable( "Studio.Editor.Selection" ) ),
            editor.TextArea.Bind( TextArea.SelectionForegroundProperty, owner.GetResourceObservable( "Studio.Editor.SelectionInk" ) ),
            editor.TextArea.Bind( TextArea.SelectionBorderProperty, owner.GetResourceObservable( "Studio.Editor.SelectionBorder" ) )
        };

        UpdateSyntax();
        owner.ActualThemeVariantChanged += ThemeChanged;
        owner.AttachedToLogicalTree += ThemeChanged;
        releaseWith( () =>
        {
            owner.ActualThemeVariantChanged -= ThemeChanged;
            owner.AttachedToLogicalTree -= ThemeChanged;
            foreach ( var binding in bindings )
            {
                binding.Dispose();
            }
        } );
        return;

        void UpdateSyntax()
        {
            if ( language == SourceGrammar.PlainText )
            {
                editor.SyntaxHighlighting = null;
                return;
            }
            var palette = SourceSyntax.Roles.ToDictionary( role => role,
                role =>
                owner.FindResource( owner.ActualThemeVariant, "Studio.Syntax." + role ) is ISolidColorBrush brush ? brush.Color : throw new InvalidDataException( ControlsText.Format( SourceEditingText.MissingSourceSyntaxColor, role ) ) );
            editor.SyntaxHighlighting = SourceSyntax.Get( language, palette );
        }

        // A view that leaves an Android activity has no theme and no resources until the next activity shows it (#518).
        void ThemeChanged( object? sender, EventArgs args )
        {
            if ( owner.FindResource( owner.ActualThemeVariant, "Studio.Syntax.Text" ) is IBrush )
            {
                UpdateSyntax();
            }
        }
    }
}
