using Vipl.BookProof.Reading.Contracts;

// #671. Exercise the same scenarios after trimming without shipping the test host.
await ReadingContractSuite.ReadAsync();

await ReadingContractSuite.RoundTripAsync();

await ReadingContractSuite.FollowNoteAsync();

await ReadingContractSuite.FollowPageAsync();

await ReadingContractSuite.CheckOutput();

await ReadingContractSuite.CheckNativeLibraries();

await ReadingContractSuite.CheckFonts();

await ReadingContractSuite.CheckTranslations();
