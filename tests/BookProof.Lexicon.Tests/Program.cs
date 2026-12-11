using System.Globalization;
using Vipl.BookProof.Lexicon.Tests;

CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

return await LexiconChecks.RunAsync();
