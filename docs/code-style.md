# Wisko code style guide

The conventions Wisko's C# already follows, written down. Measured on the first-party code
(406 product files): where the code is consistent, this guide states what it does; where it is not, the guide says
which form new code uses. Do not reformat existing code only to match it: change style where you change code.

## Files and layout

- A file is named after its main type. Small companion types (an enum, a record, a helper the main type alone uses)
  may share its file (`ParticleSystem.cs` holds `ParticleFrameMode`); anything used more widely gets its own file. A
  large class is split into partial files named `Type.Area.cs` (`Renderer.ExportWindow.cs`, `GuiRuntime.Pointer.cs`).
- File-scoped namespaces (`namespace Wisko.Engine.Export;`), matching the folder: all 406 product files do.
- Four spaces, no tabs; braces on their own lines (Allman); a blank line between members.
- Lines up to 120 characters. Longer lines exist (about 4.5% of product lines), mostly long signatures, string
  literals and generated bindings; wrap new code at 120.
- `using` directives at the top, outside the namespace, with no unused ones (the SDK analyzers check this; see below).
- In the engine, `Wisko.Engine.Math` hides `System.Math`: write `global::System.Math.Max(...)` or `MathF`, not a
  `using` alias.
- Text files are UTF-8 without a byte order mark. Git stores LF; a Windows checkout has CRLF.

## Names

| What | Form | Example |
|---|---|---|
| Types, methods, properties, events, enum members | PascalCase | `ExportValidator`, `TryRestoreOver`, `IsRunning` |
| Constants and `static readonly` fields | PascalCase | `MaxChars`, `ReservedNames` |
| Private instance fields | `_camelCase` | `_listenerRight` |
| Parameters and locals | camelCase | `projectRoot`, `inventory` |
| Interfaces | `I` + PascalCase | `IUniversalBackend` |
| Try-pattern methods | `TryX(..., out ...)`, returning whether it worked | `TryParseVersion` |

- Names say what a thing is in the game or the editor (`Part`, `Workspace`, `Play session`), not how it is stored.
- Prefer a short, exact name to a long one; avoid vague names (`data`, `manager`, `helper`) when a real one exists.
- Never rename for style alone what something outside the C# code depends on: Lua names, serialized JSON keys, asset
  and project identifiers, command-line options, log tags that tests read, and test section names that docs quote.

## Comments

- A comment says **why**: a decision, a platform or graphics convention, a threading or ownership rule, a security
  boundary, a compatibility constraint, a workaround and what it works around. The code says what.
- Public and internal members get a one-sentence `<summary>` when the name alone does not say what they are for.
  Document contracts: what null means, what is thrown, who owns what is returned.
- Keep comments true: when you change code, change its comments. A wrong comment is worse than none.
- Not in comments: which change added the code (that is in Git), the next line's
  action restated, conversational filler, decorative banners. A section marker in a long file is one line:
  `// ---- name` or a short comment.
- Version notes belong in comments only where they explain compatibility: "optional, absent in files written before
  1.0.0", "as before 1.0.0".
- XML documentation must build without warnings: escape `&` as `&amp;`, and `cref` only names that exist.

## Code

- Prefer clear code to clever code: early returns over deep nesting; a well-named local over a repeated expression;
  a plain loop where LINQ would hide the cost in a per-frame path.
- `var` when the type is obvious from the right-hand side or unimportant; the type when it helps the reader.
- Nullable reference types are on: no `!` without a reason the reader can see.
- Collection expressions (`[]`, `[a, b]`) and target-typed `new()` where they read well.
- No casts the compiler says are redundant; no values assigned and never read; no unused parameters on private methods.
- Per-frame code (rendering, physics steps, the Lua host calls, the GUI runtime) does not allocate without need:
  reuse lists, avoid LINQ and string building in the loop, and measure before and after a change meant to be faster.

## Errors and logging

- Catch the exceptions you expect, by type, with a filter when several apply:
  `catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)`.
- An empty `catch` is for best-effort work only (cleaning up a temporary file, a probe), and catches specific types.
  Never swallow an exception that means something failed for the person.
- Messages a person sees say what happened and what to do, without stack traces or local paths.
- Logs are console lines with an area tag: `Console.WriteLine($"[Export] ...")` (the editor and exported games mirror
  the console into their log files; see `Engine/Platform/ConsoleLogFile.cs`). Log once per event, never per frame.
  Errors go to the log once, where they are handled.
- Data written to files uses the invariant culture (`CultureInfo.InvariantCulture`, `FormattableString.Invariant`):
  this computer's locale must never change a saved number.

## Files and safety

- Save through `AtomicFile` (Engine/Platform): a failed save never leaves a half-written file.
- Paths from projects, scripts or exports are checked before use (see `WorkspacePaths`, `ProjectAssetPaths`); never
  follow links out of a project; never delete outside the folder an operation owns.
- Security protections (the Lua sandbox, its limits, path checks, export and installer safeguards) are not simplified
  without a regression check showing the same behaviour.

## Tests

- Checks are plain C# in `Tests/Wisko.Tests`: `report.Check("Area: what is true", condition, detail)`. The name states
  the behaviour, and the detail shows what was found when it fails.
- A change keeps both suites passing (headless, and windowed with `--gui-smoke` on an undisturbed computer).
- Never weaken a check to make a change pass. A fixed defect gets a check that fails before the fix.

## Analyzers

The build has no warnings. To look deeper, build a scratch copy with the SDK's own analyzers raised, for example with
an `.editorconfig` that sets `dotnet_diagnostic.IDE0005.severity = warning` (and IDE0051, IDE0052, IDE0059, IDE0060,
IDE0004) and `-p:EnforceCodeStyleInBuild=true -p:GenerateDocumentationFile=true -p:AnalysisLevel=latest-recommended`.
Review each finding: an analyzer cannot see Lua bindings, reflection, serialization or platform-specific code.
