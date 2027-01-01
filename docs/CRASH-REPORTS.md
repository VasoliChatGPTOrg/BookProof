# Local crash reports

BookProof installs reporting before normal application startup and wraps its
entire desktop entry point in a top-level exception handler. The Avalonia UI
dispatcher and unhandled managed background-thread exceptions also write reports.
Unobserved faulted tasks are reported as non-terminating errors.

A failure that terminates BookProof writes a crash report named
`BookProof-crash-YYYYMMDD-HHMMSS-fff-PID-unique-id.txt`. A failure BookProof
recovers from (an unexpected error in a command or workspace operation, or an
unobserved faulted task) writes an error report named
`BookProof-error-YYYYMMDD-HHMMSS-fff-PID-unique-id.txt`; its title is
`BookProof error report` and it says `Process terminating: False`. Reports are
written:

- Windows/Linux: beside the application executable.
- macOS bundles: beside `BookProof.app`, rather than inside the app bundle.
- If the application folder cannot be written: the system local application-data
  directory, under `BookProof/CrashReports`.
- Last fallback: the system temporary directory, under `BookProof/CrashReports`.

The report contains UTC time, application version/build identity, OS/runtime and
architecture, process/thread identifiers, failure origin, and the exception's
complete stack trace including inner exceptions. The header omits the installation path.
Exception messages and stack traces can still contain paths. Reports stay local and the reporter
does not upload them, copy books, or enumerate environment variables.

The writer flushes the report before returning. The same exception reaching both
the dispatcher and main handler does not create duplicate reports.

Recovered errors are grouped per process by origin and complete exception text,
including the stack and inner exceptions. The reporter keeps that text for grouping
without retaining the exception object or its attached data. When scrolling or refreshing repeats
the same failure, its single error report counts the occurrences and records the
first and latest UTC times. The report is rewritten, beside itself first and then
replaced, when its count reaches a power of two and again at process exit, so N
repetitions flush about log2(N) writes rather than N files. A different failure
or origin keeps its own error report. A recovered exception that later
terminates the process still writes its own complete crash report. A failed
report write cannot hide or replace the original error. Fatal managed errors
still exit rather than continuing an editor session whose state may be damaged.
An unobserved task report does not force application shutdown.

Operating-system kills, power loss, and native faults that bypass the .NET
exception machinery cannot be caught by this managed handler. Native dump-based
diagnosis is a separate mechanism.

Verification uses isolated child processes for startup, UI dispatcher, unhandled
thread, unobserved task, and blocked application-directory scenarios. These tests
do not deliberately crash the running editor or alter books.
