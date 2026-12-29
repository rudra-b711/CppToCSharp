using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter.Core
{
    public class BatchConverter
    {
        private static readonly HashSet<string> HeaderExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".h", ".hpp", ".hh", ".hxx"
        };

        private static readonly HashSet<string> SourceExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cpp", ".cc", ".cxx", ".c"
        };

        private static readonly HashSet<string> IgnoredFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bin", "obj", ".git", ".vs", "packages", "Debug", "Release", "x64", "x86", "ConvertedCSharp"
        };

        /// <summary>
        /// Converts a standalone C++ file (or an explicit .h + .cpp pair) in memory.
        /// </summary>
        public FileConversionResult ConvertStandalone(string headerText, string sourceText, string stemName, ConversionOptions options)
        {
            var result = new FileConversionResult
            {
                InputDescription = stemName ?? "Standalone"
            };

            try
            {
                string rootNs = string.IsNullOrWhiteSpace(options.RootNamespace) ? "ConvertedCpp" : options.RootNamespace.Trim();
                var unit = new CppSourceUnit
                {
                    StemName = string.IsNullOrWhiteSpace(stemName) ? "ConvertedUnit" : stemName,
                    TargetNamespace = rootNs
                };
                var symbols = new ProjectSymbolTable();
                var headerParser = new CppHeaderParser();
                var implParser = new CppImplementationParser();

                if (!string.IsNullOrWhiteSpace(headerText))
                    headerParser.ParseHeader(headerText, unit, options.PreprocessorDefinitions);

                symbols.RegisterUnit(unit);

                if (!string.IsNullOrWhiteSpace(sourceText))
                    implParser.ParseImplementation(sourceText, unit, options.PreprocessorDefinitions);

                symbols.RegisterUnit(unit);

                var emitter = new CSharpCodeEmitter(symbols, options);
                int todos;
                result.GeneratedCode = emitter.EmitUnit(unit, rootNs, out todos);
                result.TodoCount = todos;
                result.Warnings.AddRange(unit.Warnings);
                result.Success = true;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.ErrorMessage = ex.Message;
            }

            return result;
        }

        /// <summary>
        /// Bulk-converts an entire directory (or .vcxproj referenced files) into C# .NET Framework 4.8,
        /// generates CppRuntime.cs, ready-to-open .csproj/.sln, and optionally runs an automated C# compile check.
        /// </summary>
        public BatchConversionResult ConvertBulkFolder(
            string inputFolder,
            string outputFolder,
            ConversionOptions options,
            IProgress<BatchProgressInfo> progress,
            CancellationToken cancellationToken)
        {
            var sw = Stopwatch.StartNew();
            var batchResult = new BatchConversionResult { OutputFolder = outputFolder };

            if (!Directory.Exists(inputFolder))
                throw new DirectoryNotFoundException("Input folder not found: " + inputFolder);

            Directory.CreateDirectory(outputFolder);
            string fullOutputNorm = Path.GetFullPath(outputFolder).TrimEnd(Path.DirectorySeparatorChar);

            Report(progress, 5, "Scanning", "Scanning C++ source and header files...");

            // Discover files and any .vcxproj preprocessor definitions
            List<string> allFiles = options.ScanVcxprojOnly
                ? DiscoverFilesFromVcxproj(inputFolder)
                : DiscoverFilesRecursively(inputFolder, fullOutputNorm);

            var vcxprojDefines = new HashSet<string>(StringComparer.Ordinal);
            if (options.PreprocessorDefinitions != null)
            {
                foreach (var d in options.PreprocessorDefinitions)
                    if (!string.IsNullOrWhiteSpace(d)) vcxprojDefines.Add(d.Trim());
            }
            CollectVcxprojPreprocessorDefinitions(inputFolder, vcxprojDefines);

            // Group into conversion units (pairing .h + .cpp by relative folder + stem name when enabled)
            List<CppSourceUnit> units = BuildSourceUnits(inputFolder, allFiles, options.PairHeaderAndSourceFiles);
            foreach (var u in units)
                u.TargetNamespace = BuildNamespaceForFolder(options.RootNamespace, u.RelativeFolder);
            batchResult.TotalUnitsProcessed = units.Count;

            // PASS 1: Parse all headers & build cross-file ProjectSymbolTable
            Report(progress, 15, "Pass 1/3", "Parsing headers and indexing project symbols (" + units.Count + " units)...");
            var symbols = new ProjectSymbolTable();
            var headerParser = new CppHeaderParser();
            var implParser = new CppImplementationParser();

            for (int i = 0; i < units.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var unit = units[i];
                if (!string.IsNullOrEmpty(unit.HeaderFilePath) && File.Exists(unit.HeaderFilePath))
                {
                    try
                    {
                        string headerCode = File.ReadAllText(unit.HeaderFilePath);
                        headerParser.ParseHeader(headerCode, unit, vcxprojDefines, symbols.Macros.Values);
                        symbols.RegisterUnit(unit);
                    }
                    catch (Exception ex)
                    {
                        unit.Warnings.Add("Header parse warning: " + ex.Message);
                    }
                }
            }

            // PASS 2: Parse all .cpp implementations and merge with header models
            Report(progress, 40, "Pass 2/3", "Parsing C++ implementations and merging method bodies...");
            for (int i = 0; i < units.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var unit = units[i];
                if (!string.IsNullOrEmpty(unit.SourceFilePath) && File.Exists(unit.SourceFilePath))
                {
                    try
                    {
                        string srcCode = File.ReadAllText(unit.SourceFilePath);
                        implParser.ParseImplementation(srcCode, unit, vcxprojDefines, symbols.Macros.Values);
                        symbols.RegisterUnit(unit);
                    }
                    catch (Exception ex)
                    {
                        unit.Warnings.Add("Implementation parse warning: " + ex.Message);
                    }
                }
                else
                {
                    symbols.RegisterUnit(unit);
                }
            }

            // PASS 3: Emit C# files
            Report(progress, 55, "Pass 3/3", "Translating logic and emitting C# (.NET Framework 4.8) files...");
            var emitter = new CSharpCodeEmitter(symbols, options);
            var generatedCsFiles = new List<string>();
            bool hasEntryPointMain = false;
            var entryPointTypes = new List<string>();

            for (int i = 0; i < units.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var unit = units[i];
                var fileRes = new FileConversionResult
                {
                    InputDescription = FormatUnitDescription(unit)
                };

                try
                {
                    string targetNs = BuildNamespaceForFolder(options.RootNamespace, unit.RelativeFolder);
                    int todos;
                    string csCode = emitter.EmitUnit(unit, targetNs, out todos);

                    if (csCode.IndexOf("static int Main(", StringComparison.Ordinal) >= 0
                        || csCode.IndexOf("static void Main(", StringComparison.Ordinal) >= 0)
                    {
                        hasEntryPointMain = true;
                        string modCls = CppTextUtils.MakeValidCSharpClassName(unit.StemName) + "Module";
                        entryPointTypes.Add(string.IsNullOrEmpty(targetNs) ? modCls : (targetNs + "." + modCls));
                    }

                    string outDir = string.IsNullOrEmpty(unit.RelativeFolder)
                        ? outputFolder
                        : Path.Combine(outputFolder, unit.RelativeFolder);
                    Directory.CreateDirectory(outDir);

                    string outFileName = CppTextUtils.MakeValidCSharpClassName(unit.StemName) + ".cs";
                    string outPath = EnsureUniquePath(Path.Combine(outDir, outFileName), generatedCsFiles);

                    File.WriteAllText(outPath, csCode, new UTF8Encoding(true));
                    generatedCsFiles.Add(outPath);

                    fileRes.OutputFilePath = outPath;
                    fileRes.GeneratedCode = csCode;
                    fileRes.TodoCount = todos;
                    fileRes.Warnings.AddRange(unit.Warnings);
                    fileRes.Success = true;

                    batchResult.SucceededCount++;
                    batchResult.TotalTodoCount += todos;
                }
                catch (Exception ex)
                {
                    fileRes.Success = false;
                    fileRes.ErrorMessage = ex.Message;
                    batchResult.FailedCount++;
                }

                batchResult.FileResults.Add(fileRes);

                int pct = 55 + (int)((i + 1) * 25.0 / Math.Max(1, units.Count));
                Report(progress, pct, "Emitting", "Converted: " + fileRes.InputDescription);
            }

            // Generate CppRuntime.cs
            if (options.GenerateRuntimeHelpers)
            {
                string runtimePath = Path.Combine(outputFolder, "CppRuntime.cs");
                File.WriteAllText(runtimePath, CppRuntimeGenerator.GenerateRuntimeCode(options.RootNamespace), new UTF8Encoding(true));
                generatedCsFiles.Add(runtimePath);
                batchResult.RuntimeHelperPath = runtimePath;
            }

            // Optional external base class placeholder stubs
            if (options.GenerateExternalBaseStubs)
            {
                string stubsCode = CppRuntimeGenerator.GenerateExternalBaseStubs(options.RootNamespace, symbols, options);
                if (!string.IsNullOrEmpty(stubsCode))
                {
                    string stubsPath = Path.Combine(outputFolder, "ExternalBaseStubs.g.cs");
                    File.WriteAllText(stubsPath, stubsCode, new UTF8Encoding(true));
                    generatedCsFiles.Add(stubsPath);
                }
            }

            string startupObject = entryPointTypes.Count > 1 ? entryPointTypes[0] : null;

            // Generate ready-to-open .csproj (targeting .NET Framework 4.8) and .sln
            if (options.GenerateCsproj)
            {
                Report(progress, 85, "Project Gen", "Generating ready-to-open .csproj (.NET Framework 4.8)...");
                string projName = string.IsNullOrWhiteSpace(options.ProjectName) ? "ConvertedCppProject" : options.ProjectName;
                batchResult.GeneratedCsprojPath = CsprojGenerator.GenerateNet48Csproj(
                    outputFolder, projName, options.RootNamespace, generatedCsFiles, hasEntryPointMain, startupObject);

                if (options.GenerateSolution)
                {
                    batchResult.GeneratedSolutionPath = CsprojGenerator.GenerateSolution(outputFolder, batchResult.GeneratedCsprojPath);
                }
            }

            // Automated C# compile check
            if (options.RunCompileCheck && generatedCsFiles.Count > 0)
            {
                Report(progress, 92, "Compile Check", "Running automated C# compile check across " + generatedCsFiles.Count + " files...");
                batchResult.CompileResult = CSharpCompileChecker.RunBatchCompileCheck(generatedCsFiles, outputFolder, hasEntryPointMain, startupObject, cancellationToken);
            }

            sw.Stop();
            batchResult.Elapsed = sw.Elapsed;
            Report(progress, 100, "Done", "Bulk conversion complete in " + sw.Elapsed.TotalSeconds.ToString("0.0") + "s.");
            return batchResult;
        }

        private List<string> DiscoverFilesRecursively(string rootFolder, string excludedOutputFolder)
        {
            var found = new List<string>();
            var stack = new Stack<string>();
            stack.Push(rootFolder);

            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                string fullDir = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar);
                if (string.Equals(fullDir, excludedOutputFolder, StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    foreach (var file in Directory.GetFiles(dir))
                    {
                        string ext = Path.GetExtension(file);
                        if (HeaderExtensions.Contains(ext) || SourceExtensions.Contains(ext))
                        {
                            // Skip precompiled header boilerplate stdafx.h / stdafx.cpp / pch.h / pch.cpp
                            string stem = Path.GetFileNameWithoutExtension(file);
                            if (string.Equals(stem, "stdafx", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(stem, "pch", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(stem, "targetver", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
                            found.Add(file);
                        }
                    }

                    foreach (var sub in Directory.GetDirectories(dir))
                    {
                        string name = Path.GetFileName(sub);
                        if (!IgnoredFolders.Contains(name))
                            stack.Push(sub);
                    }
                }
                catch { }
            }

            found.Sort(StringComparer.OrdinalIgnoreCase);
            return found;
        }

        private List<string> DiscoverFilesFromVcxproj(string rootFolder)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] vcxprojFiles = Directory.GetFiles(rootFolder, "*.vcxproj", SearchOption.AllDirectories);
            if (vcxprojFiles.Length == 0)
                return DiscoverFilesRecursively(rootFolder, string.Empty);

            foreach (var projFile in vcxprojFiles)
            {
                try
                {
                    string projDir = Path.GetDirectoryName(projFile);
                    XDocument doc = XDocument.Load(projFile);
                    foreach (var elem in doc.Descendants())
                    {
                        string local = elem.Name.LocalName;
                        if (local == "ClCompile" || local == "ClInclude")
                        {
                            XAttribute incAttr = elem.Attribute("Include");
                            if (incAttr != null && !string.IsNullOrWhiteSpace(incAttr.Value))
                            {
                                string full = Path.GetFullPath(Path.Combine(projDir, incAttr.Value));
                                if (File.Exists(full))
                                {
                                    string stem = Path.GetFileNameWithoutExtension(full);
                                    if (!string.Equals(stem, "stdafx", StringComparison.OrdinalIgnoreCase)
                                        && !string.Equals(stem, "pch", StringComparison.OrdinalIgnoreCase)
                                        && !string.Equals(stem, "targetver", StringComparison.OrdinalIgnoreCase))
                                    {
                                        found.Add(full);
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            var list = found.ToList();
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        private List<CppSourceUnit> BuildSourceUnits(string inputRoot, List<string> files, bool pairHeaderAndSource)
        {
            if (!pairHeaderAndSource)
            {
                var standalone = new List<CppSourceUnit>();
                foreach (var f in files)
                {
                    string relDir = GetRelativeSubfolder(inputRoot, f);
                    string ext = Path.GetExtension(f);
                    var unit = new CppSourceUnit
                    {
                        StemName = Path.GetFileNameWithoutExtension(f),
                        RelativeFolder = relDir,
                        HeaderFilePath = HeaderExtensions.Contains(ext) ? f : null,
                        SourceFilePath = SourceExtensions.Contains(ext) ? f : null
                    };
                    standalone.Add(unit);
                }
                return standalone;
            }

            var map = new Dictionary<string, CppSourceUnit>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                string relDir = GetRelativeSubfolder(inputRoot, f);
                string stem = Path.GetFileNameWithoutExtension(f);
                string key = Path.Combine(relDir, stem);
                string ext = Path.GetExtension(f);

                CppSourceUnit unit;
                if (!map.TryGetValue(key, out unit))
                {
                    unit = new CppSourceUnit
                    {
                        StemName = stem,
                        RelativeFolder = relDir
                    };
                    map[key] = unit;
                }

                if (HeaderExtensions.Contains(ext))
                    unit.HeaderFilePath = f;
                else if (SourceExtensions.Contains(ext))
                    unit.SourceFilePath = f;
            }

            var units = map.Values.ToList();
            units.Sort((a, b) => string.Compare(a.StemName, b.StemName, StringComparison.OrdinalIgnoreCase));
            return units;
        }

        private static void CollectVcxprojPreprocessorDefinitions(string rootFolder, HashSet<string> defines)
        {
            try
            {
                string[] vcxprojFiles = Directory.GetFiles(rootFolder, "*.vcxproj", SearchOption.AllDirectories);
                foreach (var projFile in vcxprojFiles)
                {
                    try
                    {
                        XDocument doc = XDocument.Load(projFile);
                        foreach (var elem in doc.Descendants())
                        {
                            if (elem.Name.LocalName == "PreprocessorDefinitions" && !string.IsNullOrWhiteSpace(elem.Value))
                            {
                                foreach (var part in elem.Value.Split(';'))
                                {
                                    string d = part.Trim();
                                    if (string.IsNullOrEmpty(d) || d.StartsWith("%(") || d.StartsWith("$(")) continue;
                                    int eq = d.IndexOf('=');
                                    if (eq > 0) d = d.Substring(0, eq).Trim();
                                    if (!string.IsNullOrEmpty(d))
                                        defines.Add(d);
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static string GetRelativeSubfolder(string rootFolder, string filePath)
        {
            string rel = CppTextUtils.GetRelativePath(rootFolder, filePath);
            string dir = Path.GetDirectoryName(rel);
            if (string.IsNullOrWhiteSpace(dir)) return string.Empty;

            // Clamp parent traversals (e.g. from .vcxproj referencing ..\Shared) so output always stays inside outputFolder
            string[] parts = dir.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            var safeParts = new List<string>();
            foreach (var p in parts)
            {
                if (p == ".") continue;
                if (p == "..")
                {
                    safeParts.Add("External");
                    continue;
                }
                safeParts.Add(p);
            }
            string clamped = string.Join(Path.DirectorySeparatorChar.ToString(), safeParts);
            if (Path.IsPathRooted(clamped)) return "External";
            return clamped;
        }

        private static string BuildNamespaceForFolder(string rootNamespace, string relativeFolder)
        {
            string ns = string.IsNullOrWhiteSpace(rootNamespace) ? "ConvertedCpp" : rootNamespace.Trim();
            if (string.IsNullOrWhiteSpace(relativeFolder)) return ns;

            string[] parts = relativeFolder.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in parts)
            {
                ns += "." + CppTextUtils.MakeValidCSharpClassName(p);
            }
            return ns;
        }

        private static string EnsureUniquePath(string desiredPath, List<string> existing)
        {
            if (!existing.Contains(desiredPath, StringComparer.OrdinalIgnoreCase))
                return desiredPath;

            string dir = Path.GetDirectoryName(desiredPath);
            string stem = Path.GetFileNameWithoutExtension(desiredPath);
            string ext = Path.GetExtension(desiredPath);
            int idx = 2;
            while (true)
            {
                string candidate = Path.Combine(dir, stem + "_" + idx + ext);
                if (!existing.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                    return candidate;
                idx++;
            }
        }

        private static string FormatUnitDescription(CppSourceUnit unit)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(unit.HeaderFilePath))
                parts.Add(Path.GetFileName(unit.HeaderFilePath));
            if (!string.IsNullOrEmpty(unit.SourceFilePath))
                parts.Add(Path.GetFileName(unit.SourceFilePath));
            return string.Join(" + ", parts);
        }

        private static void Report(IProgress<BatchProgressInfo> progress, int pct, string stage, string msg)
        {
            if (progress != null)
            {
                progress.Report(new BatchProgressInfo { Percent = pct, Stage = stage, Message = msg });
            }
        }
    }
}
