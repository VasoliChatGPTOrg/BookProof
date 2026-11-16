using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void ApplySourceTheme(TextEditor editor,string? language)
    {
        var bindings=new[]{
            editor.Bind(TextEditor.BackgroundProperty,this.GetResourceObservable("Studio.Editor.Background")),
            editor.Bind(TextEditor.ForegroundProperty,this.GetResourceObservable("Studio.Editor.Foreground")),
            editor.Bind(TextEditor.LineNumbersForegroundProperty,this.GetResourceObservable("Studio.Muted")),
            editor.Bind(TextEditor.SearchResultsBrushProperty,this.GetResourceObservable("Studio.Editor.Search")),
            editor.TextArea.TextView.Bind(TextView.LinkTextForegroundBrushProperty,this.GetResourceObservable("Studio.Syntax.Keyword")),
            editor.TextArea.Bind(TextArea.BackgroundProperty,this.GetResourceObservable("Studio.Editor.Background")),
            editor.TextArea.Bind(TextArea.ForegroundProperty,this.GetResourceObservable("Studio.Editor.Foreground")),
            editor.TextArea.Bind(TextArea.CaretBrushProperty,this.GetResourceObservable("Studio.Editor.Caret")),
            editor.TextArea.Bind(TextArea.SelectionBrushProperty,this.GetResourceObservable("Studio.Editor.Selection")),
            editor.TextArea.Bind(TextArea.SelectionForegroundProperty,this.GetResourceObservable("Studio.Editor.SelectionInk")),
            editor.TextArea.Bind(TextArea.SelectionBorderProperty,this.GetResourceObservable("Studio.Editor.SelectionBorder"))
        };
        void UpdateSyntax()
        {
            if(language==null){editor.SyntaxHighlighting=null;return;}
            var palette=SourceSyntax.Roles.ToDictionary(role=>role,role=>
                this.FindResource(ActualThemeVariant,"Studio.Syntax."+role) is ISolidColorBrush brush?brush.Color:throw new InvalidDataException("Missing source syntax color: "+role));
            editor.SyntaxHighlighting=SourceSyntax.Get(language,palette);
        }
        void ThemeChanged(object? sender,EventArgs args)=>UpdateSyntax();
        UpdateSyntax();ActualThemeVariantChanged+=ThemeChanged;
        RegisterViewCleanup(()=>{ActualThemeVariantChanged-=ThemeChanged;foreach(var binding in bindings)binding.Dispose();});
    }
}
