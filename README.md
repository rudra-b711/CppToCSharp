# C++ to C# (.NET Framework 4.8) Converter Utility

A desktop (WinForms) and CLI utility built on **.NET Framework 4.8 (C# 7.3)** with zero third-party NuGet dependencies. Open `CppToCSharpConverter.sln` in Visual Studio and build directly.

## Key Capabilities

1. **Single / Paired File Mode**
   - Convert standalone `.cpp`/`.h`/`.hpp` files or automatically pair matching `.h` + `.cpp` files into one clean C# class file.
   - Live side-by-side preview, quick clipboard copy, `.cs` export, and one-click Quick Compile Check.

2. **Bulk Folder Conversion Mode**
   - Two-pass cross-file symbol indexing (headers first -> implementations merged -> C# emitted) so inheritance hierarchies, nested structs, typedefs, enums, and virtual/override relationships resolve across the whole codebase.
   - Optional `.vcxproj` filtering (convert only files referenced by Visual C++ project files).
   - Preserves folder hierarchy as sub-namespaces and automatically skips `stdafx`, `pch`, `bin`, `obj`, and the output directory.
   - Generates `CppRuntime.cs` (safe managed `CppPointer<T>`, `CppRuntime.StrNCpy`, `NewArray<T>`, `DbColumnMapping`, `CppFileStream`, etc.).
   - Generates a ready-to-open **`.csproj` targeting .NET Framework 4.8 (`v4.8`, C# 7.3)** and matching **`.sln`** inside the output folder.
   - Runs an **automated C# compile check** across the entire batch (auto-detecting Visual Studio's Roslyn `csc.exe` with automatic fallback to .NET Framework `CSharpCodeProvider`), populates a filterable error grid, groups errors by CS error code, and exports `CompileReport.txt` and `CompileReport.csv`.

3. **CLI Automation**
   ```cmd
   CppToCSharpConverter.exe --folder "C:\Path\To\CppSrc" --out "C:\Path\To\Out" --ns "EdsDb" --project "EdsDbNet48"
   CppToCSharpConverter.exe --file "BldgGridLabels.cpp" --out "BldgGridLabels.cs" --ns "EdsDb"
   ```
