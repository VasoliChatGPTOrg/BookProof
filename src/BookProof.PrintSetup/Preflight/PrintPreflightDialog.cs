using Avalonia.Controls.Templates;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The preflight of a print as a read-only list (#461). It closes with what should be saved: its report, or its
/// diagnostics (#596), which hold the book's text only where the user ticks that choice.
/// </summary>
public sealed class PrintPreflightDialog : DialogView
{
    public PrintPreflightDialog( PrintPreflightReport report )
    {
        Classes.Add( StudioClasses.PrintPreflightDialog );
        CanResize = true;
        Title = PrintSetupText.PrintPreflightTitle;
        var items = Forms.Register( "PrintPreflightItems",
            new ListBox
            {
                ItemsSource = report.Lines.ToArray(),
                ItemTemplate = new FuncDataTemplate<string?>( ( line, _ ) => WrappedText( line ?? "" ) )
            },
            PrintSetupText.PrintPreflightFindings );
        var bookText = Forms.Register( "PrintPreflightIncludeBookText", new CheckBox
        {
            Content = PrintSetupText.PrintPreflightIncludeBookText,
            IsChecked = false
        } );
        var close = Forms.ActionButton( "PrintPreflightClose", ControlsText.CloseDialog, () => Close( new PrintPreflightChoice( PrintPreflightAction.Close ) ) );
        close.IsCancel = true;
        var save = Forms.ActionButton( "PrintPreflightSave", PrintSetupText.PrintPreflightSaveReport, () => Close( new PrintPreflightChoice( PrintPreflightAction.SaveReport ) ) );
        var diagnostics = Forms.ActionButton( "PrintPreflightSaveDiagnostics", PrintSetupText.PrintPreflightSaveDiagnostics,
            () => Close( new PrintPreflightChoice( PrintPreflightAction.SaveDiagnostics, bookText.IsChecked == true ) ) );
        Content = ChoiceForm(
            [
                DialogTitle( PrintSetupText.PrintPreflightTitle ),
                WrappedText( PrintSetupText.PrintPreflightHelp ),
                Forms.Register( "PrintPreflightSummary", WrappedText( report.Summary ) ),
                Forms.Register( "PrintPreflightOutput", WrappedText( report.CanWrite ? report.Output : ControlsText.Format( PrintSetupText.PrintPdfNotExported, report.Blocking ) ) ),
                bookText
            ],
            new DockPanel
            {
                Classes = { StudioClasses.DialogDetailList },
                Children = { items }
            },
            close,
            diagnostics,
            save );
    }
}
