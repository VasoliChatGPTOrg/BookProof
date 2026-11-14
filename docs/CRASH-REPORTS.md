# Local crash reports

BookProof installs reporting before normal application startup and wraps its
entire desktop entry point in a top-level exception handler. The Avalonia UI
dispatcher and unhandled managed background-thread exceptions also write reports.
Unobserved faulted tasks are reported as non-terminating errors.

The primary report is named
`BookProof-crash-YYYYMMDD-HHMMSS-fff-PID-unique-id.txt`:

- Windows/Linux: beside the application executable.
- macOS bundles: beside `BookProof.app`, rather than inside the app bundle.
- If the application folder cannot be written: the system local application-data
  directory, under `BookProof/CrashReports`.
- Last fallback: the system temporary directory, under `BookProof/CrashReports`.

The report contains UTC time, application version/build identity, OS/runtime and
architecture, process/thread identifiers, failure origin, and the exception's
complete stack trace including inner exceptions. Reports stay local; the reporter
does not upload them, copy books, or enumerate environment variables.

The writer flushes the report before returning. The same exception reaching both
the dispatcher and main handler does not create duplicate reports. A failed
report write cannot hide or replace the original error. Fatal managed errors
still exit rather than continuing an editor session whose state may be damaged.
An unobserved task report does not force application shutdown.

Operating-system kills, power loss, and native faults that bypass the .NET
exception machinery cannot be caught by this managed handler. Native dump-based
diagnosis is a separate mechanism.

Verification uses isolated child processes for startup, UI dispatcher, unhandled
thread, unobserved task, and blocked application-directory scenarios. These tests
do not deliberately crash the running editor or alter books.
