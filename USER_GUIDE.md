# C++ to C# (.NET Framework 4.8) Converter — User Guide

The **C++ to C# (.NET Framework 4.8) Converter Utility** is a desktop (WinForms) and command-line migration tool built on **.NET Framework 4.8 (C# 7.3)** with zero external NuGet dependencies. It converts standalone C/C++ files or entire Visual C++ project trees (`.h`, `.hpp`, `.hh`, `.hxx`, `.cpp`, `.cc`, `.cxx`, `.c`) into ready-to-compile C# projects with a managed runtime compatibility layer and automated Roslyn verification.

---

## Table of Contents

1. [Prerequisites & Building](#1-prerequisites--building)
2. [Launching the Utility](#2-launching-the-utility)
3. [Single / Paired File Conversion Mode](#3-single--paired-file-conversion-mode)
4. [Bulk Folder Conversion & Compile Check Mode](#4-bulk-folder-conversion--compile-check-mode)
5. [Reviewing Logs, Diagnostics & Error Summaries](#5-reviewing-logs-diagnostics--error-summaries)
6. [Command-Line Interface (CLI) Reference](#6-command-line-interface-cli-reference)
7. [Generated Output Structure](#7-generated-output-structure)
8. [Understanding `// TODO` Markers & Manual Review Areas](#8-understanding--todo-markers--manual-review-areas)
9. [Troubleshooting Common Scenarios](#9-troubleshooting-common-scenarios)

---

## 1. Prerequisites & Building

- **Operating System:** Windows (Desktop GUI uses WinForms; CLI works from Command Prompt / PowerShell).
- **Target Framework:** .NET Framework 4.8 (`v4.8`).
- **Compiler Check Support:** Visual Studio Build Tools / Visual Studio (auto-detects Roslyn `csc.exe` across VS installations, including WOW64 `ProgramW6432`) with automatic fallback to `.NET Framework 4.8 CSharpCodeProvider`.

To build from source:

1. Open `CppToCSharpConverter.sln` in Visual Studio and select **Build -> Build Solution** (`Debug` or `Release`), or run MSBuild from a Developer Command Prompt:
   ```cmd
   msbuild CppToCSharpConverter.sln /t:Build /p:Configuration=Debug
   ```
2. The executable is generated under `CppToCSharpConverter\bin\Debug\CppToCSharpConverter.exe` (or `bin\Release\`).

---

## 2. Launching the Utility

- **Desktop GUI:** Double-click `CppToCSharpConverter.exe` or run it with no command-line arguments:
  ```cmd
  CppToCSharpConverter.exe
  ```
- **Command-Line Mode:** Pass CLI flags such as `--folder` or `--file` (see [Section 6](#6-command-line-interface-cli-reference)).

---

## 3. Single / Paired File Conversion Mode

Use the **Single / Paired File Conversion** tab to inspect, test, or convert individual C++ headers and implementations interactively.

![Single / Paired File Conversion Mode](docs/images/01-single-file-conversion.png)

### Step-by-Step Instructions

1. **Load C++ Input:**
   - Click **Browse...** next to **Header (.h/.hpp):** or **Source (.cpp/.c):**, or paste C++ code directly into the **C++ Implementation (.cpp)** and **C++ Header (.h)** editor tabs.
   - **Auto-Pairing:** When you browse for a `.h`/`.hpp` file while the source box is empty, the utility automatically looks for a matching `.cpp` file in the same folder and loads it (and vice versa when browsing for a `.cpp` file).
2. **Switch Between `.cpp` and `.h` Editors:**
   - Click the **C++ Header (.h)** tab to inspect or edit macros, `#if` conditionals, structs, enums, and class declarations alongside the implementation.

![Header Tab View in Single File Mode](docs/images/02-single-file-header-tab.png)

3. **Configure Options:**
   - **Namespace:** Enter the target C# namespace (defaults to `ConvertedCpp`).
   - **Structs as C# classes (pointer-safe):** *(Checked by default)* Maps C++ `struct` types to C# reference `class`es with deep-copy `.Clone()` methods so pointer parameters (`Struct*`) and value-copy semantics behave safely.
   - **Map ATL COLUMN_MAP:** *(Checked by default)* Translates `BEGIN_COLUMN_MAP` / `COLUMN_ENTRY*` macros into `DbColumnMapping` metadata and `PopulateFromDataReader(IDataReader)` binding helpers.
4. **Convert:**
   - Click **Convert to C#**. Generated C# code appears in the right-hand **Generated C# (.NET Framework 4.8) Output** pane, and the status label reports how many `TODO` markers (if any) were emitted.
5. **Verify or Export:**
   - **Quick Compile Check:** Compiles the generated C# output together with an in-memory `CppRuntime.cs` via Roslyn (or CodeDom fallback) and displays any compiler diagnostics in a summary popup.
   - **Copy C#:** Copies the generated code to the Windows clipboard.
   - **Save .cs File...:** Prompts for a destination path and writes UTF-8 `.cs` output.

---

## 4. Bulk Folder Conversion & Compile Check Mode

Use the **Bulk Folder Conversion & Compile Check** tab to migrate an entire C++ codebase, Visual C++ solution, or multi-project directory. Cross-file headers are indexed first so inheritance hierarchies, free functions, global variables, `#define` constants, typedefs, enums, and overload/reference signatures resolve across all files.

![Bulk Folder Conversion & Compile Check](docs/images/03-bulk-conversion-log.png)

### Step-by-Step Instructions

1. **Select Input & Output Folders:**
   - Click **Browse...** next to **C++ Source Folder:** and pick the root directory containing your `.h`/`.cpp` files (and optional `.vcxproj` files).
   - **Output C# Folder:** auto-fills with `<SourceFolder>\ConvertedCSharp` (and updates **Project Name** / **Root Namespace** based on the folder name), or browse to choose a custom output location.
2. **Choose Conversion Options:**
   - **Pair matching .h + .cpp into single .cs:** *(Default: Checked)* Combines `<Name>.h` and `<Name>.cpp` in the same relative subfolder into one `<Name>.cs` file.
   - **Scan .vcxproj files only:** *(Default: Unchecked)* When checked, discovers only `<ClCompile>` and `<ClInclude>` files referenced by `.vcxproj` files under the input folder, rather than walking every file on disk. Preprocessor symbols in `<PreprocessorDefinitions>` inside `.vcxproj` files are always collected automatically.
   - **Generate CppRuntime.cs:** *(Default: Checked)* Emits the managed runtime compatibility file (`CppPointer<T>`, `CDataSource`/`CSession`/`CCommand<T>` backed by `System.Data.OleDb`, `CString`/Win32/CRT/MFC helpers) into the output root.
   - **Generate ready-to-open .csproj (.NET 4.8) & .sln:** *(Default: Checked)* Writes a `.csproj` targeting `.NET Framework 4.8` (`C# 7.3`) and matching `.sln` file ready to open in Visual Studio.
   - **Run automated C# compile check on batch:** *(Default: Checked)* Compiles all generated files after emission, populates the diagnostics grid and error summary, and exports `CompileReport.txt` and `CompileReport.csv`.
   - **Generate stubs for missing external base classes:** *(Default: Unchecked)* Emits `ExternalBaseStubs.g.cs` containing empty placeholder classes for external base classes whose headers were not included in the input batch.
3. **Run & Monitor Progress:**
   - Click **Start Bulk Conversion**. The progress bar tracks **Scanning -> Pass 1/3 (Headers) -> Pass 2/3 (Implementations) -> Pass 3/3 (C# Emission) -> Project Gen -> Compile Check**.
   - Click **Cancel** at any time to abort cleanly.
4. **Open Outputs:**
   - **Open Output Folder:** Opens the generated C# folder in Windows Explorer.
   - **Open Compile Report:** Opens `CompileReport.txt` in your default text viewer.

---

## 5. Reviewing Logs, Diagnostics & Error Summaries

After a bulk run completes, three tabs display detailed results:

### A. Conversion Log Tab
Shows elapsed time, unit counts (`Succeeded / Total`), total `TODO` markers, generated `.csproj`/`.sln` paths, and per-unit conversion status (`[OK]` or `[FAIL]`)—as shown in the bulk screenshot above.

### B. Compile Errors & Warnings Tab
Displays every compiler diagnostic returned by Roslyn / CodeDom in a structured table (`Severity`, `Code`, `File`, `Line`, `Col`, `Message`).

![Compile Errors & Warnings Grid](docs/images/04-bulk-compile-diagnostics.png)

- Use **Filter by Code** (dropdown populated with `ALL` plus each diagnostic code sorted by frequency) to focus on one error category at a time.
- Uncheck **Errors only (hide warnings)** if you also want to review compiler warnings (such as unused C++ local variable `CS0219` warnings).

### C. Error Summary (By Code) Tab
Displays the exact compiler executable used, overall `PASSED (0 Errors)` / `FAILED` verdict, error and warning totals, full paths to `CompileReport.txt` and `CompileReport.csv`, and an aggregated breakdown grouped by compiler error code.

![Error Summary By Code Tab](docs/images/05-bulk-error-summary.png)

---

## 6. Command-Line Interface (CLI) Reference

Passing arguments to `CppToCSharpConverter.exe` runs the converter headlessly without launching the WinForms UI.

### Bulk Folder Conversion
```cmd
CppToCSharpConverter.exe --folder "D:\Projects\EDS\Main\Run-Projects" --out "D:\Output\RunProjectsNet48" --ns "Run_Projects" --project "Run_Projects_Net48"
```

### Single File Conversion
```cmd
CppToCSharpConverter.exe --file "C:\Src\Worker.cpp" --out "C:\Out\Worker.cs" --ns "MyApp" -D WIN64
```

### CLI Options Table

| Flag | Short | Argument | Description |
|---|---|---|---|
| `--folder` | `-d` | `<path>` | Input root folder to convert in bulk mode. |
| `--file` | `-f` | `<path>` | Single `.cpp` / `.h` / `.hpp` file to convert standalone. |
| `--out` | `-o` | `<path>` | Output directory (for `--folder`, defaults to `<src>\ConvertedCSharp`) or output `.cs` file (for `--file`, defaults to `.cs` next to input). |
| `--ns` / `--namespace` | | `<name>` | Root C# namespace (defaults to `ConvertedCpp`). |
| `--project` | | `<name>` | Generated `.csproj` / `.sln` project name (defaults to `ConvertedCppProject`). |
| `--define` | `-D` | `<MACRO>` or `K=V` | Adds a preprocessor symbol definition (repeatable). |
| `--vcxproj-only` | | *(none)* | Only convert files referenced by `.vcxproj` projects in `--folder`. |
| `--no-csproj` | | *(none)* | Skips `.csproj` and `.sln` generation. |
| `--no-compile` | | *(none)* | Skips automated batch Roslyn / CodeDom compile check. |
| `--stubs` | | *(none)* | Generates `ExternalBaseStubs.g.cs` for unresolved base classes. |
| `--edsdb-stubs` | | *(none)* | Enables `--stubs` plus legacy `EdsDb` base-class helper stubs. |

**Exit Codes:** Returns `0` when all files convert with zero conversion failures (`FailedCount == 0`), or `1` if a file conversion fails.

---

## 7. Generated Output Structure

A typical bulk conversion output folder looks like this:

```text
OutputFolder/
├── ConvertedCppProject.csproj     # Ready-to-open .NET Framework 4.8 project (C# 7.3)
├── ConvertedCppProject.sln        # Visual Studio solution targeting ConvertedCppProject
├── CppRuntime.cs                  # Managed runtime support (CppPointer<T>, CppPair, OleDb, Win32/MFC shims)
├── ExternalBaseStubs.g.cs         # Optional placeholder base classes (when --stubs is enabled)
├── CompileReport.txt              # Human-readable compiler report
├── CompileReport.csv              # CSV diagnostics report (Severity, ErrorCode, FileName, Line, Col, Message, FullPath)
└── <RelativeSubfolder>/
    └── <UnitName>.cs              # Paired .h + .cpp converted into namespace <RootNamespace>.<Subfolder>
```

Notes:
- Precompiled header files (`stdafx`, `pch`, `targetver`) and build/VCS folders (`bin`, `obj`, `Debug`, `Release`, `.git`, `.vs`, `packages`, `ConvertedCSharp`) are automatically skipped during discovery.
- If multiple converted units define a `main()` entry point, `CsprojGenerator` automatically sets `<StartupObject>` in the `.csproj` (and passes `/main:` during batch compilation) so all modules compile cleanly together without `CS0017`.

---

## 8. Understanding `// TODO` Markers & Manual Review Areas

Whenever the converter encounters a low-level or unmappable C++ construct, it emits an inline comment marked `// TODO [CppToCSharp]: ...` and increments the TODO counter:

- **Inline assembly / `goto` / variadic / `setjmp`:** Marked for manual review (`asm`, `__asm`, `goto`, `va_list`, `va_start`, `va_arg`, `setjmp`, `longjmp`).
- **Complex multi-statement function-like macros:** Simple expression macros (like `#define SQR(x) ((x) * (x))`) are expanded inline across headers and sources automatically; complex statement/loop macros remain flagged with a `TODO` comment.
- **Unresolved external declarations:** Functions or base classes declared in third-party headers not supplied in the input folder.
- **Custom operator overloads not native to C#:** E.g., complex `operator()` or `operator=` patterns are emitted as named methods (`Invoke`, `Assign`) with a `TODO`.

---

## 9. Troubleshooting Common Scenarios

- **Batch compile reports `CS0246` for missing base classes:**
  Enable **Generate stubs for missing external base classes** (`--stubs`) if base class headers reside outside the selected folder, or copy the parent folder containing those headers as the C++ Source Folder.
- **Code inside `#ifdef CUSTOM_FLAG` was skipped:**
  Verify the macro is defined in a `.vcxproj` `<PreprocessorDefinitions>` element under the input root, or pass it explicitly via CLI `--define CUSTOM_FLAG` (`-D CUSTOM_FLAG=1`).
- **Single-file conversion misses symbols from another header:**
  Single-file mode indexes only the loaded `.h` and `.cpp`. Use **Bulk Folder Conversion** when files depend on shared project headers, enums, typedefs, or global functions defined in other files.
- **Compile check shows Roslyn missing (`In-Process CSharpCodeProvider` used):**
  Ensure Visual Studio / MSBuild Tools are installed so `csc.exe` (supporting C# 7.3) is located automatically. CodeDom fallback targets .NET Framework 4.0 C# 5 syntax where C# 7.3 features may warn or fail.
