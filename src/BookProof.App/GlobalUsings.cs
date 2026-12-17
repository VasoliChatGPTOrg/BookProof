global using System.Collections.Immutable;
global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Media;
global using Vipl.BookProof.BlockEditing;
global using Vipl.BookProof.Core;
global using Vipl.BookProof.Notes;
global using Vipl.BookProof.Typography;
global using Vipl.BookProof.Automation;
global using Vipl.BookProof.Findings;
global using Vipl.BookProof.Formatting;
global using Vipl.BookProof.PrintModel;
global using Vipl.BookProof.PrintSetup;
global using Vipl.BookProof.PrintSetup.Localization;
#if BOOKPROOF_PUBLISHING
global using Vipl.BookProof.Publishing;
global using Vipl.BookProof.Publishing.Localization;
#endif
global using Vipl.BookProof.Proofing;
global using Vipl.BookProof.App.Configuration;
global using Vipl.BookProof.App.Localization;
global using Vipl.BookProof.App.Startup;
global using Vipl.BookProof.App.Commands;
global using Vipl.BookProof.Preferences;
global using Vipl.BookProof.Shell.Preferences;
global using Vipl.BookProof.Shell.Routing;
global using CommandMatch = Vipl.BookProof.Modules.CommandMatch;
global using Vipl.BookProof.App.Infrastructure;
global using LatestOperation = Vipl.BookProof.Modules.LatestOperation;
global using SourceViewCommands = Vipl.BookProof.Ribbon.SourceViewCommands;
global using Vipl.BookProof.App.Diagnostics;
global using Vipl.BookProof.Shell.Diagnostics;
global using Vipl.BookProof.App.Workspace;
global using Vipl.BookProof.Shell.Dialogs;
global using Vipl.BookProof.Shell.Docking;
global using Vipl.BookProof.Shell.Panels;
global using Vipl.BookProof.Shell.Status;
global using Vipl.BookProof.Shell.Localization;
global using Vipl.BookProof.App.Editing;
global using Vipl.BookProof.SourceEditing;
global using Vipl.BookProof.App.Editing.Clipboard;
global using Vipl.BookProof.App.Dialogs;
#if SINGLE_VIEW
global using Vipl.BookProof.App.Print;
#else
global using PrintEngine = Vipl.BookProof.Print.PrintEngine;
#endif
global using Vipl.BookProof.App.Shell;
global using Vipl.BookProof.UI.Controls;
global using Vipl.BookProof.UI.Diagnostics;
global using Vipl.BookProof.UI.Dialogs;
global using Vipl.BookProof.UI.Localization;
global using Vipl.BookProof.UI.Themes;
global using static Vipl.BookProof.Ribbon.Rendering.RibbonControls;
global using static Vipl.BookProof.UI.Controls.StudioControls;
global using static Vipl.BookProof.UI.Dialogs.DialogForms;
global using Vipl.BookProof.App.Status;
global using Vipl.BookProof.App.References;
#if BOOKPROOF_REFERENCES
global using Vipl.BookProof.References;
#endif
#if BOOKPROOF_ZOTERO
global using Vipl.BookProof.Zotero;
#endif
global using Vipl.BookProof.Review;
global using Vipl.BookProof.Review.Localization;
global using Vipl.BookProof.Markup;
global using Vipl.BookProof.App.Files;
global using Vipl.BookProof.Preparation;
global using Vipl.BookProof.EpubStructure;
global using Vipl.BookProof.EpubStructure.Localization;
global using Vipl.BookProof.RichContent;
global using Vipl.BookProof.RichContent.Localization;
global using Vipl.BookProof.Reading;
global using Vipl.BookProof.Reading.Localization;
global using Vipl.BookProof.SourceEditing.Localization;
global using Vipl.BookProof.DocumentSurfaces;
global using Vipl.BookProof.EditorSurfaces;
global using Vipl.BookProof.DocumentSurfaces.Localization;
global using Vipl.BookProof.PdfEvidence;
global using Vipl.BookProof.PdfEvidence.Localization;
global using WorkerSlots = Vipl.BookProof.Modules.WorkerSlots;
global using Vipl.BookProof.Findings.Localization;
global using Vipl.BookProof.Navigation;
global using Vipl.BookProof.Navigation.Localization;
global using Vipl.BookProof.StyleEngine;
global using Vipl.BookProof.DocumentModel;
global using Vipl.BookProof.ReviewEngine;
global using Vipl.BookProof.Projects;
global using Vipl.BookProof.Validation;
global using Vipl.BookProof.WorkspaceModel;
global using Vipl.BookProof.Projection;
global using Vipl.BookProof.SourceModel;
global using Vipl.BookProof.BookModel;
global using Vipl.BookProof.TextComparison;
