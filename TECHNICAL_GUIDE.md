# C++ to C# (.NET Framework 4.8) Converter — Developer Technical Guide

This guide documents the internal architecture, parsing/translation pipeline, symbol resolution rules, generated runtime layer, build verification infrastructure, and extension points of **CppToCSharpConverter**.

---

## Table of Contents

1. [Architecture Overview & Constraints](#1-architecture-overview--constraints)
2. [Solution & Module Map](#2-solution--module-map)
3. [Three-Pass Conversion Pipeline](#3-three-pass-conversion-pipeline)
4. [Lexical Utilities & Performance Rules (`CppTextUtils`)](#4-lexical-utilities--performance-rules-cpptextutils)
5. [Preprocessor & Macro Evaluator (`CppPreprocessor`)](#5-preprocessor--macro-evaluator-cpppreprocessor)
6. [Header & Implementation Parsers](#6-header--implementation-parsers)
7. [Cross-File Symbol Table (`ProjectSymbolTable`)](#7-cross-file-symbol-table-projectsymboltable)
8. [Type System & Semantics Mapping (`CppTypeMapper`)](#8-type-system--semantics-mapping-cpptypemapper)
9. [Statement & Expression Translator (`CppExpressionTranslator`)](#9-statement--expression-translator-cppexpressiontranslator)
10. [C# Code Emission (`CSharpCodeEmitter`)](#10-c-code-emission-csharpcodeemitter)
11. [Generated Managed Runtime (`CppRuntimeGenerator`)](#11-generated-managed-runtime-cppruntimegenerator)
12. [Project Generation & Compile Verification](#12-project-generation--compile-verification)
13. [Extending the Converter](#13-extending-the-converter)
14. [Testing & Verification Workflow](#14-testing--verification-workflow)
15. [Known Boundaries](#15-known-boundaries)

---

## 1. Architecture Overview & Constraints

| Constraint / Choice | Rationale |
|---|---|
| **.NET Framework 4.8 / C# 7.3 target** | Matches [CppToCSharpConverter.csproj](CppToCSharpConverter/CppToCSharpConverter.csproj) (`v4.8`, `LangVersion=7.3`). |
| **Zero third-party NuGet dependencies** | Uses only .NET Framework BCL assemblies (`System`, `System.Core`, `System.Data`, `System.Drawing`, `System.Windows.Forms`, `System.Xml`, `System.Xml.Linq`, `Microsoft.CSharp`). No external `libclang` / NuGet restore required. |
| **C# 5-compatible source & emitted runtime** | Keeping `Core/`, `Models/`, and emitted `CppRuntime.cs` free of C# 6+ syntax in internal code ensures `PowerShell` `Add-Type` and .NET 4.0 `CSharpCodeProvider` fallback can compile directly without Roslyn. |
| **Line-preserving structural translation** | Preprocessing preserves physical line numbers; body translation preserves comments and flags unsupported constructs with `// TODO [CppToCSharp]: ...` markers. |

---

## 2. Solution & Module Map

```text
CppToCSharpConverter.sln
└── CppToCSharpConverter/
    ├── Program.cs                        # WinForms GUI entry vs CLI dispatcher (RunCli)
    ├── MainForm.cs / MainForm.Designer.cs# Two-tab WinForms desktop UI + async compile check
    ├── Models/
    │   └── ConversionModels.cs           # Options, AST models, ProjectSymbolTable, diagnostics
    └── Core/
        ├── BatchConverter.cs             # 3-pass orchestrator, discovery, pairing, .vcxproj parsing
        ├── CppTextUtils.cs               # Literal normalization, delimiter matching, cached regex helpers
        ├── CppPreprocessor.cs            # #if/#ifdef/#elif evaluator, #undef, safe func-macro expansion
        ├── CppHeaderParser.cs            # Declarations, classes/structs, enums, ATL COLUMN_MAP, prototypes
        ├── CppImplementationParser.cs    # Out-of-line bodies, globals, local struct/enum hoisting
        ├── CppTypeMapper.cs              # C++/Win32/MFC/STL type mapping & ref/pointer inference
        ├── CppExpressionTranslator.cs    # Statement normalization, scoped locals, call/condition rewriting
        ├── CSharpCodeEmitter.cs          # C# file emission, companion interfaces, Clone(), Main() wrapper
        ├── CppRuntimeGenerator.cs        # Self-contained CppRuntime.cs (OleDb, CppPointer<T>, Win32/MFC)
        ├── CsprojGenerator.cs            # Net48 .csproj (with StartupObject) and .sln generation
        └── CSharpCompileChecker.cs       # Roslyn csc.exe auto-discovery, CodeDom fallback, TXT/CSV reports
```

---

## 3. Three-Pass Conversion Pipeline

`BatchConverter.ConvertBulkFolder` executes a deterministic multi-pass pipeline so forward references, base classes, overloaded methods, macros, and globals across different `.h`/`.cpp` files resolve before emitting C#.

```mermaid
flowchart LR
    D["Discovery (Recursive or .vcxproj + #defines)"] --> U["Pair .h + .cpp -> CppSourceUnit list"]
    U --> P1["Pass 1: Parse Headers -> ProjectSymbolTable"]
    P1 --> P2["Pass 2: Parse Implementations + Merge -> ProjectSymbolTable"]
    P2 --> P3["Pass 3: Emit .cs Files (CSharpCodeEmitter)"]
    P3 --> R["Emit CppRuntime.cs + Optional ExternalBaseStubs.g.cs"]
    R --> G["Generate .csproj & .sln (StartupObject if >1 Main)"]
    G --> C["CSharpCompileChecker (Roslyn csc.exe / CodeDom)"]
```

### Key Pipeline Details (`BatchConverter`)
- **File Discovery:**
  - `DiscoverFilesRecursively` walks all non-ignored directories (`bin`, `obj`, `.git`, `.vs`, `packages`, `Debug`, `Release`, `x64`, `x86`, `ConvertedCSharp`, and the output directory itself) and skips precompiled headers (`stdafx`, `pch`, `targetver`).
  - `DiscoverFilesFromVcxproj` reads `<ClCompile>` and `<ClInclude>` paths from every `*.vcxproj` under the root folder.
  - `CollectVcxprojPreprocessorDefinitions` extracts `<PreprocessorDefinitions>` from all `*.vcxproj` files regardless of discovery mode.
- **Unit Pairing & Namespacing:**
  - When `PairHeaderAndSourceFiles == true`, files are grouped by `(RelativeFolder, StemName)` into a `CppSourceUnit`.
  - `GetRelativeSubfolder` clamps `..` parent segments from `.vcxproj` includes into `External` so generated files never escape `outputFolder`.
  - `BuildNamespaceForFolder` appends sanitized subfolder segments to `RootNamespace`.
- **Macro Seed Propagation:** Both Pass 1 (`ParseHeader`) and Pass 2 (`ParseImplementation`) receive `symbols.Macros.Values` accumulated from earlier units so header-defined `#define` constants and simple expression macros expand in downstream headers and `.cpp` files.

---

## 4. Lexical Utilities & Performance Rules (`CppTextUtils`)

`CppTextUtils` handles low-level C++ lexical scanning safely outside strings and comments:

- **Compiled Regex Cache (`CompiledRegexCache`):**
  `ReplaceOutsideStringsAndComments` caches `new Regex(pattern, RegexOptions.Compiled)` in a `ConcurrentDictionary<string, Regex>`. **Developer rule:** Whenever adding regex-based token rewrites inside expression translation, either go through `ReplaceOutsideStringsAndComments` or declare `private static readonly Regex ...`—never construct `RegexOptions.Compiled` dynamically in hot paths.
- **Literal Chunking Caveat:**
  `ReplaceOutsideStringsAndComments` splits code around `"..."` string literals and comments, passing only *non-string* chunks to `evaluator`. **Important:** Patterns that intentionally span across a string literal (such as `.GetEnvironmentVariable("KEY")` or `(CString)" ("`) will not see the string text inside `codeChunk`; match those directly on the line and guard with `!CppTextUtils.IsInsideCommentOrString(s, idx)`.
- **`NormalizeCppStringAndCharLiterals`:**
  - Strips C++ prefixes `L""`, `u8""`, `u""`, `U""`, `L''`.
  - Converts C++11 raw strings `R"delim(...)delim"` into C# verbatim strings `@"..."` (doubling internal `"`).
  - Simplifies `& "lit" [0]` pointer idioms to `"lit"`.
  - Converts C trigraph escape `\?` to `?` (preventing C# `CS1009`).
  - Converts MSVC multi-character literals `'abc'` (such as `'(s)'`) into string literals `"abc"` (preventing `CS1012`), while keeping valid single-character and escape literals (`'\0'`, `'\\'`, `'\n'`).
- **Balanced Scanning Helpers:**
  - `FindMatchingDelimiter` skips strings, char literals, comments, raw strings, and C++14 digit separators (`1'000'000`).
  - `SplitTopLevel` splits parameters/initializers on a separator while optionally tracking `< >` template angle brackets via `FindMatchedAnglePositions` (distinguishing `<`/`>` in templates from comparison operators `<=`, `>=`, `<<`, `->`).

---

## 5. Preprocessor & Macro Evaluator (`CppPreprocessor`)

`CppPreprocessor.Preprocess` runs before header/implementation parsing and preserves line counts by blanking inactive conditional lines:

- **Default Environment Predefines:** `_WIN32=1`, `WIN32=1`, `__cplusplus=201103`, plus `.vcxproj` defines, `ConversionOptions.PreprocessorDefinitions`, and cross-unit `knownMacros`.
- **Directives Handled:**
  - Backslash (`\`) line continuations joined cleanly with trailing blank lines preserved.
  - `#ifdef`, `#ifndef`, `#if`, `#elif`, `#else`, `#endif`, `#undef`, `#include`, `#define`.
  - Nested conditional state machine using `Stack<BranchState>` (`Active`, `Inactive`, `AlreadySatisfied`).
- **Recursive-Descent `#if` / `#elif` Evaluator (`PreprocExprEvaluator`):**
  Supports full C preprocessor integer expression precedence: ternary `?:`, `||`, `&&`, bitwise `|` / `^` / `&`, equality `==`/`!=`, relational `<`/`<=`/`>`/`>=`, shifts `<<`/`>>`, `+`/`-`, `*`/`/`/`%`, unary `!`/`~`/`+`/`-`, parentheses, decimal/hex/suffix literals, `defined(SYM)` / `defined SYM`, and recursive macro value lookup.
- **Function-Like Macros:**
  `CanExpandFunctionMacro` permits expansion only for pure expression macros (single-expression body without `;`, `{`, `}`, `#`, control keywords, `...`, or blacklisted MFC/ATL/CRT macros in `DoNotExpandFuncMacros`). Safe macros are expanded in up to 4 passes (`ExpandFuncMacrosOnLine`) and marked `IsExpandedInline = true` so `CSharpCodeEmitter` omits noisy `// TODO` markers for them.

---

## 6. Header & Implementation Parsers

### `CppHeaderParser`
- Uses `FindNextTopLevelStatementDelimiter` (tracks `()`, `[]`, C++11 `{}` field/ctor initializers, and `=`) to iterate top-level declarations inside namespaces and `extern "C"` blocks.
- Recognizes:
  - `class` / `struct` (including `final`, `__declspec(...)`, multiple base classes, nested types/enums) and `typedef struct ... Alias;`.
  - `enum` / `enum class` / `enum struct` (with explicit underlying types and initializer expressions) and `typedef enum`.
  - `typedef` (including function pointer typedefs `typedef Ret (*Alias)(Args);` mapped to `std::function<...>`), `using Alias = ...;`, and `DEFINE_GUID(...)`.
  - ATL database column maps (`BEGIN_COLUMN_MAP(T)` / `COLUMN_ENTRY*`) stored in `cls.ColumnMap`.
  - Free-function prototypes (`LooksLikeMethodDeclaration` -> `TryParseTopLevelDeclaration` -> `AttachFreeFunctionPrototypeOrImpl`), preserving header default parameter values.
  - Member fields (multi-declarator splitting, array dimensions, bitfield width stripping, C++11 brace init `{val}`) and methods (constructors, destructors, operators, `virtual`, `= 0`, `override`, `= default`, `= delete`, initializer lists).

### `CppImplementationParser`
- Strips `BEGIN_MESSAGE_MAP ... END_MESSAGE_MAP` and `IMPLEMENT_DYNAMIC`/`DYNCREATE`/`SERIAL`/`OLECREATE`.
- Matches out-of-line method definitions (`Ns::Class<T>::Method(...)`) to header prototypes via `FindClassInUnit` and `FindMatchingMethodPrototype` (signature-aware overload resolution via `ProjectSymbolTable.ParametersMatch`, updating parameter names).
- Merges free-function implementations with header prototypes via `CppHeaderParser.AttachFreeFunctionPrototypeOrImpl` so header default parameter values survive into emitted C#.
- Parses file-scope globals and `static` class member definitions (`TryParseStaticMemberOrGlobal`), supporting multi-declarator globals (`CString dir, appsDir, ...;`), `[dims]`, pointers, and elaborated `struct`/`class`/`enum` prefixes.
- Post-passes inside `ParseImplementation`:
  1. `HoistAllLocalStructs`: Extracts local `struct`/`class` and local `enum` definitions out of function bodies into enclosing classes or `unit.HoistedStructs`.
  2. `DetectArrayAllocatedPointerFields`: Marks pointer fields assigned via `new T[n]` or freed via `delete[] field` as `IsAllocatedAsArray = true` so they emit as C# arrays `T[]`.

---

## 7. Cross-File Symbol Table (`ProjectSymbolTable`)

Populated in Pass 1 and Pass 2 (`RegisterUnit`), queried throughout Pass 3:

| Property / Method | Purpose |
|---|---|
| `Classes`, `StructNames`, `EnumNames`, `Typedefs` | Type resolution across headers and subfolders. |
| `ShouldAttachConstantsToSingleClass` / `GetConstantOwnerName` | Attaches unit `#define`s and file constants to a single class when no module members exist, or to `<Stem>Module`. |
| `GlobalConstantOwners`, `GlobalVariableOwners`, `GlobalVariableTypes` | Qualifies cross-file globals/constants and informs statement/condition translation of global types (e.g., `appsDir` as `string`). |
| `FreeFunctionOwners`, `FreeFunctionModels` | Qualifies cross-file free function calls and bare delegate arguments (`ExitHandler`) and exposes parameter lists for call-site rewriting. |
| `UnscopedEnumMembers` | Maps bare C++ unscoped enum enumerators (`COLOR_RED`) to qualified C# names (`Color.COLOR_RED`). |
| `CharArrayFieldSizes`, `FloatFieldNames` | Enables exact `sizeof(field)` resolution and `float` literal `f` suffixing across inheritance hierarchies. |
| `IsPureVirtualInterface` / `NeedsCompanionInterface` | Identifies pure-virtual abstract base classes inherited as secondary bases (index >= 1) and flags emission of companion `I<Name>` interfaces. |
| `LookupMethodCandidates` | Resolves method/free-function parameter signatures (checking receiver class hierarchy and free functions) for call-site rewriting. |
| `HasVirtualMethodInBaseChain`, `HasUnimplementedAbstractMethods`, `HasDestructorInBaseChain` | Drives `virtual` / `override` / `abstract` and `IDisposable` `Dispose()` inheritance emission. |

---

## 8. Type System & Semantics Mapping (`CppTypeMapper`)

`MapTypeInternal` normalizes qualifiers/calling conventions (`WINAPI`, `__stdcall`, `inline`, `struct`, `class`, `enum`), counts pointer depth (`*`), detects `&`/`&&`, separates *outer* `const` from interior template `const` via `StripTemplateAngleContents`, and expands `Typedefs`:

- **Primitives & Aliases:** Exact mappings for Win32/CRT/fixed-width types (`BOOL`->`bool`, `DWORD`/`UINT`/`ULONG`->`uint`, `HRESULT`->`int`, `TCHAR`/`wchar_t`->`char`, `HANDLE`/`HWND`->`IntPtr`, `GUID`/`IID`/`CLSID`->`Guid`, `CString`/`LPCSTR`/`LPCTSTR`/`std::string`->`string`, `LPVOID`->`object`, `FILE*`->`CppFileStream`).
- **References (`T&`):** Non-const lvalue references on parameters emit `ref` (excluded for `const T&`, rvalue `T&&`, and `void`).
- **Pointers (`T*`):**
  - `char*` / `wchar_t*` / `TCHAR*` -> `string` (unless detected as an incremented iterator in `DetectIteratedCharPointers`, which uses `CppPointer<char>`).
  - `void*` -> `object`, `FILE*` -> `CppFileStream`.
  - Value types & converted `struct`s (`T*`) -> `CppPointer<T>`.
  - Reference classes -> `T` (or `I<T>` when `NeedsCompanionInterface(T)` is true).
  - Double pointers (`T**`) -> `T[]`.
- **Containers & Smart Pointers:**
  - `vector`/`deque` -> `List<T>`, `map`/`unordered_map` -> `Dictionary<K,V>`, `set`/`unordered_set` -> `HashSet<T>`, `pair` -> `CppPair<T1,T2>`, `queue` -> `Queue<T>`, `stack` -> `Stack<T>`, `shared_ptr`/`unique_ptr`/`weak_ptr`/`CComPtr` -> `T`, `std::function<R(Args...)>` -> `Action<...>` / `Func<...>`.

---

## 9. Statement & Expression Translator (`CppExpressionTranslator`)

`TranslateMethodBody` processes each method body in stages:

1. **Pre-Analysis (`DetectIteratedCharPointers`):** Scans for `char*` local variables modified via `++`, `--`, `+=`, `-=`, or dereferenced via `*ptr` so they become `CppPointer<char>` backed by `CppRuntime.ToCharPointer` instead of immutable `string`.
2. **Statement Normalization (`NormalizeBodyStatements`):** Splits multi-statement lines (`;`), balances parentheses/brackets/brace-initializers across lines, and joins multi-line expressions via `EndsWithContinuationToken`, `StartsWithStreamOutput` (`cout`/`cerr`), and `NextNonEmptyLineStartsWithContinuation` (`<<`, `&&`, `||`, `?`, `:`, etc.).
3. **Scoped Variable Tracking (`ScopedLocalsView`):** Tracks block-scoped `{ ... }` local variable stacks initialized with parameters and class fields (`RegisterClassFieldsIntoScope`), falling back to `_symbols.GlobalVariableTypes` for cross-file globals.
4. **Statement-Level Rewrites (`TranslateStatementLine`):**
   - Strips elaborated keywords (`struct`/`class`/`enum`) on local declarations.
   - Normalizes whitespace around `.` / `->` (`command  .Format(...)` -> `command.Format(...)`).
   - Handles inline controls (`if (...) stmt;`, `else stmt;`).
   - Converts mutating `CString` statements (`.Format`, `.Replace`, `.MakeUpper`, `.MakeLower`, `.Trim*`, `.Empty()`, `.clear()`, `buffer[idx] = '\0'`).
   - Translates range-`for`, iterator `begin()`/`end()` `for` loops to `foreach`, `catch(...)`, `*p = val` dereference writes, `new char[n]` on `string`, `sizeof`, C-string/memory CRT statements (`strcpy_s`, `sprintf`, `memset`), multi-variable declarations, aggregate `{ a, b }` brace initializers (`new COORD(...)` / `new Type { Field = Val }`), `GUID` initializers, struct value-copy `.Clone()` wrapping, and `IntPtr`/`0`/`null` member assignments.
5. **Expression-Level Rewrites (`TranslateExpressionCore`):**
   - Named casts (`static_cast`, `reinterpret_cast`, `dynamic_cast` `as`) and C-style/Win32 casts (`TranslateCStyleAndWin32Casts`, `TranslateInlinePointerCasts`).
   - `RewriteMethodCallArguments`: Consults `LookupMethodCandidates` to inject call-site `ref`, wrap `CppPointer<T>.FromObject(...)`, cast unscoped enums to integral parameter types, and `.Clone()` struct value arguments.
   - Recursive condition normalization (`RewriteBooleanConditions` / `RewriteConditionClause`): Expands truthiness across `&&`, `||`, `!`, bitwise `&`, assignments in `if(...)` (`if (i = -999 && !NO_ABORT)`), `_chdir`, and `DeleteFile(...) == 0`.
   - STL, CRT, Win32, COM, and `cout`/`cerr` (`TranslateStreamOutputCore` preserving intermediate `endl` as `Environment.NewLine`).
6. **Switch Post-Pass (`FixSwitchFallthroughs`):** Handles both K&R and Allman `switch` blocks as well as inline `case X: stmt;` lines, inserting `goto case ...;` for non-empty fallthroughs and `break;` before `}` on non-jumping final sections (ignoring keywords inside string literals via `StripStringLiterals`).

---

## 10. C# Code Emission (`CSharpCodeEmitter`)

- **Using Directives & Namespace Ordering:** Emits standard BCL `using`s plus sorted `using`s for every subfolder namespace in `_symbols.AllNamespaces`.
- **Module Class Generation:** Free functions, global variables, `#define` constants, file constants, and hoisted structs emit inside `<Stem>Module` (`public static class`) unless `ShouldAttachConstantsToSingleClass` is true.
- **Shadowing & Cross-File Qualification (`QualifyCrossFileSymbols`):**
  Checks locals/parameters, class hierarchy members, **current-unit** declarations (`_currentUnitLocalConstants`, `_currentUnitLocalVariables`, `_currentUnitLocalFreeFunctions`), then cross-file owners—covering both call expressions `Fn(...)` and bare callback/delegate arguments (`SetConsoleCtrlHandler(ExitHandler, true)`).
- **Classes, Interfaces & Value Structs:**
  - Companion `I<Name>` interfaces generated before pure-virtual abstract classes when inherited as secondary bases.
  - Converted `struct` classes receive `public <Name> Clone()` using `MemberwiseClone()` plus 1D array and nested-struct deep cloning (`EmitStructCloneMethod`).
  - ATL `COLUMN_ENTRY` maps emit `DbColumnMappings` and `PopulateFromDataReader(IDataReader)`.
- **Entry Point Wrapper (`Main`):**
  Translates `int main(int argc, char* argv[])` into `public static int Main(string[] args)` preserving `argv[0]` via executing/entry assembly location and appending `return 0;` when `MainBodyAlwaysReturns` detects a missing fallback return path.

---

## 11. Generated Managed Runtime (`CppRuntimeGenerator`)

`CppRuntimeGenerator.GenerateRuntimeCode` emits a single zero-dependency `CppRuntime.cs` file inside `RootNamespace`:

- **Pointers & Pairs:** `CppPointer<T>` (index-tracked slice with `Value`, `[offset]`, `++`, `--`, `+`, `-`, `FromObject`, implicit `T[]`), `CppPair<T1, T2>` (mutable `.first`/`.second`), `CppFileStream`.
- **String & CRT Layer:** `SPrintf` (full `%flags width.precision spec` formatter matching `%2.2d`, `%s`, `%f`, `%x`, etc.), `SScanF`, `ToCharPointer` / `FromCharPointer`, `StrLen`/`StrCmp`/`StrNCmp`/`StrICmp`/`StrCpy`/`StrNCpy`/`StrCat`/`AToI`/`AToL`/`AToF`, `MemSet`/`MemCpy`, `SizeOf<T>`, `FMod`, plus `CppStringExtensions` (`Left`, `Right`, `Compare`, `CompareNoCase`).
- **ADO.NET `System.Data.OleDb` Backing:** `CDataSource`, `CSession`, `CCommand<TAccessor>` (invoking `PopulateFromDataReader` on row accessors via reflection), `CDBPropSet`, `CDBErrorInfo`, `IErrorInfo`, `DbColumnMapping`.
- **MFC & Win32 Shims:** `CFile`, `CStdioFile`, `CFileStatus`, `CFileFind` (backed by `Directory.GetFileSystemEntries`), `CTime` & `CTimeSpan` (with `strftime`-style `.Format`), `CList<T, TArg>` & `POSITION`, `COORD`, `STARTUPINFO`, `PROCESS_INFORMATION`, plus `EventWaitHandle`/`Process`-backed `CreateEvent`, `SetEvent`, `WaitForSingleObject`, `WaitForMultipleObjects`, `CreateProcess`, `TerminateProcess`, `CloseHandle`, `FormatMessage`, `System`, `ChDir`, `PutEnv`, `GetPid`, console helpers, and standard Win32/`errno` constants.
- **External Base Stubs (`GenerateExternalBaseStubs`):** Optionally generates placeholder classes in `ExternalBaseStubs.g.cs` for unresolved C++ base classes.

---

## 12. Project Generation & Compile Verification

- **`CsprojGenerator`:**
  - Generates a `.NET Framework 4.8` (`v4.8`, `C# 7.3`) `.csproj` referencing `System`, `System.Core`, `System.Data`, `System.Data.DataSetExtensions`, `System.Xml`, `System.Xml.Linq`, and `Microsoft.CSharp`.
  - Sets `<OutputType>Exe</OutputType>` if any unit emits `Main`, and sets `<StartupObject>` when more than one `Main` exists across the batch.
- **`CSharpCompileChecker`:**
  - Scans `%ProgramW6432%`, `%ProgramFiles%`, and `%ProgramFiles(x86)%` for Visual Studio installations ordered by `ParseVsFolderOrder` to locate Roslyn `csc.exe` (`MSBuild\Current\Bin\Roslyn\csc.exe`).
  - Compiles using `/langversion:7.3` (passing `/main:` when multiple entry points exist) with async stream reading to prevent deadlocks, falling back to `CSharpCodeProvider` if Roslyn is unavailable.
  - Writes `CompileReport.txt` and `CompileReport.csv` directly into the output root.

---

## 13. Extending the Converter

### Adding a New Primitive or STL Type Mapping
1. **Simple type alias:** Add the C++/Win32 identifier to `PrimitiveMap` in [CppTypeMapper.cs](CppToCSharpConverter/Core/CppTypeMapper.cs).
2. **Template container:** Add a `case` to `MapStlContainer` in [CppTypeMapper.cs](CppToCSharpConverter/Core/CppTypeMapper.cs).
3. **Value vs Reference semantics:** Check `IsPrimitiveOrValueType` (`CppTypeMapper.cs`) and uninitialized local handling (`uninitLocalMatch` in `CppExpressionTranslator.cs` and `ShouldAutoInstantiateMemberField` in `CSharpCodeEmitter.cs`).

### Adding a New Win32 / MFC / CRT API Mapping
1. **Implement the runtime helper** in [CppRuntimeGenerator.cs](CppToCSharpConverter/Core/CppRuntimeGenerator.cs) inside `class CppRuntime` (or as a standalone runtime class like `CStdioFile`), avoiding C# 6+ features so CodeDom/PowerShell compilation keeps working, and avoiding method names that shadow `System.*` without qualification.
2. **Add expression/statement translation** in [CppExpressionTranslator.cs](CppToCSharpConverter/Core/CppExpressionTranslator.cs):
   - Use `ReplaceOutsideStringsAndComments` for identifier-only rewrites (`(?<!\.)\bFuncName\s*\(`).
   - Use `ReplaceBalancedCall` or `Regex.Replace` + `IsInsideCommentOrString` when arguments contain string literals or nested calls that need `ref` / `out` injection.
   - If the API is used inside `if (...)` / `while (...)` without `!= 0`, handle it in `RewriteConditionClause`.

### Adding New Statement Rules
Place new statement-level patterns inside `TranslateStatementLine` ([CppExpressionTranslator.cs](CppToCSharpConverter/Core/CppExpressionTranslator.cs)) *before* the generic fallback `TrySplitTopLevelAssignment` and `TranslateExpressionCore` calls, and ensure any newly declared local variable calls `locals.SetLocal(varName, varInfo)` so downstream `ref`, `IsNull`, string, and enum casts know its type.

---

## 14. Testing & Verification Workflow

There is no external test framework dependency; end-to-end verification can be driven directly from PowerShell against `BatchConverter` and `MSBuild.exe`:

1. **Build the Converter Solution:**
   ```cmd
   msbuild CppToCSharpConverter.sln /t:Build /p:Configuration=Debug
   ```
2. **Run End-to-End Conversion + Roslyn Verification via CLI or PowerShell `Add-Type`:**
   - Convert test suites via `BatchConverter.ConvertBulkFolder` (or `CppToCSharpConverter.exe --folder ... --out ...`), assert `CompileResult.Succeeded == true`, and compile/execute runtime test assemblies in PowerShell (`Add-Type -Path CppRuntime.cs, <Unit>.cs`) or `MSBuild` on the generated `.sln`.
   - Always test both standalone single-class projects (such as `ATL` + `GUID` + `OleDb` suites), multi-folder `.vcxproj` projects (`ScanVcxprojOnly = true`, `GenerateExternalBaseStubs = true`), and multi-executable Win32/MFC folders (`D:\Projects\EDS\Main\Run-Projects`).

---

## 15. Known Boundaries

Because the converter operates textually/structurally without full C++ compiler semantic instantiation (`clang` / MSVC front-end):

- **Complex SFINAE / variadic templates & template specialization:** Partial template specialization, variadic parameter packs, and SFINAE expressions are not expanded.
- **Unmapped statement/multi-line preprocessor macros:** Function-like macros containing control flow (`if`, `while`, `return`, `;`, `{`, `}`) are flagged with `// TODO [CppToCSharp]` rather than expanded.
- **Arbitrary raw pointer arithmetic on un-tracked heap buffers:** Managed `CppPointer<T>` covers typed array/address-of slices and incremented `char*` iterators; arbitrary `void*` pointer arithmetic or union memory reinterpretation requires manual review.
- **UI/Dialog & COM GUI frameworks:** MFC message maps (`BEGIN_MESSAGE_MAP`), `DDX_*` dialog bindings, and `HINSTANCE`/GDI resource hooks are skipped or left as stubs for manual WinForms/WPF UI migration.
