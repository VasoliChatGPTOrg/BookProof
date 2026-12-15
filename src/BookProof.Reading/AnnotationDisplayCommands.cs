using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Reading;

/// <summary>The reading palette is finite. An unknown swatch must never become the next annotation's color.</summary>
public sealed class AnnotationDisplayCommands( Func<AnnotationSession?> current, Func<string, string> text )
{
    public const string Show = "annotations-show";
    private const string None = "annotation-margin-none";
    private const string Left = "annotation-margin-left";
    private const string Right = "annotation-margin-right";
    private const string Both = "annotation-margin-both";
    private const string Wider = "annotation-margin-wider";
    private const string Narrower = "annotation-margin-narrower";
    private const double MarginStep = 40;

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Visibility { get; } = [
        ( Show, "RibbonShowAnnotations", "eye" )
    ];

    public static ImmutableArray<( string Id, string TitleKey )> Margins { get; } = [
        ( None, "AnnotationMarginNone" ),
        ( Left, "AnnotationMarginLeft" ),
        ( Right, "AnnotationMarginRight" ),
        ( Both, "AnnotationMarginBoth" ),
        ( Wider, "AnnotationMarginWider" ),
        ( Narrower, "AnnotationMarginNarrower" )
    ];

    public static string Swatch( string color ) => "annotation-color:" + color;

    public void Register<T>( CommandRegistry<T> router, Func<Task> refresh ) where T : ICommandDeclaration
    {
        router.Register( Show, () => Apply( display => display with
        {
            Shown = !display.Shown
        } ), Unavailable );
        router.Register( None, () => Choose( AnnotationMargin.None ), Unavailable );
        router.Register( Left, () => Choose( AnnotationMargin.Left ), Unavailable );
        router.Register( Right, () => Choose( AnnotationMargin.Right ), Unavailable );
        router.Register( Both, () => Choose( AnnotationMargin.Both ), Unavailable );
        router.Register( Wider, () => Resize( MarginStep ), Unavailable );
        router.Register( Narrower, () => Resize( - MarginStep ), Unavailable );
        foreach ( var color in ReadingAnnotations.Colors )
        {
            router.Register( Swatch( color ), () => Apply( display => display with
            {
                Color = color
            } ), Unavailable );
        }
        return;

        Task Apply( Func<AnnotationDisplay, AnnotationDisplay> change ) => current()?.ChangeDisplay( change ) == true ? refresh() : Task.CompletedTask;

        Task Choose( AnnotationMargin margin ) => Apply( display => display with
        {
            Margin = margin
        } );

        Task Resize( double step ) => Apply( display => display with
        {
            MarginWidth = Math.Clamp( display.MarginWidth + step, AnnotationDisplay.MinimumMarginWidth, AnnotationDisplay.MaximumMarginWidth )
        } );
    }

    private string? Unavailable() => current() is null ? text( "WorkspaceNotIncluded" ) : null;
}
