using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.CSharp;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter.Core
{
    public static class CSharpCompileChecker
    {
        private static readonly Regex CscDiagRegex = new Regex(
            @"^(?<file>.+?)\((?<line>\d+),(?<col>\d+)\):\s*(?<sev>error|warning)\s+(?<code>CS\d+):\s*(?<msg>.*)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static CompileCheckResult RunBatchCompileCheck(List<string> csFiles, string outputFolder)
        {
            return RunBatchCompileCheck(csFiles, outputFolder, false, CancellationToken.None);
        }

        public static CompileCheckResult RunBatchCompileCheck(List<string> csFiles, string outputFolder, bool isExecutable, CancellationToken cancellationToken)
        {
            return RunBatchCompileCheck(csFiles, outputFolder, isExecutable, null, cancellationToken);
        }

        public static CompileCheckResult RunBatchCompileCheck(List<string> csFiles, string outputFolder, bool isExecutable, string startupObject, CancellationToken cancellationToken)
        {
            var result = new CompileCheckResult();
            if (csFiles == null || csFiles.Count == 0)
            {
                result.Executed = false;
                return result;
            }

            string roslynCsc = FindRoslynCscExe();
            if (!string.IsNullOrEmpty(roslynCsc))
            {
                RunExternalRoslynCompile(roslynCsc, csFiles, isExecutable, startupObject, cancellationToken, result);
            }
            else
            {
                RunInProcessCodeDomCompile(csFiles, isExecutable, startupObject, result);
            }

            // Aggregate error counts by CS error code
            foreach (var d in result.Diagnostics)
            {
                if (!d.IsWarning)
                {
                    int cur;
                    if (!result.ErrorCountsByCode.TryGetValue(d.ErrorCode, out cur)) cur = 0;
                    result.ErrorCountsByCode[d.ErrorCode] = cur + 1;
                }
            }

            result.ErrorCount = result.Diagnostics.Count(d => !d.IsWarning);
            result.WarningCount = result.Diagnostics.Count(d => d.IsWarning);
            result.Succeeded = result.Executed && result.ErrorCount == 0;

            if (!string.IsNullOrEmpty(outputFolder) && Directory.Exists(outputFolder))
            {
                result.ReportTxtPath = WriteTextReport(outputFolder, result);
                result.ReportCsvPath = WriteCsvReport(outputFolder, result);
            }

            return result;
        }

        public static CompileCheckResult RunSingleSnippetCompileCheck(string generatedCSharp, string rootNamespace)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "CppToCsCheck_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string runtimePath = Path.Combine(tempDir, "CppRuntime.cs");
                string codePath = Path.Combine(tempDir, "SingleFile.cs");
                File.WriteAllText(runtimePath, CppRuntimeGenerator.GenerateRuntimeCode(rootNamespace), new UTF8Encoding(true));
                File.WriteAllText(codePath, generatedCSharp ?? string.Empty, new UTF8Encoding(true));
                return RunBatchCompileCheck(new List<string> { runtimePath, codePath }, null);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static void RunExternalRoslynCompile(string cscPath, List<string> csFiles, bool isExecutable, string startupObject, CancellationToken cancellationToken, CompileCheckResult result)
        {
            result.Executed = true;
            result.CompilerUsed = "Roslyn (" + cscPath + ")";

            string tempExt = isExecutable ? ".exe" : ".dll";
            string tempOutBin = Path.Combine(Path.GetTempPath(), "CppToCsVerify_" + Guid.NewGuid().ToString("N") + tempExt);
            string rspFile = Path.Combine(Path.GetTempPath(), "CppToCsVerify_" + Guid.NewGuid().ToString("N") + ".rsp");

            try
            {
                string net48RefDir = FindNet48ReferenceDir();
                var rsp = new StringBuilder();
                rsp.AppendLine("/nologo");
                rsp.AppendLine(isExecutable ? "/target:exe" : "/target:library");
                if (isExecutable && !string.IsNullOrWhiteSpace(startupObject))
                    rsp.AppendLine("/main:" + startupObject.Trim());
                rsp.AppendLine("/langversion:7.3");
                rsp.AppendLine("/out:\"" + tempOutBin + "\"");
                rsp.AppendLine("/r:System.dll");
                rsp.AppendLine("/r:System.Core.dll");
                rsp.AppendLine("/r:System.Data.dll");
                rsp.AppendLine("/r:System.Data.DataSetExtensions.dll");
                rsp.AppendLine("/r:System.Xml.dll");
                rsp.AppendLine("/r:System.Xml.Linq.dll");
                rsp.AppendLine("/r:Microsoft.CSharp.dll");
                if (!string.IsNullOrEmpty(net48RefDir))
                {
                    rsp.AppendLine("/lib:\"" + net48RefDir + "\"");
                }
                foreach (var f in csFiles)
                {
                    rsp.AppendLine("\"" + f + "\"");
                }
                File.WriteAllText(rspFile, rsp.ToString(), new UTF8Encoding(false));

                var psi = new ProcessStartInfo
                {
                    FileName = cscPath,
                    Arguments = "@\"" + rspFile + "\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                var stdoutSb = new StringBuilder();
                var stderrSb = new StringBuilder();
                using (var proc = new Process { StartInfo = psi })
                {
                    proc.OutputDataReceived += (s, ev) => { if (ev.Data != null) lock (stdoutSb) stdoutSb.AppendLine(ev.Data); };
                    proc.ErrorDataReceived += (s, ev) => { if (ev.Data != null) lock (stderrSb) stderrSb.AppendLine(ev.Data); };
                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    while (!proc.WaitForExit(200))
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            try { proc.Kill(); } catch { }
                            cancellationToken.ThrowIfCancellationRequested();
                        }
                    }
                    proc.WaitForExit();

                    ParseCscOutput(stdoutSb.ToString(), result);
                    ParseCscOutput(stderrSb.ToString(), result);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(new CompileDiagnostic
                {
                    FilePath = string.Empty,
                    FileName = "Compiler",
                    Line = 0,
                    Column = 0,
                    ErrorCode = "TOOL001",
                    IsWarning = false,
                    Message = "Failed running Roslyn csc.exe: " + ex.Message
                });
            }
            finally
            {
                try { if (File.Exists(tempOutBin)) File.Delete(tempOutBin); } catch { }
                try { if (File.Exists(rspFile)) File.Delete(rspFile); } catch { }
            }
        }

        private static void ParseCscOutput(string output, CompileCheckResult result)
        {
            if (string.IsNullOrWhiteSpace(output)) return;
            string[] lines = output.Replace("\r\n", "\n").Split('\n');
            foreach (var line in lines)
            {
                string trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;
                Match m = CscDiagRegex.Match(trimmed);
                if (m.Success)
                {
                    string filePath = m.Groups["file"].Value.Trim();
                    result.Diagnostics.Add(new CompileDiagnostic
                    {
                        FilePath = filePath,
                        FileName = Path.GetFileName(filePath),
                        Line = int.Parse(m.Groups["line"].Value),
                        Column = int.Parse(m.Groups["col"].Value),
                        ErrorCode = m.Groups["code"].Value.ToUpperInvariant(),
                        IsWarning = string.Equals(m.Groups["sev"].Value, "warning", StringComparison.OrdinalIgnoreCase),
                        Message = m.Groups["msg"].Value.Trim()
                    });
                }
            }
        }

        private static void RunInProcessCodeDomCompile(List<string> csFiles, bool isExecutable, string startupObject, CompileCheckResult result)
        {
            result.Executed = true;
            result.CompilerUsed = ".NET Framework 4.8 CSharpCodeProvider (In-Process)";

            var providerOptions = new Dictionary<string, string> { { "CompilerVersion", "v4.0" } };
            using (var provider = new CSharpCodeProvider(providerOptions))
            {
                var cp = new CompilerParameters
                {
                    GenerateExecutable = isExecutable,
                    GenerateInMemory = true,
                    TreatWarningsAsErrors = false,
                    WarningLevel = 4,
                    MainClass = (isExecutable && !string.IsNullOrWhiteSpace(startupObject)) ? startupObject.Trim() : null
                };
                cp.ReferencedAssemblies.Add("System.dll");
                cp.ReferencedAssemblies.Add("System.Core.dll");
                cp.ReferencedAssemblies.Add("System.Data.dll");
                cp.ReferencedAssemblies.Add("System.Data.DataSetExtensions.dll");
                cp.ReferencedAssemblies.Add("System.Xml.dll");
                cp.ReferencedAssemblies.Add("System.Xml.Linq.dll");
                cp.ReferencedAssemblies.Add("Microsoft.CSharp.dll");

                CompilerResults cr = provider.CompileAssemblyFromFile(cp, csFiles.ToArray());
                foreach (CompilerError err in cr.Errors)
                {
                    result.Diagnostics.Add(new CompileDiagnostic
                    {
                        FilePath = err.FileName ?? string.Empty,
                        FileName = string.IsNullOrEmpty(err.FileName) ? string.Empty : Path.GetFileName(err.FileName),
                        Line = err.Line,
                        Column = err.Column,
                        ErrorCode = err.ErrorNumber ?? string.Empty,
                        IsWarning = err.IsWarning,
                        Message = err.ErrorText ?? string.Empty
                    });
                }
            }
        }

        private static string FindRoslynCscExe()
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string progW6432 = Environment.GetEnvironmentVariable("ProgramW6432");
            if (!string.IsNullOrEmpty(progW6432)) roots.Add(progW6432);
            string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(progFiles)) roots.Add(progFiles);
            string progFiles86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(progFiles86)) roots.Add(progFiles86);

            foreach (var root in roots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                string vsBase = Path.Combine(root, "Microsoft Visual Studio");
                if (!Directory.Exists(vsBase)) continue;

                try
                {
                    foreach (var verDir in Directory.GetDirectories(vsBase).OrderByDescending(d => ParseVsFolderOrder(Path.GetFileName(d))))
                    {
                        foreach (var edDir in Directory.GetDirectories(verDir))
                        {
                            string csc = Path.Combine(edDir, "MSBuild", "Current", "Bin", "Roslyn", "csc.exe");
                            if (File.Exists(csc)) return csc;

                            string cscLegacy = Path.Combine(edDir, "MSBuild", "15.0", "Bin", "Roslyn", "csc.exe");
                            if (File.Exists(cscLegacy)) return cscLegacy;
                        }
                    }
                }
                catch { }
            }

            return null;
        }

        private static int ParseVsFolderOrder(string folderName)
        {
            int num;
            if (int.TryParse(folderName, out num))
            {
                // VS 2017=15, 2019=16, 2022=17, 2026=18 (numeric major version vs year folder)
                return num < 100 ? (2000 + num) : num;
            }
            return 0;
        }


        private static string FindNet48ReferenceDir()
        {
            string prog86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string ref48 = Path.Combine(prog86, "Reference Assemblies", "Microsoft", "Framework", ".NETFramework", "v4.8");
            if (Directory.Exists(ref48)) return ref48;
            return null;
        }

        private static string WriteTextReport(string outputFolder, CompileCheckResult result)
        {
            string path = Path.Combine(outputFolder, "CompileReport.txt");
            var sb = new StringBuilder();
            sb.AppendLine("========================================================================");
            sb.AppendLine(" C++ to C# (.NET Framework 4.8) Automated Batch Compile Check Report");
            sb.AppendLine("========================================================================");
            sb.AppendLine("Generated : " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Compiler  : " + result.CompilerUsed);
            sb.AppendLine("Status    : " + (result.Succeeded ? "PASSED (0 Errors)" : "FAILED (" + result.ErrorCount + " Errors, " + result.WarningCount + " Warnings)"));
            sb.AppendLine();

            if (result.ErrorCountsByCode.Count > 0)
            {
                sb.AppendLine("--- Errors Grouped by Compiler Code ---");
                foreach (var kv in result.ErrorCountsByCode.OrderByDescending(k => k.Value))
                {
                    sb.AppendLine(string.Format("  {0,-10} : {1}", kv.Key, kv.Value));
                }
                sb.AppendLine();
            }

            sb.AppendLine("--- Detailed Diagnostics ---");
            foreach (var d in result.Diagnostics)
            {
                string sev = d.IsWarning ? "WARN " : "ERROR";
                sb.AppendLine(string.Format("[{0}] {1}({2},{3}) {4}: {5}", sev, d.FileName, d.Line, d.Column, d.ErrorCode, d.Message));
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return path;
        }

        private static string WriteCsvReport(string outputFolder, CompileCheckResult result)
        {
            string path = Path.Combine(outputFolder, "CompileReport.csv");
            var sb = new StringBuilder();
            sb.AppendLine("Severity,ErrorCode,FileName,Line,Column,Message,FullPath");
            foreach (var d in result.Diagnostics)
            {
                sb.AppendLine(string.Format("{0},{1},{2},{3},{4},{5},{6}",
                    d.IsWarning ? "Warning" : "Error",
                    EscapeCsv(d.ErrorCode),
                    EscapeCsv(d.FileName),
                    d.Line,
                    d.Column,
                    EscapeCsv(d.Message),
                    EscapeCsv(d.FilePath)));
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return path;
        }

        private static string EscapeCsv(string val)
        {
            if (string.IsNullOrEmpty(val)) return "\"\"";
            return "\"" + val.Replace("\"", "\"\"") + "\"";
        }
    }
}
