using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using CppToCSharpConverter.Core;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                return RunCli(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        private static int RunCli(string[] args)
        {

            string inputFolder = null;
            string inputFile = null;
            string outputPath = null;
            var options = new ConversionOptions();

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if ((a == "--folder" || a == "-d") && i + 1 < args.Length)
                    inputFolder = args[++i];
                else if ((a == "--file" || a == "-f") && i + 1 < args.Length)
                    inputFile = args[++i];
                else if ((a == "--out" || a == "-o") && i + 1 < args.Length)
                    outputPath = args[++i];
                else if ((a == "--ns" || a == "--namespace") && i + 1 < args.Length)
                    options.RootNamespace = args[++i];
                else if (a == "--project" && i + 1 < args.Length)
                    options.ProjectName = args[++i];
                else if ((a == "--define" || a == "-D") && i + 1 < args.Length)
                    options.PreprocessorDefinitions.Add(args[++i]);
                else if (a == "--vcxproj-only")
                    options.ScanVcxprojOnly = true;
                else if (a == "--no-csproj")
                    options.GenerateCsproj = false;
                else if (a == "--no-compile")
                    options.RunCompileCheck = false;
                else if (a == "--stubs")
                    options.GenerateExternalBaseStubs = true;
                else if (a == "--edsdb-stubs")
                {
                    options.GenerateExternalBaseStubs = true;
                    options.IncludeLegacyEdsDbStubs = true;
                }
            }

            var converter = new BatchConverter();

            if (!string.IsNullOrEmpty(inputFolder))
            {
                if (string.IsNullOrEmpty(outputPath))
                    outputPath = Path.Combine(inputFolder, "ConvertedCSharp");

                var progress = new Progress<BatchProgressInfo>(p =>
                {
                    Console.WriteLine(string.Format("[{0,3}%] {1}: {2}", p.Percent, p.Stage, p.Message));
                });

                var res = converter.ConvertBulkFolder(inputFolder, outputPath, options, progress, CancellationToken.None);
                Console.WriteLine(string.Format("Converted {0}/{1} units. TODOs: {2}", res.SucceededCount, res.TotalUnitsProcessed, res.TotalTodoCount));
                if (res.CompileResult != null && res.CompileResult.Executed)
                {
                    Console.WriteLine(string.Format("Compile Check ({0}): {1} errors, {2} warnings.",
                        res.CompileResult.CompilerUsed, res.CompileResult.ErrorCount, res.CompileResult.WarningCount));
                }
                return (res.FailedCount == 0) ? 0 : 1;
            }

            if (!string.IsNullOrEmpty(inputFile) && File.Exists(inputFile))
            {
                string ext = Path.GetExtension(inputFile);
                string stem = Path.GetFileNameWithoutExtension(inputFile);
                string headerText = (ext.Equals(".h", StringComparison.OrdinalIgnoreCase) || ext.Equals(".hpp", StringComparison.OrdinalIgnoreCase))
                    ? File.ReadAllText(inputFile) : null;
                string sourceText = (headerText == null) ? File.ReadAllText(inputFile) : null;

                var singleRes = converter.ConvertStandalone(headerText, sourceText, stem, options);
                if (!singleRes.Success)
                {
                    Console.Error.WriteLine("Conversion failed: " + singleRes.ErrorMessage);
                    return 1;
                }

                string outFile = string.IsNullOrEmpty(outputPath)
                    ? Path.ChangeExtension(inputFile, ".cs")
                    : outputPath;
                File.WriteAllText(outFile, singleRes.GeneratedCode);
                Console.WriteLine("Saved: " + outFile);
                return 0;
            }

            Console.WriteLine("Usage:");
            Console.WriteLine("  CppToCSharpConverter.exe                                     (Launch Desktop GUI)");
            Console.WriteLine("  CppToCSharpConverter.exe --folder <src> --out <dst> [--ns MyApp] [--project MyProj] [--vcxproj-only] [--stubs] [--edsdb-stubs] [-D MACRO] [--no-csproj] [--no-compile]");
            Console.WriteLine("  CppToCSharpConverter.exe --file <file.cpp> --out <file.cs> [--ns MyApp] [-D MACRO]");
            return 0;
        }
    }
}
